using System;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using System.Xml;
using System.Xml.Serialization;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib;
using RM.Lib.Data;

namespace RM.Cst.NfseGuarapuava.Data
{
    internal static class TesteEmissaoIpm
    {
        internal static void Gerar(IDbServices banco, MovimentoKey chave, CstNfseTransmitirParams parametros)
        {
            var principal = Autorizar(chave);
            var filial = principal.CodFilial.Value;
            var oficial = parametros.ModoOficial;
            var configuracao = LerConfiguracao(banco, chave, principal, carregarSenha: false, oficial: oficial);
            var identificador = oficial ? IdentificadorOficial(chave, filial) :
                PrefixoIdentificador(chave, filial) + Guid.NewGuid().ToString("N");
            var fiscal = Preparar(banco, chave, filial, identificador, (string)configuracao["Perfil"], oficial);
            parametros.IdentificadorTeste = identificador;
            parametros.HashXmlTeste = CalcularHash(fiscal.XmlEnvio);
            parametros.XmlEnvioTeste = Encoding.UTF8.GetString(fiscal.XmlEnvio);
            parametros.FriendlyLogs = oficial ? "XML oficial gerado. Confira os dados antes de emitir a NFS-e."
                : "XML de teste gerado. Confira os dados antes de enviar à IPM.";
            if (oficial)
            {
                var xml = LerXml(fiscal.XmlEnvio);
                var total = ValorUnico(xml, "valor_total");
                var desconto = ValorUnico(xml, "valor_desconto");
                var aliquota = ValorUnico(xml, "aliquota_item_lista_servico");
                var situacao = ValorUnico(xml, "situacao_tributaria");
                parametros.ResumoFiscalOficial =
                    $"Total: R$ {total}. Desconto: R$ {desconto}. Alíquota informada: {aliquota}%. Situação de ISS: {situacao}.";
            }
        }

