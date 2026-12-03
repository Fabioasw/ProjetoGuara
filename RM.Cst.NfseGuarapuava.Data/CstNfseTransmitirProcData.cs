using System;
using System.Configuration;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib;
using RM.Lib.Server;

namespace RM.Cst.NfseGuarapuava.Data
{
    public sealed class CstNfseTransmitirProcData : RMSProcess
    {
        protected override void DoReadParams(out RMSParamsProc paramsProc, object ownerData)
        {
            paramsProc = new CstNfseTransmitirParams
            {
                SaveLogInDatabase = false,
                SaveParamsExecution = false,
                ShowReExecuteButton = false
            };
        }

        protected override void DoExecute(RMSParamsProc parameters)
        {
            var parametros = (CstNfseTransmitirParams)parameters;
            var chave = new MovimentoKey(parametros.CodColigadaMovimento, parametros.IdMov);
            if (!string.Equals(ConfigurationManager.AppSettings["GuaraNfse.Habilitada"], "true",
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A transmissão de NFS-e está desabilitada neste RM Host.");

            var nomeIntegracao = ConfigurationManager.AppSettings["GuaraNfse.Integracao"];
            var tipo = string.IsNullOrWhiteSpace(nomeIntegracao)
                ? null
                : typeof(CstNfseTransmitirProcData).Assembly.GetType(nomeIntegracao, throwOnError: false);
            var conexao = ConfigurationManager.ConnectionStrings["GuaraNfse"]?.ConnectionString;
            if (tipo == null || tipo.IsAbstract || !typeof(IIntegracaoFiscalRm).IsAssignableFrom(tipo)
                || string.IsNullOrWhiteSpace(conexao))
                throw new InvalidOperationException("A integração fiscal e a conexão de transmissão não estão configuradas.");

            var integracao = (IIntegracaoFiscalRm)Activator.CreateInstance(tipo);
            var identidade = RMSContextManager.Principal?.Identity;
            var usuario = identidade?.IsAuthenticated == true ? identidade.Name : null;
            var servico = new TransmissaoNfse(new TransmissaoRepository(conexao), integracao);
            parametros.FriendlyLogs = servico.Executar(usuario, chave);
            parametros.SuccessMessage = parametros.FriendlyLogs;
        }
    }
}
