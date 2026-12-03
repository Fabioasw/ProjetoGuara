using System;
using System.Runtime.Serialization;
using RM.Lib;

namespace RM.Cst.NfseGuarapuava.Intf
{
    [Serializable]
    [DataContract(Namespace = "http://www.totvs.com.br/RM/")]
    public sealed class CstNfseTransmitirParams : RMSParamsProc
    {
        public const string NomeProcesso = "CstNfseTransmitirProcData";
        [DataMember] public int CodColigadaMovimento { get; set; }
        [DataMember] public int IdMov { get; set; }
        [DataMember] public bool SomenteTeste { get; set; }
        [DataMember] public bool ConsultarRetornoTeste { get; set; }
        [DataMember] public bool GerarXmlTeste { get; set; }
        [DataMember] public bool ModoOficial { get; set; }
        [DataMember] public string IdentificadorTeste { get; set; }
        [DataMember] public string HashXmlTeste { get; set; }
        [DataMember] public string XmlEnvioTeste { get; set; }
        [DataMember] public string XmlRetornoTeste { get; set; }
        [DataMember] public string LinkOficial { get; set; }
        [DataMember] public string ResumoFiscalOficial { get; set; }
    }

    public enum SituacaoFiscal
    {
        Reservada = 1,
        EnvioIniciado = 2,
        Indeterminada = 3,
        Autorizada = 4,
        Rejeitada = 5,
        VerificacaoPendente = 6
    }

    public enum SituacaoRm
    {
        AguardandoRetorno = 0,
        Pendente = 1,
        Atualizada = 2
    }

    public sealed class MovimentoKey
    {
        public MovimentoKey(int codColigada, int idMov)
        {
            if (codColigada <= 0 || idMov <= 0)
                throw new ArgumentOutOfRangeException(nameof(idMov), "Informe coligada e movimento válidos.");

            CodColigada = codColigada;
            IdMov = idMov;
        }

        public int CodColigada { get; }
        public int IdMov { get; }
    }

    public sealed class MovimentoFiscal
    {
        public int CodFilial { get; set; }
        public string Emissor { get; set; }
        public string EscopoFiscal { get; set; }
        public string IdentificadorFiscal { get; set; }
        public byte[] XmlEnvio { get; set; }
    }

    public enum TipoRetorno
    {
        Inconclusivo,
        AusenciaConfirmada,
        Autorizada,
        Rejeitada,
        TesteValido
    }

    public sealed class RetornoFiscal
    {
        public TipoRetorno Tipo { get; set; }
        public byte[] Xml { get; set; }
        public int? StatusHttp { get; set; }
        public int? CodigoEmissor { get; set; }
        public string Numero { get; set; }
        public string CodigoVerificacao { get; set; }
        public string Protocolo { get; set; }
    }

    public interface IIntegracaoFiscalRm
    {
        void ValidarAcesso(string usuario, MovimentoKey movimento);
        MovimentoFiscal PrepararMovimento(MovimentoKey movimento);
        RetornoFiscal VerificarEmissaoAnterior(MovimentoKey movimento, MovimentoFiscal fiscal);
        RetornoFiscal Transmitir(MovimentoFiscal fiscal, byte[] xmlPersistido);
        RetornoFiscal ConsultarTransmissao(MovimentoKey movimento, MovimentoFiscal fiscal);
        // Deve verificar a identidade fiscal existente, ser idempotente e preservar notas de outra emissão.
        void AplicarRetornoNoRm(MovimentoKey movimento, RetornoFiscal autorizado);
    }
}
