using System;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RM.Cst.NfseGuarapuava.Form
{
    internal static class DiagnosticoPendencias
    {
        private static readonly object Sincronizacao = new object();
        internal static string Caminho =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RM.Cst.NfseGuarapuava", "Pendencias.txt");

        internal static void Registrar(string etapa, Exception falha = null)
        {
            try
            {
                var texto = new StringBuilder().Append(DateTimeOffset.Now.ToString("o")).Append(" | ").Append(etapa);
                for (var causa = falha; causa != null; causa = causa.InnerException)
                {
                    texto.AppendLine().Append(causa.GetType().FullName).Append(" | HResult ").Append(causa.HResult);
                    if (causa is SqlException sql)
                        texto.Append(" | SQL ").Append(sql.Number);
                    if (!string.IsNullOrWhiteSpace(causa.StackTrace))
                        texto.AppendLine().Append(causa.StackTrace);
                }

                lock (Sincronizacao)
                {
                    var caminho = Caminho;
                    Directory.CreateDirectory(Path.GetDirectoryName(caminho));
                    if (File.Exists(caminho) && new FileInfo(caminho).Length >= 1024 * 1024)
                        File.WriteAllText(caminho, string.Empty, Encoding.UTF8);
                    File.AppendAllText(caminho, texto.AppendLine().ToString(), Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("GuaraNfse: log de pendências indisponível ({0}).", ex.GetType().Name);
            }
        }
    }
}
