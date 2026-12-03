using RM.Lib;
using RM.Lib.WinForms;

namespace RM.Cst.NfseGuarapuava.Form
{
    [ActionInfo("Transmitir NFS-e", "F", 0, CanExecute = true)]
    [HostClientEnabled(true)]
    public sealed class CstNfseTransmitirAction : RMSActionProc
    {
        public CstNfseTransmitirAction()
        {
            ServerName = "CstNfseTransmitirProcData";
            FormName = "CstNfseTransmitirForm";
            ShowParamsForm = true;
            NeedPrimaryKey = false;
        }
    }
}
