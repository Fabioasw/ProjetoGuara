using System;
using System.Data;
using System.IO;
using System.Text;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib;
using RM.Lib.Server;

namespace RM.Cst.NfseGuarapuava.Data
{
    public sealed class CstNfsePendenciasData : RMSDataServer
    {
        protected override void DoGetDataSet(out DataSet dataSet)
        {
            dataSet = new DataSet("CstdsPendenciasNfse");
            GarantirEsquema(dataSet);
        }

        private static void GarantirEsquema(DataSet dataSet)
        {
            if (dataSet.Tables.Contains(PendenciasNfse.Tabela))
                return;

            var tabela = dataSet.Tables.Add(PendenciasNfse.Tabela);
            tabela.Columns.Add("CodColigada", typeof(int));
            tabela.Columns.Add("IdMov", typeof(int));
            tabela.Columns.Add("CodFilial", typeof(int));
            tabela.Columns.Add("CodTmv", typeof(string));
            tabela.Columns.Add("DataMovimento", typeof(DateTime));
            tabela.Columns.Add("Situacao", typeof(string));
            tabela.Columns.Add("NumeroMovimento", typeof(string));
            tabela.Columns.Add("Tomador", typeof(string));
            tabela.Columns.Add("ValorLiquido", typeof(decimal));
            tabela.PrimaryKey = new[] { tabela.Columns["CodColigada"], tabela.Columns["IdMov"] };
            CriarCampos(dataSet, PendenciasNfse.Movimento, "Campo", "Valor");
            CriarCampos(dataSet, PendenciasNfse.Itens, "Item", "Produto", "Servico", "Quantidade", "Unitario", "Total");
            CriarCampos(dataSet, PendenciasNfse.Tributos, "Item", "Codigo", "Recolhimento", "Base", "Aliquota", "Valor");
            CriarCampos(dataSet, PendenciasNfse.CodigosServico, "Item", "Tributo", "Origem", "Municipio", "Municipal", "Federal");
            CriarCampos(dataSet, PendenciasNfse.Xml, "Mensagem", "Conteudo");
            CriarCampos(dataSet, PendenciasNfse.XmlPrevia, "Mensagem", "Conteudo");
        }

        protected override void DoReadView(DataSet dataSet, object[] filter, object ownerData)
        {
            var principal = ObterPrincipal();
            GarantirEsquema(dataSet);
            var tabela = dataSet.Tables[PendenciasNfse.Tabela];
            tabela.Clear();
            if (!PerfisDisponiveis())
                return;

            var temControle = ControleDisponivel();
            var situacaoControle = temControle ? @"
                    WHEN t.SituacaoFiscal = 4 THEN N'Autorizada · conector'
                    WHEN t.SituacaoFiscal = 5 THEN N'Rejeitada · conector'
                    WHEN t.SituacaoFiscal = 3 THEN N'Retorno indeterminado'
                    WHEN t.SituacaoFiscal = 2 THEN N'Envio iniciado'
                    WHEN t.SituacaoFiscal = 6 THEN N'Verificação fiscal pendente'
                    WHEN t.SituacaoFiscal = 1 THEN N'Transmissão reservada'" : string.Empty;
            var vinculoControle = temControle
                ? "LEFT JOIN dbo.ZDEVNFSETRANSMISSAO t ON t.CodColigada=m.CODCOLIGADA AND t.IdMov=m.IDMOV"
                : string.Empty;
            var movimentos = DBS.QuerySelect("TMOV", $@"
SELECT CONVERT(int,m.CODCOLIGADA) AS CodColigada,m.IDMOV AS IdMov,
       CONVERT(int,m.CODFILIAL) AS CodFilial,m.CODTMV AS CodTmv,
       m.DATAMOVIMENTO AS DataMovimento,m.NUMEROMOV AS NumeroMovimento,
       c.NOME AS Tomador,m.VALORLIQUIDO AS ValorLiquido,
       CASE WHEN n.STATUS='A' THEN N'Autorizada no RM'
            WHEN n.STATUS='C' THEN N'Cancelada no RM'
            WHEN n.STATUS='P' THEN N'Envio pendente no RM'
            WHEN n.STATUS='R' THEN N'Rejeitada no RM'
            WHEN n.STATUS='I' THEN N'Inconsistente no RM'
            {situacaoControle}
            WHEN n.IDMOV IS NOT NULL THEN N'Registrada no RM'
            ELSE N'Sem registro fiscal no RM' END AS Situacao
FROM dbo.TMOV m
JOIN dbo.ZDEVNFSECONFIGTESTE p ON p.CodColigada=m.CODCOLIGADA AND p.CodFilial=m.CODFILIAL AND p.IdMov=m.IDMOV
LEFT JOIN dbo.FCFO c ON c.CODCOLIGADA=m.CODCOLCFO AND c.CODCFO=m.CODCFO
LEFT JOIN dbo.TNFEMUNICIPAL n ON n.CODCOLIGADA=m.CODCOLIGADA AND n.IDMOV=m.IDMOV
{vinculoControle}
WHERE m.CODCOLIGADA=:1 AND m.CODFILIAL=:2 AND m.CODTMV=:3 AND m.DATAMOVIMENTO>=:4 AND p.Ativa=1;",
                principal.CodColigada.Value, principal.CodFilial.Value,
                Movimento2203.CodigoTipo, Movimento2203.InicioRecorte);

            if (movimentos == null)
                throw new InvalidOperationException("A consulta nativa do RM não devolveu a tabela de movimentos.");

            foreach (DataRow movimento in movimentos.Rows)
            {
                tabela.Rows.Add(movimento["CodColigada"], movimento["IdMov"], movimento["CodFilial"],
                    movimento["CodTmv"], movimento["DataMovimento"], movimento["Situacao"],
                    movimento["NumeroMovimento"], movimento["Tomador"], movimento["ValorLiquido"]);
            }

            tabela.AcceptChanges();
        }

