using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using RM.Cst.NfseGuarapuava.Intf;

namespace RM.Cst.NfseGuarapuava.Data
{
    internal static class GeradorXmlNfseIpm
    {
        private static readonly CultureInfo CulturaIpm = CultureInfo.GetCultureInfo("pt-BR");

        public static MovimentoFiscal Preparar(Movimento2203 movimento, EmissaoIpm2203 emissao)
        {
            if (emissao?.MapeamentoConfirmado != true)
                throw new InvalidOperationException("Confirme o mapeamento fiscal do 2.2.03 antes de gerar o XML IPM.");
            if (emissao.RequerAssinaturaDigital != false)
                throw new InvalidOperationException("Confirme a regra de assinatura digital da filial. A geração assinada está pendente.");
            if (!emissao.RequerRps.HasValue || !emissao.RequerUnidades.HasValue)
                throw new InvalidOperationException("Confirme se a filial usa RPS e unidades de serviço.");
            if (emissao.RequerRps.Value != (emissao.Rps != null))
                throw new InvalidOperationException("O bloco RPS deve corresponder à configuração confirmada para a filial.");
            if (movimento?.Chave == null || movimento.CodFilial <= 0 ||
                movimento.DataMovimento < Movimento2203.InicioRecorte)
                throw new InvalidOperationException("O XML exige um movimento 2.2.03 do recorte.");

            var identificador = Texto("identificador", emissao.IdentificadorFiscal, 80);
            var documentoPrestador = Documento("prestador/cpfcnpj", movimento.DocumentoPrestador);
            var itens = movimento.Itens;
            var confirmados = emissao.Itens;
            if (itens == null || confirmados == null || itens.Count == 0 || itens.Count != confirmados.Count
                || itens.Any(i => i == null || i.Sequencia <= 0) || confirmados.Any(i => i == null)
                || itens.Select(i => i.Sequencia).Distinct().Count() != itens.Count
                || confirmados.Select(i => i.SequenciaItem).Distinct().Count() != confirmados.Count)
                throw new InvalidOperationException("Confirme uma única configuração fiscal por item do movimento.");

            var porSequencia = confirmados.ToDictionary(i => i.SequenciaItem);
            var raiz = new XElement("nfse",
                new XElement("identificador", identificador),
                CriarRps(emissao.Rps),
                CriarCabecalho(emissao),
                new XElement("prestador",
                    new XElement("cpfcnpj", documentoPrestador),
                    new XElement("cidade", Digitos("prestador/cidade", emissao.CidadeTomPrestador, 9))),
                CriarTomador(movimento, emissao),
                new XElement("itens", itens.OrderBy(i => i.Sequencia).Select(item =>
                {
                    if (!porSequencia.TryGetValue(item.Sequencia, out var confirmado))
                        throw new InvalidOperationException($"Falta o mapeamento IPM do item {item.Sequencia}.");
                    return CriarItem(item, confirmado, emissao.RequerUnidades.Value);
                })));

            using (var buffer = new MemoryStream())
            {
                using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
                    raiz.Save(writer);
                return new MovimentoFiscal
                {
                    CodFilial = movimento.CodFilial,
                    Emissor = "IPM",
                    EscopoFiscal = documentoPrestador,
                    IdentificadorFiscal = identificador,
                    XmlEnvio = buffer.ToArray()
                };
            }
        }

        private static XElement CriarRps(RpsIpm2203 rps)
        {
            if (rps == null)
                return null;
            if (!rps.Emissao.HasValue || rps.Emissao.Value == DateTime.MinValue)
                throw new InvalidOperationException("Confirme a data e a hora de emissão do RPS.");

            var emissao = rps.Emissao.Value;
            return new XElement("rps",
                new XElement("nro_recibo_provisorio", Digitos("nro_recibo_provisorio", rps.Numero, 9)),
                new XElement("serie_recibo_provisorio", Digitos("serie_recibo_provisorio", rps.Serie, 2)),
                new XElement("data_emissao_recibo_provisorio", emissao.ToString("dd'/'MM'/'yyyy", CulturaIpm)),
                new XElement("hora_emissao_recibo_provisorio", emissao.ToString("HH':'mm':'ss", CulturaIpm)));
        }

        private static XElement CriarCabecalho(EmissaoIpm2203 emissao)
        {
            if (!emissao.DataFatoGerador.HasValue || emissao.DataFatoGerador.Value == DateTime.MinValue)
                throw new InvalidOperationException("Informe a data do fato gerador confirmada para o movimento.");

            return new XElement("nf",
                OpcionalDigitos("serie_nfse", emissao.SerieNfse, 9),
                new XElement("data_fato_gerador", emissao.DataFatoGerador.Value.ToString("dd'/'MM'/'yyyy", CulturaIpm)),
                Valor("valor_total", emissao.ValorTotal),
                Valor("valor_desconto", emissao.ValorDesconto, obrigatorio: false),
                Valor("valor_ir", emissao.ValorIr, obrigatorio: false),
                Valor("valor_inss", emissao.ValorInss, obrigatorio: false),
                Valor("valor_contribuicao_social", emissao.ValorCsll, obrigatorio: false),
                Valor("valor_pis", emissao.ValorPis, obrigatorio: false),
                Valor("valor_cofins", emissao.ValorCofins, obrigatorio: false));
        }

