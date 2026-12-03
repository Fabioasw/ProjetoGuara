using System;
using System.Collections.Generic;

namespace RM.Cst.NfseGuarapuava.Intf
{
    public sealed class Movimento2203
    {
        public const string CodigoTipo = "2.2.03";
        public static readonly DateTime InicioRecorte = new DateTime(2026, 1, 11);

        public MovimentoKey Chave { get; set; }
        public int CodFilial { get; set; }
        public string NumeroMovimento { get; set; }
        public string SerieMovimento { get; set; }
        public DateTime DataMovimento { get; set; }
        public DateTime? DataEmissao { get; set; }
        public DateTime? DataSaida { get; set; }
        public decimal? ValorLiquido { get; set; }
        public decimal? DescontoMovimento { get; set; }
        public decimal? DescontoCondicional { get; set; }
        public string MunicipioPrestacao { get; set; }
        public string UfPrestacao { get; set; }
        public string DocumentoPrestador { get; set; }
        public string InscricaoMunicipalPrestador { get; set; }
        public string MunicipioPrestador { get; set; }
        public string UfPrestador { get; set; }
        public string DocumentoTomador { get; set; }
        public string NomeTomador { get; set; }
        public string TipoTomadorRm { get; set; }
        public string LogradouroTomador { get; set; }
        public string NumeroEnderecoTomador { get; set; }
        public string BairroTomador { get; set; }
        public string CepTomador { get; set; }
        public string MunicipioTomador { get; set; }
        public string UfTomador { get; set; }
        public string TipoDestinatarioRm { get; set; }
        public decimal? DeducaoMaterial { get; set; }
        public decimal? DeducaoSubempreitada { get; set; }
        public decimal? OutrasDeducoes { get; set; }
        public string StatusFiscalRm { get; set; }
        public string NumeroNfse { get; set; }
        public IReadOnlyList<ItemMovimento2203> Itens { get; set; }
        public IReadOnlyList<TributoMovimento2203> Tributos { get; set; }
        public IReadOnlyList<CodigoServico2203> CodigosServico { get; set; }
    }

    public sealed class ItemMovimento2203
    {
        public int Sequencia { get; set; }
        public int IdProduto { get; set; }
        public decimal? Quantidade { get; set; }
        public decimal? ValorUnitario { get; set; }
        public decimal? ValorTotalItem { get; set; }
        public decimal? DescontoItem { get; set; }
        public decimal? DescontoRateado { get; set; }
        public string DescricaoServico { get; set; }
        public string TipoProdutoRm { get; set; }
    }

    public sealed class TributoMovimento2203
    {
        public int? SequenciaItem { get; set; }
        public string CodigoTributo { get; set; }
        public string TipoTributoFiscal { get; set; }
        public string TipoRecolhimento { get; set; }
        public decimal? BaseCalculo { get; set; }
        public decimal? Aliquota { get; set; }
        public decimal? Valor { get; set; }
        public string NaturezaOperacaoNfse { get; set; }
        public string SituacaoTributariaRm { get; set; }
    }

    public sealed class CodigoServico2203
    {
        public int SequenciaItem { get; set; }
        public string CodigoTributo { get; set; }
        public string OrigemMunicipio { get; set; }
        public string Municipio { get; set; }
        public string CodigoMunicipal { get; set; }
        public string CodigoFederal { get; set; }
    }
}
