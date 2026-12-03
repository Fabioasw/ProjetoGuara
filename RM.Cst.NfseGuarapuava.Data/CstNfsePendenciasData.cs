using System;
using System.Configuration;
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
        }

        protected override void DoReadView(DataSet dataSet, object[] filter, object ownerData)
        {
            var principal = ObterPrincipal();
            var repositorio = CriarRepositorio();
            var tabela = dataSet.Tables[PendenciasNfse.Tabela];
            tabela.Clear();
            repositorio.ListarPendencias(tabela, principal.CodColigada.Value, principal.CodFilial.Value);
        }

        protected override void DoReadRecord(DataSet dataSet, object[] primaryKey, object ownerData)
        {
            var principal = ObterPrincipal();
            if (primaryKey == null || primaryKey.Length != 2 ||
                !int.TryParse(Convert.ToString(primaryKey[0]), out var coligada) || coligada != principal.CodColigada ||
                !int.TryParse(Convert.ToString(primaryKey[1]), out var idMov) || idMov <= 0)
                throw new InvalidOperationException("Seleção de movimento inválida para a sessão atual.");

            var repositorio = CriarRepositorio();
            var chave = new MovimentoKey(coligada, idMov);
            var dados = repositorio.LerMovimento2203(chave, principal.CodFilial.Value);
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
            var xml = repositorio.LerXmlEnvio(chave, dados.CodFilial);
            if (xml?.Length > 0)
                tabelaXml.Rows.Add("XML de envio registrado no controle fiscal.", LerTextoXml(xml));
            else if (ownerData is bool gerar && gerar)
                GerarPrevia(tabelaXml, principal.Identity.Name, dados);
            else
                tabelaXml.Rows.Add("Nenhum XML gravado. Use Gerar prévia para verificar o mapeamento.", string.Empty);

            dataSet.AcceptChanges();
        }

        private static void GerarPrevia(DataTable tabela, string usuario, Movimento2203 dados)
        {
            var nome = ConfigurationManager.AppSettings["GuaraNfse.Integracao"];
            var tipo = string.IsNullOrWhiteSpace(nome) ? null :
                typeof(IntegracaoIpmRm).Assembly.GetType(nome, throwOnError: false);
            if (tipo == null || tipo.IsAbstract || !typeof(IntegracaoIpmRm).IsAssignableFrom(tipo))
            {
                tabela.Rows.Add("Prévia bloqueada. Configure a integração e o mapeamento fiscal da filial no RM Host.", string.Empty);
                return;
            }

            var integracao = (IntegracaoIpmRm)Activator.CreateInstance(tipo);
            integracao.ValidarAcesso(usuario, dados.Chave);
            try
            {
                var previa = integracao.PrepararXml(dados);
                tabela.Rows.Add("Prévia do XML em memória.", LerTextoXml(previa.XmlEnvio));
            }
            catch (InvalidOperationException)
            {
                tabela.Rows.Add("Prévia bloqueada. Confira total fiscal, fato gerador, códigos e requisitos de assinatura da filial.", string.Empty);
            }
        }

        private static CorporePrincipal ObterPrincipal()
        {
            var principal = RMSContextManager.Principal;
            if (principal?.Identity?.IsAuthenticated != true || !(principal.CodColigada > 0) || !(principal.CodFilial > 0))
                throw new InvalidOperationException("Coligada ou filial da sessão do RM Host indisponível.");
            return principal;
        }

        private static TransmissaoRepository CriarRepositorio()
        {
            var conexao = ConfigurationManager.ConnectionStrings["GuaraNfse"]?.ConnectionString;
            if (string.IsNullOrWhiteSpace(conexao))
                throw new InvalidOperationException("A conexão de consulta da NFS-e não está configurada.");
            return new TransmissaoRepository(conexao);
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
