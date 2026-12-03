using System;
using System.Collections.Generic;

namespace RM.Cst.NfseGuarapuava.Intf
{
    // Dados resolvidos pela parametrização fiscal, antes de serializar o 2.2.03.
    public sealed class EmissaoIpm2203
    {
        public bool MapeamentoConfirmado { get; set; }
        public bool? RequerAssinaturaDigital { get; set; }
        public bool? RequerRps { get; set; }
        public bool? RequerUnidades { get; set; }
        public RpsIpm2203 Rps { get; set; }
        public string IdentificadorFiscal { get; set; }
        public string SerieNfse { get; set; }
        public DateTime? DataFatoGerador { get; set; }
        public decimal? ValorTotal { get; set; }
        public decimal? ValorDesconto { get; set; }
        public decimal? ValorIr { get; set; }
        public decimal? ValorInss { get; set; }
        public decimal? ValorCsll { get; set; }
        public decimal? ValorPis { get; set; }
        public decimal? ValorCofins { get; set; }
        public string CidadeTomPrestador { get; set; }
        public string CidadeTomTomador { get; set; }
        public string TipoTomador { get; set; }
        public IReadOnlyList<ItemEmissaoIpm2203> Itens { get; set; }
    }

    public sealed class RpsIpm2203
    {
        public string Numero { get; set; }
        public string Serie { get; set; }
        public DateTime? Emissao { get; set; }
    }

    public sealed class ItemEmissaoIpm2203
    {
        public int SequenciaItem { get; set; }
        public string CodigoLc116 { get; set; }
        public string CodigoAtividade { get; set; }
        public string CodigoLocalPrestacao { get; set; }
        public string CodigoUnidade { get; set; }
        public bool? TributaMunicipioPrestador { get; set; }
        public int? SituacaoTributaria { get; set; }
        public decimal? AliquotaIss { get; set; }
        public decimal? ValorTributavel { get; set; }
        public decimal? ValorDeducao { get; set; }
        public decimal? ValorIssRetido { get; set; }
    }

    public sealed class ChaveConsultaIpm
    {
        public string CodigoAutenticidade { get; set; }
        public string NumeroNfse { get; set; }
        public string SerieNfse { get; set; }
        public string CadastroEconomico { get; set; }
    }
}
