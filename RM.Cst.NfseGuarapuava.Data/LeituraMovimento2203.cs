using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib.Data;

namespace RM.Cst.NfseGuarapuava.Data
{
    internal static class LeituraMovimento2203
    {
        private const string Cabecalho = @"
SELECT m.CODFILIAL,m.NUMEROMOV,m.SERIE,m.DATAMOVIMENTO,m.DATAEMISSAO,m.DATASAIDA,
       m.VALORLIQUIDO,m.VALORDESC,m.VALORDESCCONDICIONAL,m.CODMUNSERVICO,m.CODETDMUNSERV,
       f.CGC,f.INSCMUN,f.CODMUNICIPIO,f.ESTADO,
       c.CGCCFO,c.NOME,c.PESSOAFISOUJUR,c.RUA,c.NUMERO,c.BAIRRO,c.CEP,c.CODMUNICIPIO,c.CODETD,tm.TIPODESTIN,
       mf.VLRDEDUCAOMATERIAL,mf.VLRDEDCAOSUBEMPREITADA,mf.VLRDEDUCAOOUTRO,n.STATUS AS StatusFiscalRm,n.NUMERONFSE AS NumeroNfse
FROM dbo.TMOV m
JOIN dbo.GFILIAL f ON f.CODCOLIGADA=m.CODCOLIGADA AND f.CODFILIAL=m.CODFILIAL
JOIN dbo.TTMV tm ON tm.CODCOLIGADA=m.CODCOLIGADA AND tm.CODTMV=m.CODTMV
LEFT JOIN dbo.FCFO c ON c.CODCOLIGADA=m.CODCOLCFO AND c.CODCFO=m.CODCFO
LEFT JOIN dbo.TMOVFISCAL mf ON mf.CODCOLIGADA=m.CODCOLIGADA AND mf.IDMOV=m.IDMOV
LEFT JOIN dbo.TNFEMUNICIPAL n ON n.CODCOLIGADA=m.CODCOLIGADA AND n.IDMOV=m.IDMOV
WHERE m.CODCOLIGADA=@coligada AND m.IDMOV=@movimento AND m.CODFILIAL=@filial
  AND m.CODTMV=@tipo AND m.DATAMOVIMENTO>=@inicio;";

        private const string Itens = @"
SELECT i.NSEQITMMOV,i.IDPRD,i.QUANTIDADE,i.PRECOUNITARIO,i.VALORTOTALITEM,i.VALORDESC,i.RATEIODESC,
       p.DESCRICAO,p.TIPO
FROM dbo.TITMMOV i
LEFT JOIN dbo.TPRD p ON p.CODCOLIGADA=i.CODCOLIGADA AND p.IDPRD=i.IDPRD
WHERE i.CODCOLIGADA=@coligada AND i.IDMOV=@movimento
ORDER BY i.NSEQITMMOV;";

        private const string Tributos = @"
SELECT t.NSEQITMMOV,t.CODTRB,d.TIPOTRIBFISC,t.TIPORECOLHIMENTO,t.BASEDECALCULO,t.ALIQUOTA,t.VALOR,
       t.NATOPERNFSE,t.SITTRIBUTARIA
FROM dbo.TTRBMOV t
LEFT JOIN dbo.DTRIBUTO d ON d.CODCOLIGADA=t.CODCOLIGADA AND d.CODTRB=t.CODTRB
WHERE t.CODCOLIGADA=@coligada AND t.IDMOV=@movimento
ORDER BY t.NSEQITMMOV,t.CODTRB;";

        private const string CodigosServico = @"
SELECT DISTINCT i.NSEQITMMOV,t.CODTRB,escopo.Origem,escopo.Municipio,cfg.CODIGOSERVICO,cfg.CODIGOSERVICOFEDERAL
FROM dbo.TMOV m
JOIN dbo.GFILIAL f ON f.CODCOLIGADA=m.CODCOLIGADA AND f.CODFILIAL=m.CODFILIAL
JOIN dbo.TITMMOV i ON i.CODCOLIGADA=m.CODCOLIGADA AND i.IDMOV=m.IDMOV
JOIN dbo.TTRBMOV t ON t.CODCOLIGADA=i.CODCOLIGADA AND t.IDMOV=i.IDMOV AND t.NSEQITMMOV=i.NSEQITMMOV
CROSS APPLY (VALUES (N'Filial',f.ESTADO,f.CODMUNICIPIO),
                    (N'Prestação',m.CODETDMUNSERV,m.CODMUNSERVICO)) escopo(Origem,Uf,Municipio)
LEFT JOIN dbo.DTRBMUNICIPIOPRD cfg ON cfg.CODCOLIGADA=i.CODCOLIGADA AND cfg.IDPRD=i.IDPRD
    AND cfg.CODTRB=t.CODTRB AND cfg.CODETDMUNICIPIO=escopo.Uf AND cfg.CODMUNICIPIO=escopo.Municipio
WHERE m.CODCOLIGADA=@coligada AND m.IDMOV=@movimento
ORDER BY i.NSEQITMMOV,t.CODTRB,escopo.Origem;";

        internal const string Consultas = Cabecalho + Itens + Tributos + CodigosServico;

