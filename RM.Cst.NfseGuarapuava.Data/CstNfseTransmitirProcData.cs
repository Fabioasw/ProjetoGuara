using System;
using System.Configuration;
using System.IO;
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
            if (parametros.ConsultarRetornoTeste)
            {
                TesteEmissaoIpm.Consultar(DBS, chave, parametros);
                return;
            }
            if (parametros.SomenteTeste || parametros.GerarXmlTeste || parametros.ModoOficial)
            {
                if (parametros.GerarXmlTeste)
                    TesteEmissaoIpm.Gerar(DBS, chave, parametros);
                else
                    parametros.FriendlyLogs = TesteEmissaoIpm.Enviar(DBS, chave, parametros);
                parametros.SuccessMessage = parametros.FriendlyLogs;
                return;
            }

            var habilitada = ConfigurationManager.AppSettings["GuaraNfse.Habilitada"];
            var modo = ConfigurationManager.AppSettings["GuaraNfse.Modo"];
            if (!string.Equals(habilitada, "true", StringComparison.OrdinalIgnoreCase))
            {
                var configuracao = Path.GetFileName(AppDomain.CurrentDomain.SetupInformation.ConfigurationFile);
                throw new InvalidOperationException($"A transmissão de NFS-e está desabilitada na configuração {configuracao}.");
            }

            if (!string.Equals(modo, "Emissao", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Configure explicitamente GuaraNfse.Modo como Teste ou Emissao.");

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
