using System;
using System.Diagnostics;
using System.IO;
using System.Xml;
using RM.Cst.NfseGuarapuava.Intf;

namespace RM.Cst.NfseGuarapuava.Data
{
    internal sealed class TransmissaoNfse
    {
        private readonly ITransmissaoRepository repository;
        private readonly IIntegracaoFiscalRm integracao;

        public TransmissaoNfse(ITransmissaoRepository repository, IIntegracaoFiscalRm integracao)
        {
            this.repository = repository;
            this.integracao = integracao;
        }

        public string Executar(string usuario, MovimentoKey chave)
        {
            if (string.IsNullOrWhiteSpace(usuario) || usuario.Length > 128)
                throw new InvalidOperationException("Usuário do RM Host não identificado.");
            integracao.ValidarAcesso(usuario, chave);
            var anterior = repository.Ler(chave);
            if (anterior != null)
            {
                switch (anterior.Estado)
                {
                    case SituacaoFiscal.Autorizada:
                        return AplicarAutorizacao(chave, anterior);
                    case SituacaoFiscal.Rejeitada:
                        return MensagemRejeicao(anterior.Retorno);
                    case SituacaoFiscal.EnvioIniciado:
                        return anterior.ReservaVencida ? Reconciliar(chave, anterior) : "Transmissão em andamento.";
                    case SituacaoFiscal.Indeterminada:
                        return Reconciliar(chave, anterior);
                }
                if (!anterior.ReservaVencida)
                    return "Movimento reservado por outra execução.";
            }

            var fiscal = integracao.PrepararMovimento(chave);
            ValidarIdentidade(fiscal);
            var reserva = Guid.NewGuid();
            if (!repository.Reservar(chave, fiscal, usuario, reserva))
                return "Reserva não obtida. Consulte o status ou confira os dados fiscais do movimento.";
            Trace.TraceInformation("GuaraNfse reserva coligada={0} movimento={1} tentativa={2}",
                chave.CodColigada, chave.IdMov, reserva);

            var verificacao = ObterRetorno(chave, "verificacao", () => integracao.VerificarEmissaoAnterior(chave, fiscal));
            if (verificacao.Tipo != TipoRetorno.AusenciaConfirmada)
                return Registrar(chave, reserva, verificacao, "verificacao", SituacaoFiscal.VerificacaoPendente);

            var xmlEnvio = fiscal.XmlEnvio;
            if (!XmlValido(xmlEnvio))
                return "O XML de envio é inválido. Verifique os dados fiscais antes de tentar novamente.";
            if (!repository.Iniciar(chave, reserva, xmlEnvio))
                return "A reserva venceu. Consulte a situação antes de tentar novamente.";

            Trace.TraceInformation("GuaraNfse envio_iniciado coligada={0} movimento={1} tentativa={2}",
                chave.CodColigada, chave.IdMov, reserva);
            var retorno = ObterRetorno(chave, "envio", () => integracao.Transmitir(fiscal, xmlEnvio));
            return Registrar(chave, reserva, retorno, "envio", SituacaoFiscal.Indeterminada);
        }

        private string Reconciliar(MovimentoKey chave, Transmissao anterior)
        {
            var retorno = ObterRetorno(chave, "consulta", () => integracao.ConsultarTransmissao(chave, anterior.Fiscal));
            return Registrar(chave, anterior.Reserva, retorno, "consulta", SituacaoFiscal.Indeterminada);
        }