        internal static Movimento2203 LerNaSessaoRm(IDbServices banco, MovimentoKey chave, int filial)
        {
            var cabecalho = banco.QuerySelect("TMOV",
                Cabecalho.Replace("@coligada", ":1").Replace("@movimento", ":2")
                    .Replace("@filial", ":3").Replace("@tipo", ":4").Replace("@inicio", ":5"),
                chave.CodColigada, chave.IdMov, filial, Movimento2203.CodigoTipo, Movimento2203.InicioRecorte);
            if (cabecalho == null || cabecalho.Rows.Count == 0)
                throw new InvalidOperationException("Movimento 2.2.03 fora do recorte ou da filial atual.");
            if (cabecalho.Rows.Count != 1)
                throw new InvalidOperationException("O movimento possui vínculos cadastrais ambíguos.");

            using (var leitor = new DataTableReader(new[]
            {
                cabecalho,
                LerTabela(banco, "TITMMOV", Itens, chave),
                LerTabela(banco, "TTRBMOV", Tributos, chave),
                LerTabela(banco, "DTRBMUNICIPIOPRD", CodigosServico, chave)
            }))
                return Mapear(leitor, chave, filial);
        }

        private static DataTable LerTabela(IDbServices banco, string tabela, string sql, MovimentoKey chave) =>
            banco.QuerySelect(tabela, sql.Replace("@coligada", ":1").Replace("@movimento", ":2"),
                chave.CodColigada, chave.IdMov)
            ?? throw new InvalidOperationException($"A consulta de {tabela} não devolveu a estrutura esperada.");

        internal static Movimento2203 Mapear(DbDataReader r, MovimentoKey chave, int filial)
        {
            if (!r.Read())
                throw new InvalidOperationException("Movimento 2.2.03 fora do recorte ou da filial atual.");

            var movimento = new Movimento2203
            {
                Chave = chave, CodFilial = filial, NumeroMovimento = CampoTexto(r, 1),
                SerieMovimento = CampoTexto(r, 2), DataMovimento = r.GetDateTime(3),
                DataEmissao = CampoData(r, 4), DataSaida = CampoData(r, 5), ValorLiquido = CampoDecimal(r, 6),
                DescontoMovimento = CampoDecimal(r, 7), DescontoCondicional = CampoDecimal(r, 8),
                MunicipioPrestacao = CampoTexto(r, 9), UfPrestacao = CampoTexto(r, 10),
                DocumentoPrestador = CampoTexto(r, 11), InscricaoMunicipalPrestador = CampoTexto(r, 12),
                MunicipioPrestador = CampoTexto(r, 13), UfPrestador = CampoTexto(r, 14),
                DocumentoTomador = CampoTexto(r, 15), NomeTomador = CampoTexto(r, 16), TipoTomadorRm = CampoTexto(r, 17),
                LogradouroTomador = CampoTexto(r, 18), NumeroEnderecoTomador = CampoTexto(r, 19),
                BairroTomador = CampoTexto(r, 20), CepTomador = CampoTexto(r, 21),
                MunicipioTomador = CampoTexto(r, 22), UfTomador = CampoTexto(r, 23), TipoDestinatarioRm = CampoTexto(r, 24),
                DeducaoMaterial = CampoDecimal(r, 25), DeducaoSubempreitada = CampoDecimal(r, 26),
                OutrasDeducoes = CampoDecimal(r, 27),
                StatusFiscalRm = CampoTexto(r, 28), NumeroNfse = CampoTexto(r, 29)
            };
            if (r.Read())
                throw new InvalidOperationException("O movimento possui vínculos cadastrais ambíguos.");

            movimento.Itens = LerColecao(r, item => new ItemMovimento2203
            {
                Sequencia = Convert.ToInt32(item[0]), IdProduto = Convert.ToInt32(item[1]),
                Quantidade = CampoDecimal(item, 2), ValorUnitario = CampoDecimal(item, 3),
                ValorTotalItem = CampoDecimal(item, 4), DescontoItem = CampoDecimal(item, 5),
                DescontoRateado = CampoDecimal(item, 6), DescricaoServico = CampoTexto(item, 7),
                TipoProdutoRm = CampoTexto(item, 8)
            });
            movimento.Tributos = LerColecao(r, tributo => new TributoMovimento2203
            {
                SequenciaItem = tributo.IsDBNull(0) ? (int?)null : Convert.ToInt32(tributo[0]),
                CodigoTributo = CampoTexto(tributo, 1), TipoTributoFiscal = CampoTexto(tributo, 2),
                TipoRecolhimento = CampoTexto(tributo, 3), BaseCalculo = CampoDecimal(tributo, 4),
                Aliquota = CampoDecimal(tributo, 5), Valor = CampoDecimal(tributo, 6),
                NaturezaOperacaoNfse = CampoTexto(tributo, 7), SituacaoTributariaRm = CampoTexto(tributo, 8)
            });
            movimento.CodigosServico = LerColecao(r, codigo => new CodigoServico2203
            {
                SequenciaItem = Convert.ToInt32(codigo[0]), CodigoTributo = CampoTexto(codigo, 1),
                OrigemMunicipio = CampoTexto(codigo, 2), Municipio = CampoTexto(codigo, 3),
                CodigoMunicipal = CampoTexto(codigo, 4), CodigoFederal = CampoTexto(codigo, 5)
            });
            return movimento;
        }

        private static IReadOnlyList<T> LerColecao<T>(DbDataReader leitor, Func<DbDataReader, T> ler)
        {
            if (!leitor.NextResult())
                throw new InvalidOperationException("A leitura fiscal retornou dados incompletos.");
            var resultados = new List<T>();
            while (leitor.Read())
                resultados.Add(ler(leitor));
            return resultados.AsReadOnly();
        }

        private static string CampoTexto(DbDataReader leitor, int indice) =>
            leitor.IsDBNull(indice) ? null : Convert.ToString(leitor[indice]).Trim();

        private static decimal? CampoDecimal(DbDataReader leitor, int indice) =>
            leitor.IsDBNull(indice) ? (decimal?)null : Convert.ToDecimal(leitor[indice]);

        private static DateTime? CampoData(DbDataReader leitor, int indice) =>
            leitor.IsDBNull(indice) ? (DateTime?)null : leitor.GetDateTime(indice);
    }
}