        internal static string Enviar(IDbServices banco, MovimentoKey chave, CstNfseTransmitirParams parametros)
        {
            var principal = Autorizar(chave);
            var filial = principal.CodFilial.Value;
            var oficial = parametros.ModoOficial;
            var prefixo = PrefixoIdentificador(chave, filial);
            var identificador = parametros.IdentificadorTeste;
            var identificadorValido = oficial
                ? identificador == IdentificadorOficial(chave, filial)
                : identificador != null && identificador.StartsWith(prefixo, StringComparison.Ordinal) &&
                    Guid.TryParseExact(identificador.Substring(prefixo.Length), "N", out _);
            if (!identificadorValido || string.IsNullOrWhiteSpace(parametros.HashXmlTeste))
                throw new InvalidOperationException("Gere e confira o XML na grid antes de enviar.");

            var configuracao = LerConfiguracao(banco, chave, principal, carregarSenha: true, oficial: oficial);
            var fiscal = Preparar(banco, chave, filial, identificador, (string)configuracao["Perfil"], oficial);
            if (!string.Equals(CalcularHash(fiscal.XmlEnvio), parametros.HashXmlTeste, StringComparison.Ordinal))
                throw new InvalidOperationException("Os dados mudaram após a geração. Gere e confira o XML novamente.");

            var endpoint = new Uri((string)configuracao["UrlIpm"], UriKind.Absolute);
            var credencial = new NetworkCredential((string)configuracao["UsuarioIpm"],
                configuracao["Senha"] as string);

            using (var cliente = new ClienteNfseIpm(endpoint, credencial, TimeSpan.FromSeconds(45)))
            {
                if (banco.InTransaction)
                    throw new InvalidOperationException("A tentativa precisa ser gravada antes de chamar a IPM.");

                var gravados = banco.QueryExec(@"
INSERT dbo.ZDEVTNFEMUNICIPAL (
    CodColigada,CodFilial,IdMov,Identificador,Usuario,XmlEnvio,Resultado,
    RECCREATEDBY,RECCREATEDON,RECMODIFIEDBY,RECMODIFIEDON,ModoOficial)
VALUES (:1,:2,:3,:4,:5,:6,'EnvioIniciado',:7,GETDATE(),:8,GETDATE(),:9);",
                    chave.CodColigada, filial, chave.IdMov, fiscal.IdentificadorFiscal, principal.Identity.Name,
                    fiscal.XmlEnvio, principal.Identity.Name, principal.Identity.Name, oficial ? 1 : 0);
                if (gravados != 1)
                    throw new InvalidOperationException("Não foi possível registrar o envio.");

                RetornoFiscal retorno;
                try
                {
                    retorno = oficial ? cliente.Enviar(fiscal.XmlEnvio, fiscal.IdentificadorFiscal)
                        : cliente.ValidarEmissao(fiscal.XmlEnvio, fiscal.IdentificadorFiscal);
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
                {
                    GravarRetorno(banco, fiscal.IdentificadorFiscal, principal.Identity.Name,
                        "FalhaComunicacao", new RetornoFiscal());
                    return $"A IPM não retornou uma resposta. Referência {fiscal.IdentificadorFiscal}.";
                }

                var resultado = oficial && retorno.Tipo != TipoRetorno.Rejeitada
                    ? "Inconclusivo" : retorno.Tipo.ToString();
                GravarRetorno(banco, fiscal.IdentificadorFiscal, principal.Identity.Name, resultado, retorno);
                var acao = oficial ? "Envio oficial registrado. Use Consultar retorno oficial para confirmar na prefeitura."
                    : "Teste registrado. Use Consultar retorno para ver o resultado.";
                return $"{acao} Referência {fiscal.IdentificadorFiscal}.";
            }
        }

        private static string PrefixoIdentificador(MovimentoKey chave, int filial) =>
            FormattableString.Invariant($"TESTE-{chave.CodColigada}.{filial}.{chave.IdMov}-");

        private static string IdentificadorOficial(MovimentoKey chave, int filial) =>
            FormattableString.Invariant($"GUARA-{chave.CodColigada}.{filial}.{chave.IdMov}");

        private static MovimentoFiscal Preparar(IDbServices banco, MovimentoKey chave, int filial,
            string identificador, string perfil, bool oficial)
        {
            var dados = LeituraMovimento2203.LerNaSessaoRm(banco, chave, filial);
            if (oficial && (!string.IsNullOrWhiteSpace(dados.NumeroNfse) ||
                (!string.IsNullOrWhiteSpace(dados.StatusFiscalRm) && dados.StatusFiscalRm != "R")))
                throw new InvalidOperationException("O movimento já tem registro fiscal no RM ou uma emissão em andamento.");
            var emissao = LerMapeamento(perfil);
            emissao.IdentificadorFiscal = identificador;
            if (oficial)
            {
                if (dados.ValorLiquido != emissao.ValorTotal || dados.DataEmissao?.Date != emissao.DataFatoGerador?.Date)
                    throw new InvalidOperationException("O valor ou a data do movimento mudou desde a conferência fiscal.");
                emissao.ValorDesconto = dados.DescontoMovimento ?? 0m;
            }
            var fiscal = GeradorXmlNfseIpm.Preparar(dados, emissao, teste: !oficial);
            if (oficial)
                ValidarEnvioOficial(banco, chave, filial, fiscal.XmlEnvio);
            return fiscal;
        }

        private static void ValidarEnvioOficial(IDbServices banco, MovimentoKey chave, int filial, byte[] xml)
        {
            var registros = banco.QuerySelect("ZDEVTNFEMUNICIPAL", @"
SELECT TOP (1) ModoOficial,XmlEnvio
FROM dbo.ZDEVTNFEMUNICIPAL
WHERE CodColigada=:1 AND CodFilial=:2 AND IdMov=:3 AND (ModoOficial=1 OR Resultado='TesteValido')
ORDER BY ModoOficial DESC,Id DESC;", chave.CodColigada, filial, chave.IdMov);
            if (registros?.Rows.Count != 1)
                throw new InvalidOperationException("É preciso ter um teste aprovado antes de emitir oficialmente.");
            var linha = registros.Rows[0];
            if (Convert.ToBoolean(linha["ModoOficial"]))
                throw new InvalidOperationException("O envio oficial deste movimento já foi registrado. Use Consultar retorno oficial.");
            if (!(linha["XmlEnvio"] is byte[] xmlTeste) || !PossuiOsMesmosDadosFiscais(xmlTeste, xml))
                throw new InvalidOperationException("O XML oficial difere do teste aprovado. Valide o perfil oficial em um novo teste.");
        }

        internal static bool PossuiOsMesmosDadosFiscais(byte[] xmlTeste, byte[] xmlOficial)
        {
            var teste = LerXml(xmlTeste)?.Root;
            var oficial = LerXml(xmlOficial)?.Root;
            if (teste?.Name != "nfse" || oficial?.Name != "nfse" ||
                (string)teste.Element("nfse_teste") != "1" || oficial.Element("nfse_teste") != null)
                return false;
            teste.Element("nfse_teste").Remove();
            teste.Element("identificador")?.Remove();
            oficial.Element("identificador")?.Remove();
            RemoverDescontoZero(teste);
            RemoverDescontoZero(oficial);
            return XNode.DeepEquals(teste, oficial);
        }

        private static void RemoverDescontoZero(XElement documento)
        {
            var desconto = documento.Element("nf")?.Element("valor_desconto");
            if (desconto != null && decimal.TryParse(desconto.Value, NumberStyles.AllowDecimalPoint,
                CultureInfo.GetCultureInfo("pt-BR"), out var valor) && valor == 0m)
                desconto.Remove();
        }

        private static string CalcularHash(byte[] xml)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(xml));
        }