        private string Registrar(MovimentoKey chave, Guid reserva, RetornoFiscal retorno, string origem,
            SituacaoFiscal inconclusiva)
        {
            var estado = inconclusiva;
            if (retorno.Tipo == TipoRetorno.Autorizada)
                estado = SituacaoFiscal.Autorizada;
            if (retorno.Tipo == TipoRetorno.Rejeitada && inconclusiva == SituacaoFiscal.Indeterminada)
                estado = SituacaoFiscal.Rejeitada;

            if (!repository.GravarRetorno(chave, reserva, retorno, origem, estado))
            {
                var atual = repository.Ler(chave);
                return atual?.Estado == SituacaoFiscal.Autorizada
                    ? AplicarAutorizacao(chave, atual)
                    : "A situação mudou durante o processamento. Consulte o estado registrado.";
            }
            Trace.TraceInformation("GuaraNfse retorno_gravado coligada={0} movimento={1} tentativa={2} origem={3} estado={4} http={5} codigo={6}",
                chave.CodColigada, chave.IdMov, reserva, origem, estado, retorno.StatusHttp, retorno.CodigoEmissor);

            switch (estado)
            {
                case SituacaoFiscal.Autorizada:
                    return AplicarAutorizacao(chave, repository.Ler(chave));
                case SituacaoFiscal.Rejeitada:
                    return MensagemRejeicao(retorno);
                case SituacaoFiscal.VerificacaoPendente:
                    return "Envio bloqueado. Não foi possível concluir a verificação de emissão anterior.";
                default:
                    return "Resultado fiscal indeterminado. A transmissão está bloqueada para reconciliação.";
            }
        }

        private string AplicarAutorizacao(MovimentoKey chave, Transmissao atual)
        {
            var atualizada = atual.EstadoRm == SituacaoRm.Atualizada ||
                repository.AtualizarRm(chave, retorno => integracao.AplicarRetornoNoRm(chave, retorno));
            Trace.TraceInformation("GuaraNfse atualizacao_rm coligada={0} movimento={1} tentativa={2} confirmada={3}",
                chave.CodColigada, chave.IdMov, atual.Reserva, atualizada);
            return atualizada
                ? $"NFS-e {atual.Retorno.Numero} autorizada. Movimento atualizado no RM."
                : $"NFS-e {atual.Retorno.Numero} autorizada. Atualização do movimento no RM pendente.";
        }

        private static RetornoFiscal ObterRetorno(MovimentoKey chave, string origem, Func<RetornoFiscal> executar)
        {
            RetornoFiscal retorno;
            try
            {
                retorno = executar() ?? new RetornoFiscal();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("GuaraNfse falha_fiscal coligada={0} movimento={1} origem={2} erro={3}",
                    chave.CodColigada, chave.IdMov, origem, ex.GetType().Name);
                return new RetornoFiscal();
            }

            if ((retorno.Tipo == TipoRetorno.Autorizada || retorno.Tipo == TipoRetorno.Rejeitada)
                && !XmlValido(retorno.Xml))
                retorno.Tipo = TipoRetorno.Inconclusivo;
            if (retorno.Tipo == TipoRetorno.Autorizada && !TextoValido(retorno.Numero, 60))
                retorno.Tipo = TipoRetorno.Inconclusivo;
            if (retorno.Numero?.Length > 60)
                retorno.Numero = null;
            if (retorno.CodigoVerificacao?.Length > 100)
                retorno.CodigoVerificacao = null;
            if (retorno.Protocolo?.Length > 100)
                retorno.Protocolo = null;

            return retorno;
        }

        private static string MensagemRejeicao(RetornoFiscal retorno) => retorno?.CodigoEmissor != null
            ? $"NFS-e rejeitada pelo emissor. Código {retorno.CodigoEmissor:D5}."
            : "NFS-e rejeitada. Consulte o retorno fiscal registrado.";

        private static void ValidarIdentidade(MovimentoFiscal fiscal)
        {
            if (fiscal == null || fiscal.CodFilial <= 0 || !TextoValido(fiscal.Emissor, 40)
                || !TextoValido(fiscal.EscopoFiscal, 80) || !TextoValido(fiscal.IdentificadorFiscal, 128))
                throw new InvalidOperationException("Movimento ou identificação fiscal inválida.");
        }

        private static bool TextoValido(string valor, int tamanho) =>
            !string.IsNullOrWhiteSpace(valor) && valor.Length <= tamanho;

        private static bool XmlValido(byte[] xml)
        {
            if (xml == null || xml.Length == 0)
                return false;
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 8 * 1024 * 1024
            };
            try
            {
                using (var stream = new MemoryStream(xml, writable: false))
                using (var reader = XmlReader.Create(stream, settings))
                {
                    reader.MoveToContent();
                    if (reader.NodeType != XmlNodeType.Element)
                        return false;
                    while (reader.Read()) { }
                    return true;
                }
            }
            catch (XmlException)
            {
                return false;
            }
        }
    }
}
