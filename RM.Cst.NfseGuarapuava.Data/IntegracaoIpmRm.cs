using System;
using System.Configuration;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib;

namespace RM.Cst.NfseGuarapuava.Data
{
    public abstract class IntegracaoIpmRm : IIntegracaoFiscalRm
    {
        public abstract void ValidarAcesso(string usuario, MovimentoKey movimento);
        public abstract RetornoFiscal VerificarEmissaoAnterior(MovimentoKey movimento, MovimentoFiscal fiscal);
        public abstract void AplicarRetornoNoRm(MovimentoKey movimento, RetornoFiscal autorizado);

        protected abstract EmissaoIpm2203 MapearEmissao(Movimento2203 movimento);
        protected abstract ChaveConsultaIpm ObterChaveConsulta(MovimentoKey movimento, MovimentoFiscal fiscal);

        // A implementação do Host reutiliza a sessão do mesmo contribuinte e endpoint.
        protected abstract ClienteNfseIpm ClienteDaFilial(MovimentoFiscal fiscal);

        public MovimentoFiscal PrepararMovimento(MovimentoKey movimento)
        {
            var dados = LerMovimento2203(movimento);
            return PrepararXml(dados);
        }

        internal MovimentoFiscal PrepararXml(Movimento2203 dados) =>
            GeradorXmlNfseIpm.Preparar(dados, MapearEmissao(dados));

        // Chamar após validar o acesso do operador ao movimento.
        protected Movimento2203 LerMovimento2203(MovimentoKey movimento)
        {
            var principal = RMSContextManager.Principal;
            var filial = principal?.CodFilial ?? 0;
            if (principal?.Identity?.IsAuthenticated != true || principal.CodColigada != movimento.CodColigada || filial <= 0)
                throw new InvalidOperationException("Coligada ou filial autenticada do movimento indisponível.");

            var conexao = ConfigurationManager.ConnectionStrings["GuaraNfse"]?.ConnectionString;
            if (string.IsNullOrWhiteSpace(conexao))
                throw new InvalidOperationException("A conexão GuaraNfse não está configurada.");

            return new TransmissaoRepository(conexao).LerMovimento2203(movimento, filial);
        }

        public RetornoFiscal Transmitir(MovimentoFiscal fiscal, byte[] xmlPersistido)
        {
            if (!string.Equals(fiscal.Emissor, "IPM", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("O movimento não está vinculado ao emissor IPM.");

            return ClienteDaFilial(fiscal).Enviar(xmlPersistido, fiscal.IdentificadorFiscal);
        }

        public RetornoFiscal ConsultarTransmissao(MovimentoKey movimento, MovimentoFiscal fiscal)
        {
            if (!string.Equals(fiscal.Emissor, "IPM", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("O movimento não está vinculado ao emissor IPM.");

            var chave = ObterChaveConsulta(movimento, fiscal);
            if (!string.IsNullOrWhiteSpace(chave?.CodigoAutenticidade))
                return ClienteDaFilial(fiscal).ConsultarPorAutenticidade(chave.CodigoAutenticidade);
            if (!string.IsNullOrWhiteSpace(chave?.NumeroNfse) && !string.IsNullOrWhiteSpace(chave.SerieNfse) &&
                !string.IsNullOrWhiteSpace(chave.CadastroEconomico))
                return ClienteDaFilial(fiscal).ConsultarPorNumero(chave.NumeroNfse, chave.SerieNfse, chave.CadastroEconomico);

            // O identificador de envio isolado não é uma chave de consulta prevista no manual.
            return new RetornoFiscal { Tipo = TipoRetorno.Inconclusivo };
        }
    }
}