        private static DataRow LerConfiguracao(IDbServices banco, MovimentoKey chave, CorporePrincipal principal,
            bool carregarSenha, bool oficial)
        {
            var selecaoSenha = carregarSenha
                ? "CONVERT(nvarchar(100), DECRYPTBYCERT(CERT_ID(N'ZDEVNFSEIPMTeste'), SenhaIpm)) AS Senha"
                : "CAST(NULL AS nvarchar(100)) AS Senha";
            var colunaPerfil = oficial ? "PerfilOficialXml" : "PerfilXml";
            var operadorPermitido = oficial
                ? "OficialLiberada=1 AND OperadorOficial=:4"
                : "(OperadorRm=:4 OR OperadorRm=N'*')";
            var dados = banco.QuerySelect("ZDEVNFSECONFIGTESTE", $@"
SELECT UrlIpm, UsuarioIpm, CONVERT(nvarchar(max), {colunaPerfil}) AS Perfil, {selecaoSenha}
FROM dbo.ZDEVNFSECONFIGTESTE
WHERE CodColigada=:1 AND CodFilial=:2 AND IdMov=:3 AND Ativa=1
  AND {operadorPermitido};",
                chave.CodColigada, principal.CodFilial.Value, chave.IdMov, principal.Identity.Name);
            if (dados?.Rows.Count != 1)
                throw new InvalidOperationException(oficial
                    ? "Emissão oficial não liberada para este movimento e operador. Confirme os dados com o fiscal e verifique se já existe nota no portal."
                    : "Perfil de teste indisponível para o movimento e o operador do RM.");
            var linha = dados.Rows[0];
            if (carregarSenha && string.IsNullOrEmpty(linha["Senha"] as string))
                throw new InvalidOperationException("A conexão do RM não conseguiu ler a credencial protegida da filial.");
            return linha;
        }

