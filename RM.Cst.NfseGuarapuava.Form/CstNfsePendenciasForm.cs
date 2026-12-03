using System;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.ServiceModel;
using System.Threading.Tasks;
using System.Windows.Forms;
using RM.Cst.NfseGuarapuava.Intf;
using RM.Lib;
using RM.Lib.Client;
using RM.Lib.WinForms;

namespace RM.Cst.NfseGuarapuava.Form
{
    public sealed class CstNfsePendenciasForm : RMSFormEdit
    {
        public CstNfsePendenciasForm()
        {
            ShowInTaskbar = false;
            Opacity = 0;
            ReadSuspended = true;
            Shown += AoAbrir;
        }

        private void AoAbrir(object sender, EventArgs e)
        {
            Shown -= AoAbrir;
            BeginInvoke(new System.Action(() =>
            {
                try { CstNfsePendenciasAction.AbrirPendencias(); }
                finally { Close(); }
            }));
        }
    }

    internal sealed class JanelaPendenciasNfse : global::System.Windows.Forms.Form
    {
        private static readonly Color Azul = Color.FromArgb(33, 87, 147);
        private static readonly Color Fundo = Color.FromArgb(246, 248, 251);
        private static readonly Color Texto = Color.FromArgb(26, 42, 61);
        private static readonly Color TextoSuave = Color.FromArgb(72, 91, 112);
        private static readonly Color Borda = Color.FromArgb(217, 226, 236);
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        private readonly TextBox busca = new TextBox { Dock = DockStyle.Fill, AccessibleName = "Buscar movimento ou tomador" };
        private readonly DateTimePicker de = CriarData("Data inicial");
        private readonly DateTimePicker ate = CriarData("Data final");
        private readonly Label contador = Rotulo(string.Empty, TextoSuave);
        private readonly Label status = Rotulo(string.Empty, TextoSuave);
        private readonly Label filial = Rotulo(string.Empty, Color.White);
        private readonly Label contextoModo = Rotulo(string.Empty, Color.White);
        private readonly Label selecao = Rotulo("Selecione um movimento na fila.", TextoSuave);
        private readonly Button atualizar = Botao("Atualizar (F5)");
        private readonly Button detalhes = Botao("Abrir movimento");
        private readonly Button verXml = Botao("Ver XML", destaque: true);
        private readonly Button gerarTeste = Botao("Gerar XML de teste");
        private readonly Button enviarTeste = Botao("Enviar teste à IPM", destaque: true);
        private readonly Button consultarRetorno = Botao("Consultar retorno");
        private readonly CheckBox modoOficial = new CheckBox
        {
            Text = "Emissão oficial", AutoSize = true, Anchor = AnchorStyles.Right,
            ForeColor = Color.White, BackColor = Azul, UseVisualStyleBackColor = false,
            Font = new Font("Segoe UI", 10, FontStyle.Bold), Margin = Padding.Empty
        };
        private readonly Button previa = Botao("Gerar prévia", destaque: true);
        private readonly Button copiar = Botao("Copiar XML");
        private readonly TabControl abas = new TabControl { Dock = DockStyle.Fill };
        private readonly DataGridView fila = CriarGrade();
        private readonly DataGridView movimento = CriarGrade();
        private readonly DataGridView itens = CriarGrade();
        private readonly DataGridView tributos = CriarGrade();
        private readonly DataGridView codigos = CriarGrade();
        private readonly TextBox xml = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false,
            ScrollBars = ScrollBars.Both, BackColor = Color.White,
            Font = new Font("Consolas", 10), AccessibleName = "Conteúdo do XML de envio"
        };
        private readonly Label mensagemXml = Rotulo("Selecione um movimento para consultar o XML.", TextoSuave);
        private DataTable pendencias;
        private CstNfseTransmitirParams xmlPreparado;
        private bool ocupado;
        private bool aplicandoFiltro;