        private static XElement CriarTomador(Movimento2203 movimento, EmissaoIpm2203 emissao)
        {
            var tipo = emissao.TipoTomador?.Trim();
            if (tipo != "F" && tipo != "J")
                throw new InvalidOperationException("Confirme o tomador nacional como pessoa física ou jurídica.");
            var documento = Documento("tomador/cpfcnpj", movimento.DocumentoTomador);
            if (documento.Length != (tipo == "F" ? 11 : 14))
                throw new InvalidOperationException("O CPF/CNPJ do tomador diverge do tipo de pessoa.");

            return new XElement("tomador",
                new XElement("tipo", tipo),
                new XElement("cpfcnpj", documento),
                new XElement("nome_razao_social", Texto("tomador/nome_razao_social", movimento.NomeTomador, 200)),
                OpcionalTexto("logradouro", movimento.LogradouroTomador, 70),
                OpcionalTexto("numero_residencia", movimento.NumeroEnderecoTomador, 8),
                OpcionalTexto("bairro", movimento.BairroTomador, 30),
                new XElement("cidade", Digitos("tomador/cidade", emissao.CidadeTomTomador, 9)),
                OpcionalDigitos("cep", RemoverMascara(movimento.CepTomador), 8));
        }

        private static XElement CriarItem(ItemMovimento2203 item, ItemEmissaoIpm2203 confirmado, bool requerUnidades)
        {
            if (!confirmado.TributaMunicipioPrestador.HasValue || !confirmado.SituacaoTributaria.HasValue)
                throw new InvalidOperationException($"Confirme o município de tributação e a situação de ISS do item {item.Sequencia}.");
            if (!requerUnidades && !string.IsNullOrWhiteSpace(confirmado.CodigoUnidade))
                throw new InvalidOperationException($"O item {item.Sequencia} tem unidade sem previsão na configuração da filial.");

            return new XElement("lista",
                new XElement("tributa_municipio_prestador", confirmado.TributaMunicipioPrestador.Value ? "1" : "0"),
                new XElement("codigo_local_prestacao_servico", Digitos("codigo_local_prestacao_servico", confirmado.CodigoLocalPrestacao, 9)),
                requerUnidades ? new XElement("unidade_codigo", Digitos("unidade_codigo", confirmado.CodigoUnidade, 9)) : null,
                requerUnidades ? Valor("unidade_quantidade", item.Quantidade) : null,
                requerUnidades ? Valor("unidade_valor_unitario", item.ValorUnitario) : null,
                new XElement("codigo_item_lista_servico", Digitos("codigo_item_lista_servico", confirmado.CodigoLc116, 9)),
                new XElement("codigo_atividade", Digitos("codigo_atividade", confirmado.CodigoAtividade, 9)),
                new XElement("descritivo", Texto("descritivo", item.DescricaoServico, 1000)),
                Valor("aliquota_item_lista_servico", confirmado.AliquotaIss),
                new XElement("situacao_tributaria", Digitos("situacao_tributaria",
                    confirmado.SituacaoTributaria.Value.ToString(CultureInfo.InvariantCulture), 4)),
                Valor("valor_tributavel", confirmado.ValorTributavel),
                Valor("valor_deducao", confirmado.ValorDeducao, obrigatorio: false),
                Valor("valor_issrf", confirmado.ValorIssRetido, obrigatorio: false));
        }

        private static XElement Valor(string nome, decimal? valor, bool obrigatorio = true)
        {
            if (!valor.HasValue && !obrigatorio)
                return null;
            if (!valor.HasValue || valor.Value < 0)
                throw new InvalidOperationException($"Confirme o campo fiscal {nome}.");

            var texto = valor.Value.ToString("0.00##########################", CulturaIpm);
            if (texto.Length > 15)
                throw new InvalidOperationException($"O valor de {nome} excede o tamanho aceito pela IPM.");
            return new XElement(nome, texto);
        }

        private static XElement OpcionalTexto(string nome, string valor, int limite) =>
            string.IsNullOrWhiteSpace(valor) ? null : new XElement(nome, Texto(nome, valor, limite));

        private static XElement OpcionalDigitos(string nome, string valor, int limite) =>
            string.IsNullOrWhiteSpace(valor) ? null : new XElement(nome, Digitos(nome, valor, limite));

        private static string Documento(string nome, string valor)
        {
            var digitos = Digitos(nome, RemoverMascara(valor), 14);
            if (digitos.Length != 11 && digitos.Length != 14)
                throw new InvalidOperationException($"Informe um CPF/CNPJ no campo {nome}.");
            return digitos;
        }

        private static string RemoverMascara(string valor) => valor == null ? null : Regex.Replace(valor, @"[.\-/\s]", "");

        private static string Digitos(string nome, string valor, int limite)
        {
            var texto = Texto(nome, valor, limite);
            if (!Regex.IsMatch(texto, @"\A[0-9]+\z"))
                throw new InvalidOperationException($"O campo {nome} deve conter apenas dígitos.");
            return texto;
        }

        private static string Texto(string nome, string valor, int limite)
        {
            var texto = valor?.Trim();
            if (string.IsNullOrEmpty(texto) || texto.Length > limite)
                throw new InvalidOperationException($"Confirme o campo {nome} dentro do tamanho aceito pela IPM.");
            return texto;
        }
    }
}