        internal static void Consultar(IDbServices banco, MovimentoKey chave, CstNfseTransmitirParams parametros)
        {
            var principal = Autorizar(chave);
            var oficial = parametros.ModoOficial;
            LerConfiguracao(banco, chave, principal, carregarSenha: false, oficial: oficial);
            var tentativa = banco.QuerySelect("ZDEVTNFEMUNICIPAL", @"
SELECT TOP (1) Identificador,Resultado,InicioUtc,FimUtc,StatusHttp,CodigoIpm,
       CASE WHEN DATALENGTH(XmlEnvio) <= 1048576 THEN XmlEnvio END AS XmlEnvio,
       CASE WHEN DATALENGTH(XmlRetorno) <= 1048576 THEN XmlRetorno END AS XmlRetorno,
       DATALENGTH(XmlEnvio) AS TamanhoEnvio,DATALENGTH(XmlRetorno) AS TamanhoRetorno
FROM dbo.ZDEVTNFEMUNICIPAL
WHERE CodColigada=:1 AND CodFilial=:2 AND IdMov=:3 AND ModoOficial=:4
ORDER BY Id DESC;", chave.CodColigada, principal.CodFilial.Value, chave.IdMov, oficial ? 1 : 0);

            if (tentativa?.Rows.Count != 1)
            {
                parametros.FriendlyLogs = oficial ? "Nenhum envio oficial registrado para este movimento."
                    : "Nenhum teste registrado para este movimento.";
                return;
            }

            var linha = tentativa.Rows[0];
            var situacao = Convert.ToString(linha["Resultado"]);
            if (oficial && situacao == "Inconclusivo" &&
                ConfirmarOficial(banco, chave, principal, linha))
                situacao = "Autorizada";

            var dadosOficiais = oficial && situacao == "Autorizada" ? LerXml(linha["XmlRetorno"] as byte[]) : null;
            var vinculadaRm = oficial && situacao == "Autorizada" && VincularOficialNoRm(banco, chave, principal);
            parametros.LinkOficial = LinkDaPrefeitura(dadosOficiais);
            var numero = ValorUnico(dadosOficiais, "numero_nfse");
            var descricao = situacao == "Autorizada" ? $"NFS-e {numero} autorizada na prefeitura. " +
                    (vinculadaRm ? "XML e situação registrados no RM." : "Vinculação ao RM pendente.") :
                situacao == "TesteValido" ? "XML validado pela IPM. Nenhuma nota foi emitida." :
                situacao == "EnvioIniciado" ? "Envio registrado. Retorno ainda indisponível." :
                situacao == "Rejeitada" ? "XML rejeitado pela IPM." :
                oficial ? "Emissão oficial ainda não confirmada. Confira no portal antes de qualquer novo envio." :
                situacao == "FalhaComunicacao" ? "Falha de comunicação com a IPM." :
                "A IPM não confirmou a validação.";
            parametros.FriendlyLogs = $"{descricao}   HTTP: {linha["StatusHttp"]}   IPM: {linha["CodigoIpm"]}" +
                Environment.NewLine + $"Referência: {linha["Identificador"]}";
            parametros.XmlEnvioTeste = ExibirXml(linha, "XmlEnvio", "TamanhoEnvio");
            parametros.XmlRetornoTeste = ExibirXml(linha, "XmlRetorno", "TamanhoRetorno");
        }

        private static bool VincularOficialNoRm(IDbServices banco, MovimentoKey chave, CorporePrincipal principal)
        {
            try
            {
                banco.QueryExec("EXEC dbo.ZDEVNFSEVINCULARM :1,:2,:3,:4;",
                    chave.CodColigada, principal.CodFilial.Value, chave.IdMov, principal.Identity.Name);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("GuaraNfse vínculo RM pendente. Coligada {0}, movimento {1}, erro {2}.",
                    chave.CodColigada, chave.IdMov, ex.GetType().Name);
                return false;
            }
        }

        private static bool ConfirmarOficial(IDbServices banco, MovimentoKey chave, CorporePrincipal principal, DataRow tentativa)
        {
            var retorno = LerXml(tentativa["XmlRetorno"] as byte[]);
            var autenticidade = ValorUnico(retorno, "cod_verificador_autenticidade");
            var numero = ValorUnico(retorno, "numero_nfse");
            if (string.IsNullOrWhiteSpace(numero) || string.IsNullOrWhiteSpace(autenticidade) || autenticidade.Length > 40)
                return false;

            var config = LerConfiguracao(banco, chave, principal, carregarSenha: true, oficial: true);
            RetornoFiscal consulta;
            using (var cliente = new ClienteNfseIpm(new Uri((string)config["UrlIpm"], UriKind.Absolute),
                new NetworkCredential((string)config["UsuarioIpm"], (string)config["Senha"]), TimeSpan.FromSeconds(45)))
            {
                try { consulta = cliente.ConsultarPorAutenticidade(autenticidade); }
                catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
                { return false; }
            }
            var confirmada = consulta.Tipo == TipoRetorno.Autorizada && consulta.Numero?.TrimStart('0') == numero.TrimStart('0') &&
                consulta.CodigoVerificacao == autenticidade;
            if (consulta.Xml == null)
                return false;
            var gravados = banco.QueryExec(@"
UPDATE dbo.ZDEVTNFEMUNICIPAL
SET XmlConsulta=:1, ConsultaUtc=SYSUTCDATETIME(), Resultado=:2, RECMODIFIEDBY=:3, RECMODIFIEDON=GETDATE()
WHERE Identificador=:4 AND ModoOficial=1 AND Resultado='Inconclusivo';",
                consulta.Xml, confirmada ? "Autorizada" : "Inconclusivo",
                principal.Identity.Name, Convert.ToString(tentativa["Identificador"]));
            return confirmada && gravados == 1;
        }

        private static string ValorUnico(XDocument documento, string nome)
        {
            var valores = documento?.Descendants(nome).Select(e => e.Value.Trim()).Where(v => v.Length > 0).ToArray();
            return valores?.Length == 1 ? valores[0] : null;
        }

        private static string LinkDaPrefeitura(XDocument documento)
        {
            var link = ValorUnico(documento, "link_nfse");
            return Uri.TryCreate(link, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps &&
                url.Host.Equals("guarapuava.atende.net", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty(url.UserInfo) &&
                url.AbsolutePath.StartsWith("/autoatendimento/servicos/consulta-de-autenticidade-de-nota-fiscal-eletronica-nfse/",
                    StringComparison.Ordinal) ? url.AbsoluteUri : null;
        }

        private static void GravarRetorno(IDbServices banco, string identificador, string usuario,
            string resultado, RetornoFiscal retorno)
        {
            var gravados = banco.QueryExec(@"
UPDATE dbo.ZDEVTNFEMUNICIPAL
SET Resultado=:1, StatusHttp=:2, CodigoIpm=:3, XmlRetorno=:4, FimUtc=SYSUTCDATETIME(),
    RECMODIFIEDBY=:5, RECMODIFIEDON=GETDATE()
WHERE Identificador=:6 AND Resultado='EnvioIniciado';",
                resultado, (object)retorno.StatusHttp ?? DBNull.Value, (object)retorno.CodigoEmissor ?? DBNull.Value,
                (object)retorno.Xml ?? DBNull.Value, usuario, identificador);
            if (gravados != 1)
                throw new InvalidOperationException($"O retorno do teste não foi gravado. Referência {identificador}.");
        }

        private static string ExibirXml(DataRow linha, string colunaXml, string colunaTamanho)
        {
            if (!(linha[colunaXml] is byte[] xml))
                return linha.IsNull(colunaTamanho) ? "XML ainda indisponível." : "XML acima de 1 MB. Original guardado na tabela.";

            return LerXml(xml)?.ToString() ?? "A resposta não é um XML válido. Conteúdo original guardado na tabela.";
        }

        private static XDocument LerXml(byte[] xml)
        {
            if (xml == null || xml.Length == 0)
                return null;
            try
            {
                using (var memoria = new MemoryStream(xml, writable: false))
                using (var leitor = XmlReader.Create(memoria, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = 8 * 1024 * 1024
                }))
                    return XDocument.Load(leitor);
            }
            catch (XmlException)
            {
                return null;
            }
        }

        private static CorporePrincipal Autorizar(MovimentoKey chave)
        {
            var principal = RMSContextManager.Principal;
            var identidade = principal?.Identity;
            if (identidade?.IsAuthenticated != true || string.IsNullOrWhiteSpace(identidade.Name) ||
                identidade.Name.Length > 128 || principal.CodColigada != chave.CodColigada ||
                !(principal.CodFilial > 0))
                throw new InvalidOperationException("Usuário, coligada ou filial sem autorização para o teste IPM.");
            return principal;
        }

        internal static EmissaoIpm2203 LerMapeamento(string perfil)
        {
            var configuracao = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 65536
            };
            using (var texto = new StringReader(perfil))
            using (var leitor = XmlReader.Create(texto, configuracao))
                return (EmissaoIpm2203)new XmlSerializer(typeof(EmissaoIpm2203)).Deserialize(leitor);
        }
    }
}