        protected override void DoReadRecord(DataSet dataSet, object[] primaryKey, object ownerData)
        {
            var principal = ObterPrincipal();
            if (primaryKey == null || primaryKey.Length != 2 ||
                !int.TryParse(Convert.ToString(primaryKey[0]), out var coligada) || coligada != principal.CodColigada ||
                !int.TryParse(Convert.ToString(primaryKey[1]), out var idMov) || idMov <= 0 ||
                !PerfilAtivo(coligada, principal.CodFilial.Value, idMov))
                throw new InvalidOperationException("Seleção de movimento inválida para a sessão atual.");

            GarantirEsquema(dataSet);
            var chave = new MovimentoKey(coligada, idMov);
            var dados = LeituraMovimento2203.LerNaSessaoRm(DBS, chave, principal.CodFilial.Value);
            foreach (DataTable tabela in dataSet.Tables)
                tabela.Clear();

            dataSet.Tables[PendenciasNfse.Tabela].Rows.Add(coligada, idMov, dados.CodFilial,
                Movimento2203.CodigoTipo, dados.DataMovimento, "Consultado", dados.NumeroMovimento, dados.NomeTomador,
                dados.ValorLiquido.HasValue ? (object)dados.ValorLiquido.Value : DBNull.Value);
            var resumo = dataSet.Tables[PendenciasNfse.Movimento];
            resumo.Rows.Add("Identificação", $"{coligada}/{idMov} · Filial {dados.CodFilial}");
            resumo.Rows.Add("Número e série", $"{dados.NumeroMovimento} / {dados.SerieMovimento}");
            resumo.Rows.Add("Data do movimento", dados.DataMovimento.ToString("dd/MM/yyyy"));
            resumo.Rows.Add("Emissão no RM", dados.DataEmissao?.ToString("dd/MM/yyyy"));
            resumo.Rows.Add("Saída no RM", dados.DataSaida?.ToString("dd/MM/yyyy"));
            resumo.Rows.Add("Tomador", dados.NomeTomador);
            resumo.Rows.Add("Município da prestação (RM)", $"{dados.MunicipioPrestacao} {dados.UfPrestacao}".Trim());
            resumo.Rows.Add("Valor líquido no RM", Numero(dados.ValorLiquido));
            resumo.Rows.Add("Desconto do movimento", Numero(dados.DescontoMovimento));
            resumo.Rows.Add("Status fiscal nativo", dados.StatusFiscalRm);
            resumo.Rows.Add("Número da NFS-e", dados.NumeroNfse);

            foreach (var item in dados.Itens)
                dataSet.Tables[PendenciasNfse.Itens].Rows.Add(item.Sequencia, item.IdProduto, item.DescricaoServico,
                    Numero(item.Quantidade), Numero(item.ValorUnitario), Numero(item.ValorTotalItem));
            foreach (var tributo in dados.Tributos)
                dataSet.Tables[PendenciasNfse.Tributos].Rows.Add(tributo.SequenciaItem, tributo.CodigoTributo, tributo.TipoRecolhimento,
                    Numero(tributo.BaseCalculo), Numero(tributo.Aliquota), Numero(tributo.Valor));
            foreach (var codigo in dados.CodigosServico)
                dataSet.Tables[PendenciasNfse.CodigosServico].Rows.Add(codigo.SequenciaItem, codigo.CodigoTributo,
                    codigo.OrigemMunicipio, codigo.Municipio, codigo.CodigoMunicipal, codigo.CodigoFederal);

            var tabelaXml = dataSet.Tables[PendenciasNfse.Xml];
            var xml = LerXmlRegistrado(chave, dados.CodFilial);
            if (xml?.Length > 0)
                tabelaXml.Rows.Add("XML de envio registrado no controle fiscal.", LerTextoXml(xml));
            else
                tabelaXml.Rows.Add("Nenhum XML de envio registrado. Clique em Gerar prévia para conferir o rascunho.", string.Empty);

            dataSet.Tables[PendenciasNfse.XmlPrevia].Rows.Add(
                "Estrutura IPM em memória · Campos vazios indicam dados pendentes ou opcionais.",
                GeradorXmlNfseIpm.GerarRascunho(dados));
            dataSet.AcceptChanges();
        }