        public JanelaPendenciasNfse()
        {
            Text = "NFS-e de Guarapuava | Pendências";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(930, 650);
            ClientSize = new Size(1160, 760);

            ConfigurarGrades();
            var raiz = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Fundo, RowCount = 5, ColumnCount = 1, Margin = Padding.Empty };
            raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            raiz.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            raiz.Controls.Add(CriarCabecalho(), 0, 0);
            raiz.Controls.Add(CriarFiltros(), 0, 1);
            status.Margin = new Padding(20, 0, 20, 0);
            raiz.Controls.Add(status, 0, 2);
            raiz.Controls.Add(CriarAreaConsulta(), 0, 3);
            raiz.Controls.Add(CriarRodape(), 0, 4);
            Controls.Add(raiz);
            raiz.BringToFront();

            busca.TextChanged += (_, __) => Filtrar();
            de.ValueChanged += (_, __) => Filtrar();
            ate.ValueChanged += (_, __) => Filtrar();
            atualizar.Click += async (_, __) => await Atualizar();
            detalhes.Click += async (_, __) => await AbrirSelecionado(0);
            verXml.Click += async (_, __) => await AbrirSelecionado(4);
            gerarTeste.Click += async (_, __) => await ExecutarTesteIpm(OperacaoTeste.Gerar);
            enviarTeste.Click += async (_, __) => await ExecutarTesteIpm(OperacaoTeste.Enviar);
            consultarRetorno.Click += async (_, __) => await ExecutarTesteIpm(OperacaoTeste.Consultar);
            modoOficial.CheckedChanged += (_, __) =>
            {
                LimparDetalhes();
                gerarTeste.Text = modoOficial.Checked ? "Gerar XML oficial" : "Gerar XML de teste";
                enviarTeste.Text = modoOficial.Checked ? "Emitir NFS-e oficial" : "Enviar teste à IPM";
                consultarRetorno.Text = modoOficial.Checked ? "Consultar retorno oficial" : "Consultar retorno";
                AtualizarContextoModo();
                AtualizarAcoes();
            };
            previa.Click += async (_, __) => await AbrirSelecionado(4, gerarPrevia: true);
            copiar.Click += (_, __) => CopiarXml();
            fila.SelectionChanged += (_, __) => { if (!aplicandoFiltro) LimparDetalhes(); AtualizarAcoes(); };
            fila.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await AbrirSelecionado(0); };
            fila.CellFormatting += FormatarSituacao;
            Shown += async (_, __) =>
            {
                DiagnosticoPendencias.Registrar("Janela: exibida.");
                await Atualizar();
            };
            AtualizarAcoes();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5)
            {
                atualizar.PerformClick();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private Control CriarCabecalho()
        {
            var cabecalho = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Azul, ColumnCount = 2, RowCount = 2,
                Padding = new Padding(20, 12, 20, 10), Margin = Padding.Empty
            };
            cabecalho.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            cabecalho.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 212));
            cabecalho.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            cabecalho.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            var titulo = Rotulo("NFS-e de Guarapuava", Color.White);
            titulo.Font = new Font("Segoe UI", 19, FontStyle.Regular);
            cabecalho.Controls.Add(titulo, 0, 0);
            AtualizarContextoModo();
            cabecalho.Controls.Add(contextoModo, 0, 1);
            filial.TextAlign = ContentAlignment.MiddleRight;
            cabecalho.Controls.Add(filial, 1, 0);
            cabecalho.Controls.Add(modoOficial, 1, 1);
            return cabecalho;
        }

        private void AtualizarContextoModo()
        {
            var modo = modoOficial.Checked ? "Emissão oficial" : "Modo teste";
            contextoModo.Text = $"{modo} · Movimentos {Movimento2203.CodigoTipo}";
        }

        private Control CriarFiltros()
        {
            var filtros = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 2, 16, 4), ColumnCount = 4 };
            filtros.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filtros.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            filtros.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            filtros.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
            filtros.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
            filtros.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            filtros.Controls.Add(Rotulo("Movimento, número ou tomador", TextoSuave), 0, 0);
            filtros.Controls.Add(Rotulo("Período de", TextoSuave), 1, 0);
            filtros.Controls.Add(Rotulo("Até", TextoSuave), 2, 0);
            filtros.Controls.Add(busca, 0, 1);
            filtros.Controls.Add(de, 1, 1);
            filtros.Controls.Add(ate, 2, 1);
            filtros.Controls.Add(atualizar, 3, 1);
            return filtros;
        }

        private Control CriarAreaConsulta()
        {
            var area = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(16, 0, 16, 0) };
            area.RowStyles.Add(new RowStyle(SizeType.Percent, 43));
            area.RowStyles.Add(new RowStyle(SizeType.Percent, 57));
            area.Controls.Add(fila, 0, 0);
            var detalhe = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0, 8, 0, 0) };
            detalhe.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            detalhe.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            detalhe.Controls.Add(selecao, 0, 0);
            detalhe.Controls.Add(abas, 0, 1);
            AdicionarAba("Movimento", movimento);
            AdicionarAba("Itens", itens);
            AdicionarAba("Tributos", tributos);
            AdicionarAba("Códigos de serviço", codigos);
            var areaXml = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(8) };
            areaXml.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            areaXml.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            areaXml.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            areaXml.Controls.Add(mensagemXml, 0, 0);
            areaXml.Controls.Add(xml, 0, 1);
            var acoes = LinhaBotoes();
            acoes.Controls.Add(copiar);
            acoes.Controls.Add(previa);
            acoes.Controls.Add(verXml);
            areaXml.Controls.Add(acoes, 0, 2);
            AdicionarAba("XML de envio", areaXml);
            area.Controls.Add(detalhe, 0, 1);
            return area;
        }

        private Control CriarRodape()
        {
            var rodape = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(16, 5, 16, 6) };
            rodape.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            rodape.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rodape.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
            rodape.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 595));
            var fechar = Botao("Fechar");
            fechar.Click += (_, __) => Close();
            rodape.Controls.Add(fechar, 0, 0);
            rodape.Controls.Add(contador, 2, 0);
            var acoes = LinhaBotoes();
            acoes.Controls.Add(enviarTeste);
            acoes.Controls.Add(consultarRetorno);
            acoes.Controls.Add(gerarTeste);
            acoes.Controls.Add(detalhes);
            rodape.Controls.Add(acoes, 3, 0);
            return rodape;
        }

        private async Task Atualizar()
        {
            if (ocupado)
                return;
            try
            {
                DiagnosticoPendencias.Registrar("Fila: obtendo sessão do RM.");
                var contexto = RMSSession.Context;
                if (contexto == null)
                {
                    DiagnosticoPendencias.Registrar("Fila: sessão indisponível.");
                    status.Text = "Sessão do TOTVS RM indisponível.";
                    return;
                }
                filial.Text = $"Coligada {contexto.CodColigada}  ·  Filial {contexto.CodFilial}";
                AlterarOcupado(true, "Consultando pendências no RM Host…");
                DiagnosticoPendencias.Registrar("Fila: iniciando consulta ao RM Host.");
                var dados = await Task.Run(() => RMSBroker.ExecuteOnServer<IRMSDataServer, DataSet>(
                    PendenciasNfse.DataServer, servidor => servidor.ReadView(contexto, Array.Empty<object>(), null)));
                if (IsDisposed || Disposing)
                    return;
                pendencias = dados?.Tables[PendenciasNfse.Tabela] ??
                    throw new InvalidOperationException("O DataServer não retornou a tabela de pendências.");
                DiagnosticoPendencias.Registrar($"Fila: consulta concluída com {pendencias.Rows.Count} linhas.");
                AlterarOcupado(false, string.Empty);
                Filtrar();
            }
            catch (Exception ex)
            {
                DiagnosticoPendencias.Registrar("Fila: falha de sessão ou consulta.", ex);
                if (IsDisposed || Disposing)
                    return;
                pendencias = null;
                fila.DataSource = null;
                contador.Text = string.Empty;
                LimparDetalhes();
                AlterarOcupado(false, "Consulta indisponível. Consulte o log Pendencias.txt.");
            }
        }

        private void Filtrar()
        {
            if (ocupado || pendencias == null)
                return;
            var termo = busca.Text.Trim();
            var filtrado = pendencias.Clone();
            var periodoInvalido = de.Checked && ate.Checked && de.Value.Date > ate.Value.Date;
            if (!periodoInvalido)
            {
                foreach (DataRow linha in pendencias.Rows)
                {
                    var data = Convert.ToDateTime(linha["DataMovimento"]).Date;
                    if (de.Checked && data < de.Value.Date || ate.Checked && data > ate.Value.Date)
                        continue;
                    if (termo.Length == 0 || Contem(linha["IdMov"], termo) || Contem(linha["NumeroMovimento"], termo) || Contem(linha["Tomador"], termo))
                        filtrado.ImportRow(linha);
                }
            }
            aplicandoFiltro = true;
            try { fila.DataSource = filtrado; }
            finally { aplicandoFiltro = false; }
            contador.Text = $"{filtrado.Rows.Count} de {pendencias.Rows.Count} movimentos";
            status.Text = periodoInvalido ? "A data inicial é posterior à data final." :
                filtrado.Rows.Count == 0 ? "Nenhum movimento para os filtros atuais." : string.Empty;
            LimparDetalhes();
            AtualizarAcoes();
        }

        private async Task AbrirSelecionado(int aba, bool gerarPrevia = false)
        {
            var linha = fila.CurrentRow?.DataBoundItem as DataRowView;
            if (ocupado || linha == null)
                return;
            var chave = new object[] { linha["CodColigada"], linha["IdMov"] };
            abas.SelectedIndex = aba;
            AlterarOcupado(true, gerarPrevia ? "Validando a prévia do XML no RM Host…" : "Carregando o movimento…");
            try
            {
                var contexto = RMSSession.Context ?? throw new InvalidOperationException("Sessão indisponível.");
                DiagnosticoPendencias.Registrar(gerarPrevia ? "XML: solicitando prévia." : "Movimento: iniciando consulta.");
                var dados = await Task.Run(() => RMSBroker.ExecuteOnServer<IRMSDataServer, DataSet>(
                    PendenciasNfse.DataServer, servidor => servidor.ReadRecord(contexto, chave, null)));
                if (IsDisposed || Disposing)
                    return;
                movimento.DataSource = dados.Tables[PendenciasNfse.Movimento];
                itens.DataSource = dados.Tables[PendenciasNfse.Itens];
                tributos.DataSource = dados.Tables[PendenciasNfse.Tributos];
                codigos.DataSource = dados.Tables[PendenciasNfse.CodigosServico];
                abas.TabPages[1].Text = $"Itens ({dados.Tables[PendenciasNfse.Itens].Rows.Count})";
                abas.TabPages[2].Text = $"Tributos ({dados.Tables[PendenciasNfse.Tributos].Rows.Count})";
                abas.TabPages[3].Text = $"Códigos de serviço ({dados.Tables[PendenciasNfse.CodigosServico].Rows.Count})";
                var detalhesXml = dados.Tables[gerarPrevia ? PendenciasNfse.XmlPrevia : PendenciasNfse.Xml];
                var registro = detalhesXml != null && detalhesXml.Rows.Count > 0 ? detalhesXml.Rows[0] : null;
                mensagemXml.Text = registro == null
                    ? "XML indisponível. Confira se o cliente e o RM Host usam a mesma versão."
                    : Convert.ToString(registro["Mensagem"]);
                xml.Text = registro == null ? string.Empty : Convert.ToString(registro["Conteudo"]);
                xml.SelectionStart = 0;
                xml.ScrollToCaret();
                if (gerarPrevia)
                    DiagnosticoPendencias.Registrar(xml.TextLength > 0 ? "XML: prévia exibida." : "XML: prévia ausente no retorno do RM Host.");
                selecao.Text = $"Movimento {chave[1]}  ·  {linha["Tomador"]}";
                AlterarOcupado(false, string.Empty);
            }
            catch (Exception ex)
            {
                DiagnosticoPendencias.Registrar("Movimento: falha na consulta.", ex);
                if (IsDisposed || Disposing)
                    return;
                LimparDetalhes();
                AlterarOcupado(false, "Não foi possível consultar o movimento no RM Host.");
            }
        }

        private enum OperacaoTeste { Gerar, Enviar, Consultar }

        private async Task ExecutarTesteIpm(OperacaoTeste operacao)
        {
            var linha = fila.CurrentRow?.DataBoundItem as DataRowView;
            if (ocupado || linha == null)
                return;

            var idMov = (int)linha["IdMov"];
            var codColigada = (int)linha["CodColigada"];
            var codFilial = (int)linha["CodFilial"];
            var enviar = operacao == OperacaoTeste.Enviar;
            var consultar = operacao == OperacaoTeste.Consultar;
            var preparar = operacao == OperacaoTeste.Gerar;
            var oficial = modoOficial.Checked;
            var aprovado = xmlPreparado;
            if (enviar && (aprovado == null || aprovado.IdMov != idMov ||
                aprovado.CodColigadaMovimento != codColigada || aprovado.ModoOficial != oficial))
                return;
            var confirmacao = oficial
                ? $"Emitir oficialmente a NFS-e do movimento {idMov}, coligada {codColigada}, filial {codFilial}?{Environment.NewLine}{aprovado?.ResumoFiscalOficial}{Environment.NewLine}Confirme que a nota ainda não existe no portal."
                : $"Enviar o movimento {idMov}, coligada {codColigada}, filial {codFilial}, para teste na IPM? O teste não emite NFS-e.";
            if (enviar && MessageBox.Show(this,
                confirmacao, oficial ? "Emitir NFS-e oficial" : "Enviar teste à IPM",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            if (enviar || preparar)
                xmlPreparado = null;
            AlterarOcupado(true, consultar ? "Consultando o retorno no RM Host…" :
                preparar ? "Gerando o XML no RM Host…" : "Enviando XML à IPM…");
            try
            {
                var contexto = RMSSession.Context ?? throw new InvalidOperationException("Sessão do TOTVS RM indisponível.");
                RMSParamsProc parametros = new CstNfseTransmitirParams
                {
                    CodColigadaMovimento = codColigada, IdMov = idMov,
                    SomenteTeste = !oficial, ModoOficial = oficial,
                    ConsultarRetornoTeste = consultar, GerarXmlTeste = preparar,
                    IdentificadorTeste = enviar ? aprovado.IdentificadorTeste : null,
                    HashXmlTeste = enviar ? aprovado.HashXmlTeste : null,
                    ServerName = CstNfseTransmitirParams.NomeProcesso,
                    ServiceInterface = typeof(IRMSProcess),
                    ProcessName = "Teste IPM de Guarapuava",
                    ActionName = nameof(CstNfseTransmitirAction),
                    CodUsuario = contexto.CodUsuario,
                    SaveLogInDatabase = false, SaveParamsExecution = false, ShowReExecuteButton = false
                };
                // O RM preenche identidade e conexão a partir da sessão autenticada do cliente.
                parametros.Initialize(contexto);
                var resultado = await Task.Run(() => ExecutarProcessoNoHost(parametros));
                if (IsDisposed || Disposing)
                    return;
                if (preparar && !string.IsNullOrWhiteSpace(resultado?.HashXmlTeste))
                {
                    xmlPreparado = resultado;
                    abas.SelectedIndex = 4;
                    mensagemXml.Text = resultado.FriendlyLogs;
                    xml.Text = resultado.XmlEnvioTeste;
                    xml.SelectionStart = 0;
                    xml.ScrollToCaret();
                    AlterarOcupado(false, string.Empty);
                    return;
                }
                AlterarOcupado(false, string.Empty);
                if (consultar && resultado?.XmlEnvioTeste != null)
                    ExibirRetornoTeste(resultado);
                else
                    MessageBox.Show(this, resultado?.FriendlyLogs ?? "O RM Host não retornou o resultado do teste.",
                        oficial ? "Emissão oficial IPM" : "Teste IPM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                DiagnosticoPendencias.Registrar("IPM: falha no teste ou na consulta.", ex);
                if (IsDisposed || Disposing)
                    return;
                AlterarOcupado(false, "Não foi possível concluir a operação.");
                MessageBox.Show(this, ex.Message, oficial ? "Emissão oficial IPM" : "Teste IPM",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static CstNfseTransmitirParams ExecutarProcessoNoHost(RMSParamsProc parametros)
        {
            // A ação de processo do RM usa o Broker remoto mesmo quando há serviços locais disponíveis.
            var servidor = RMSBroker.CreateRemoteObject<IRMSProcess>(CstNfseTransmitirParams.NomeProcesso);
            var canal = servidor as ICommunicationObject;
            try
            {
                servidor.Execute(ref parametros);
                canal?.Close();
                return (CstNfseTransmitirParams)parametros;
            }
            catch
            {
                canal?.Abort();
                throw;
            }
            finally
            {
                if (canal == null)
                    (servidor as IDisposable)?.Dispose();
            }
        }

        private void ExibirRetornoTeste(CstNfseTransmitirParams resultado)
        {
            using (var janela = new global::System.Windows.Forms.Form
            {
                Text = resultado.ModoOficial ? "Retorno oficial da IPM" : "Retorno de teste da IPM",
                ClientSize = new Size(820, 500),
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, ShowInTaskbar = false
            })
            {
                var temLink = !string.IsNullOrWhiteSpace(resultado.LinkOficial);
                var conteudo = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = temLink ? 3 : 2, ColumnCount = 1 };
                conteudo.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
                if (temLink)
                    conteudo.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
                conteudo.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                var resumo = Rotulo(resultado.FriendlyLogs, Texto);
                resumo.Padding = new Padding(10, 0, 10, 0);
                conteudo.Controls.Add(resumo, 0, 0);
                if (temLink)
                {
                    var link = Botao("Copiar link da prefeitura");
                    link.Click += (_, __) => Clipboard.SetText(resultado.LinkOficial);
                    conteudo.Controls.Add(link, 0, 1);
                }
                var documentos = new TabControl { Dock = DockStyle.Fill };
                documentos.TabPages.Add(PaginaXmlTeste("XML enviado", resultado.XmlEnvioTeste));
                documentos.TabPages.Add(PaginaXmlTeste("Retorno da IPM", resultado.XmlRetornoTeste));
                documentos.SelectedIndex = 1;
                conteudo.Controls.Add(documentos, 0, temLink ? 2 : 1);
                janela.Controls.Add(conteudo);
                janela.ShowDialog(this);
            }
        }

        private static TabPage PaginaXmlTeste(string titulo, string conteudo)
        {
            var pagina = new TabPage(titulo);
            pagina.Controls.Add(new TextBox
            {
                Text = conteudo, Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                WordWrap = false, ScrollBars = ScrollBars.Both, AccessibleName = titulo
            });
            return pagina;
        }

        private void LimparDetalhes()
        {
            xmlPreparado = null;
            movimento.DataSource = itens.DataSource = tributos.DataSource = codigos.DataSource = null;
            abas.TabPages[1].Text = "Itens";
            abas.TabPages[2].Text = "Tributos";
            abas.TabPages[3].Text = "Códigos de serviço";
            xml.Clear();
            selecao.Text = "Abra um movimento para consultar os detalhes.";
            mensagemXml.Text = "Selecione um movimento para consultar o XML.";
        }

        private void AlterarOcupado(bool valor, string mensagem)
        {
            ocupado = valor;
            status.Text = mensagem;
            AtualizarAcoes();
        }

        private void AtualizarAcoes()
        {
            var selecionado = fila.CurrentRow?.DataBoundItem is DataRowView;
            atualizar.Enabled = fila.Enabled = busca.Enabled = de.Enabled = ate.Enabled = modoOficial.Enabled = !ocupado;
            detalhes.Enabled = verXml.Enabled = previa.Enabled = gerarTeste.Enabled = consultarRetorno.Enabled =
                selecionado && !ocupado;
            enviarTeste.Enabled = selecionado && !ocupado && xmlPreparado != null;
            copiar.Enabled = xml.TextLength > 0 && !ocupado;
        }

        private void CopiarXml()
        {
            if (xml.TextLength == 0)
                return;
            try
            {
                Clipboard.SetText(xml.Text);
                status.Text = "XML copiado.";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                status.Text = "Área de transferência ocupada. Tente novamente.";
            }
        }

        private void AdicionarAba(string titulo, Control controle)
        {
            var pagina = new TabPage(titulo) { BackColor = Fundo, Padding = new Padding(5) };
            pagina.Controls.Add(controle);
            abas.TabPages.Add(pagina);
        }

        private void ConfigurarGrades()
        {
            Coluna(fila, "IdMov", "ID", 10);
            Coluna(fila, "NumeroMovimento", "Movimento", 15);
            Coluna(fila, "DataMovimento", "Data", 13, "dd/MM/yyyy");
            Coluna(fila, "Tomador", "Tomador", 36);
            Coluna(fila, "ValorLiquido", "Líquido no RM", 15, "N2");
            Coluna(fila, "Situacao", "Situação", 27);
            Coluna(movimento, "Campo", "Campo", 30);
            Coluna(movimento, "Valor", "Valor", 70);
            Coluna(itens, "Item", "Item", 8);
            Coluna(itens, "Produto", "Produto", 11);
            Coluna(itens, "Servico", "Descrição do serviço", 38);
            Coluna(itens, "Quantidade", "Quantidade", 14);
            Coluna(itens, "Unitario", "Unitário", 14);
            Coluna(itens, "Total", "Total no RM", 15);
            Coluna(tributos, "Item", "Item", 10);
            Coluna(tributos, "Codigo", "Tributo", 15);
            Coluna(tributos, "Recolhimento", "Recolhimento", 20);
            Coluna(tributos, "Base", "Base de cálculo", 20);
            Coluna(tributos, "Aliquota", "Alíquota", 15);
            Coluna(tributos, "Valor", "Valor", 20);
            Coluna(codigos, "Item", "Item", 10);
            Coluna(codigos, "Tributo", "Tributo", 12);
            Coluna(codigos, "Origem", "Origem", 20);
            Coluna(codigos, "Municipio", "Município RM", 18);
            Coluna(codigos, "Municipal", "Código municipal", 20);
            Coluna(codigos, "Federal", "Código federal", 20);
        }

        private void FormatarSituacao(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.ColumnIndex < 0 || fila.Columns[e.ColumnIndex].DataPropertyName != "Situacao" ||
                string.IsNullOrEmpty(Convert.ToString(e.Value)))
                return;

            e.CellStyle.BackColor = Color.FromArgb(255, 246, 223);
            e.CellStyle.ForeColor = Color.FromArgb(106, 63, 0);
        }

        private static DataGridView CriarGrade() => new DataGridView
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, ReadOnly = true, MultiSelect = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            AutoGenerateColumns = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            BackgroundColor = Color.White, BorderStyle = BorderStyle.None, GridColor = Borda, RowTemplate = { Height = 32 },
            EnableHeadersVisualStyles = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeight = 34, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Fundo, ForeColor = TextoSuave },
            AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Fundo },
            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.White, ForeColor = Texto, SelectionBackColor = Azul, SelectionForeColor = Color.White,
                FormatProvider = PtBr, Padding = new Padding(7, 0, 7, 0)
            }
        };

        private static void Coluna(DataGridView grade, string campo, string titulo, float peso, string formato = null)
        {
            var coluna = new DataGridViewTextBoxColumn { DataPropertyName = campo, HeaderText = titulo, FillWeight = peso };
            coluna.DefaultCellStyle.Format = formato ?? string.Empty;
            grade.Columns.Add(coluna);
        }

        private static bool Contem(object valor, string termo) =>
            PtBr.CompareInfo.IndexOf(Convert.ToString(valor), termo, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

        private static DateTimePicker CriarData(string nome) => new DateTimePicker
        {
            Dock = DockStyle.Fill, Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false, AccessibleName = nome
        };

        private static FlowLayoutPanel LinhaBotoes() => new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty
        };

        private static Label Rotulo(string texto, Color cor) => new Label
        {
            Dock = DockStyle.Fill, Text = texto, TextAlign = ContentAlignment.MiddleLeft, ForeColor = cor, AutoEllipsis = true
        };

        private static Button Botao(string texto, bool destaque = false)
        {
            var botao = new Button
            {
                Text = texto, AutoSize = true, Height = 30, FlatStyle = FlatStyle.Flat,
                BackColor = destaque ? Azul : Color.White, ForeColor = destaque ? Color.White : Texto,
                Padding = new Padding(8, 0, 8, 0), UseVisualStyleBackColor = false
            };
            botao.FlatAppearance.BorderColor = destaque ? Azul : Borda;
            return botao;
        }
    }
}
