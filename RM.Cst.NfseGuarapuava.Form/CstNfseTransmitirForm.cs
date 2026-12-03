using System;
using System.Drawing;
using System.Windows.Forms;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib.Client;
using RM.Lib.WinForms;

namespace RM.Cst.NfseGuarapuava.Form
{
    public sealed class CstNfseTransmitirForm : RMSFormParamsProc
    {
        private readonly TextBox coligada = new TextBox { MaxLength = 10 };
        private readonly TextBox movimento = new TextBox { MaxLength = 10 };

        public CstNfseTransmitirForm()
        {
            Text = "Transmitir NFS-e de Guarapuava";
            ShowReExecuteButton = false;
            pnlTop1.StepMsg1 = "Movimento de faturamento";
            pnlTop1.StepMsg2 = "Informe as chaves do movimento existente.";
            coligada.Text = RMSSession.Context?.CodColigada.ToString();

            var campos = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 2,
                Location = new Point(20, 95)
            };
            campos.Controls.Add(new Label { Text = "Coligada", AutoSize = true }, 0, 0);
            campos.Controls.Add(coligada, 1, 0);
            campos.Controls.Add(new Label { Text = "ID do movimento", AutoSize = true }, 0, 1);
            campos.Controls.Add(movimento, 1, 1);
            tabStep1.Controls.Add(campos);
            campos.BringToFront();
            BeforeExecute += PreencherParametros;
        }

        private void PreencherParametros(object sender, EventArgs e)
        {
            var parametros = (CstNfseTransmitirParams)Parameters;
            int.TryParse(coligada.Text.Trim(), out var codigo);
            int.TryParse(movimento.Text.Trim(), out var id);
            parametros.CodColigadaMovimento = codigo;
            parametros.IdMov = id;
        }
    }
}