        private static CorporePrincipal ObterPrincipal()
        {
            var principal = RMSContextManager.Principal;
            if (principal?.Identity?.IsAuthenticated != true || !(principal.CodColigada > 0) || !(principal.CodFilial > 0))
                throw new InvalidOperationException("Coligada ou filial da sessão do RM Host indisponível.");
            return principal;
        }

        private bool PerfisDisponiveis()
        {
            var tabela = DBS.QuerySelect("ZDEVNFSECONFIGTESTE",
                "SELECT COALESCE(OBJECT_ID(N'dbo.ZDEVNFSECONFIGTESTE', N'U'), 0) AS IdTabela");
            return tabela?.Rows.Count == 1 && Convert.ToInt32(tabela.Rows[0]["IdTabela"]) != 0;
        }

        private bool PerfilAtivo(int coligada, int filial, int idMov)
        {
            if (!PerfisDisponiveis())
                return false;
            var perfil = DBS.QuerySelect("ZDEVNFSECONFIGTESTE", @"
SELECT IdMov FROM dbo.ZDEVNFSECONFIGTESTE
WHERE CodColigada=:1 AND CodFilial=:2 AND IdMov=:3 AND Ativa=1;", coligada, filial, idMov);
            return perfil?.Rows.Count == 1;
        }

        private bool ControleDisponivel()
        {
            var controle = DBS.QuerySelect("GuaraNfseControle",
                "SELECT COALESCE(OBJECT_ID(N'dbo.ZDEVNFSETRANSMISSAO', N'U'), 0) AS IdControle");
            return controle?.Rows.Count == 1 && Convert.ToInt32(controle.Rows[0]["IdControle"]) != 0;
        }

        private byte[] LerXmlRegistrado(MovimentoKey chave, int filial)
        {
            if (!ControleDisponivel())
                return null;

            var registro = DBS.QuerySelect("ZDEVNFSETRANSMISSAO", @"
SELECT CASE WHEN DATALENGTH(XmlEnvio) <= 8388608 THEN XmlEnvio END AS XmlEnvio
FROM dbo.ZDEVNFSETRANSMISSAO
WHERE CodColigada=:1 AND IdMov=:2 AND CodFilial=:3;",
                chave.CodColigada, chave.IdMov, filial);
            return registro?.Rows.Count == 1 ? registro.Rows[0]["XmlEnvio"] as byte[] : null;
        }

        private static void CriarCampos(DataSet dados, string nome, params string[] colunas)
        {
            var tabela = dados.Tables.Add(nome);
            foreach (var coluna in colunas)
                tabela.Columns.Add(coluna, typeof(string));
        }

        private static string Numero(decimal? valor) =>
            valor?.ToString("0.00######", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

        private static string LerTextoXml(byte[] xml)
        {
            using (var buffer = new MemoryStream(xml, writable: false))
            using (var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                return reader.ReadToEnd();
        }

        protected override void DoSaveRecord(DataSet dataSet, out int rowsAffected, object ownerData)
        {
            throw new NotSupportedException("A tela de pendências permite somente consulta.");
        }
    }
}
