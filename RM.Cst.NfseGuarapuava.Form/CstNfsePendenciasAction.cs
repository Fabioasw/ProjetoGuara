using System;
using System.ComponentModel;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib;
using RM.Lib.Client.Custom;
using RM.Lib.WinForms;

namespace RM.Cst.NfseGuarapuava.Form
{
    [CustomPage("NFS-e de Guarapuava", 0)]
    [CustomGroup("Transmissão fiscal", 0)]
    [ActionInfo("Pendências de NFS-e", "T", 0, CanExecute = true)]
    [CustomMenu(0)]
    [HostClientEnabled(false)]
    public sealed class CstNfsePendenciasAction : RMSActionMasterView
    {
        public CstNfsePendenciasAction()
        {
            DataServerName = PendenciasNfse.DataServer;
            FormName = nameof(CstNfsePendenciasForm);
            UseFilter = false;
            UseFilterAsDetailAction = false;
        }

        public CstNfsePendenciasAction(IContainer container) : this()
        {
            container?.Add(this);
        }

        protected override void DoExecute() => AbrirPendencias();

        protected override void DoExecute(object[] primaryKey) => AbrirPendencias();

        internal static void AbrirPendencias()
        {
            DiagnosticoPendencias.Registrar("Action: abertura solicitada.");
            try
            {
                using (var tela = new JanelaPendenciasNfse())
                {
                    DiagnosticoPendencias.Registrar("Janela: criada.");
                    var proprietario = global::System.Windows.Forms.Form.ActiveForm;
                    if (proprietario == null)
                        tela.ShowDialog();
                    else
                        tela.ShowDialog(proprietario);
                }
            }
            catch (Exception ex)
            {
                DiagnosticoPendencias.Registrar("Action: falha ao abrir a janela.", ex);
                throw;
            }
        }
    }
}
