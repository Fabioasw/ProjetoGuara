using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using RM.Cst.NfseGuarapuava.Intf;

namespace RM.Cst.NfseGuarapuava.Data
{
    // Uma instância por contribuinte e endpoint mantém a sessão isolada.
    public sealed class ClienteNfseIpm : IDisposable
    {
        private const int LimiteResposta = 8 * 1024 * 1024;
        private readonly Uri endpoint;
        private readonly AuthenticationHeaderValue autenticacao;
        private readonly HttpClient http;
        private readonly TimeSpan timeout;
        private readonly SemaphoreSlim requisicao = new SemaphoreSlim(1);

        public ClienteNfseIpm(Uri endpoint, NetworkCredential credencial, TimeSpan timeout)
            : this(endpoint, credencial, timeout, new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = true,
                CookieContainer = new CookieContainer()
            })
        {
        }

        internal ClienteNfseIpm(Uri endpoint, NetworkCredential credencial, TimeSpan timeout, HttpMessageHandler handler)
        {
            if (endpoint == null || !endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps ||
                endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0)
                throw new ArgumentException("Configure uma URL HTTPS válida para a IPM.", nameof(endpoint));
            if (credencial == null || !Regex.IsMatch(credencial.UserName, @"\A(?:[0-9]{11}|[0-9]{14})\z") ||
                string.IsNullOrEmpty(credencial.Password))
                throw new ArgumentException("Configure CPF/CNPJ e senha do Web Service da IPM.", nameof(credencial));
            if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(3))
                throw new ArgumentOutOfRangeException(nameof(timeout));

            this.endpoint = endpoint;
            this.timeout = timeout;
            var dados = Encoding.UTF8.GetBytes(credencial.UserName + ":" + credencial.Password);
            autenticacao = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(dados));
            http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        }

        public RetornoFiscal Enviar(byte[] xmlPersistido, string identificador)
        {
            ValidarEnvio(xmlPersistido, identificador, teste: false);
            return Interpretar(EnviarXml(xmlPersistido), identificador: identificador);
        }

        public RetornoFiscal ValidarEmissao(byte[] xml, string identificador)
        {
            ValidarEnvio(xml, identificador, teste: true);
            var retorno = EnviarXml(xml);
            var raiz = LerRaiz(retorno.Xml);
            var mensagens = raiz?.Elements("mensagem").SelectMany(m => m.Elements("codigo")).ToArray();
            if ((raiz?.Name == "retorno" || raiz?.Name == "nfse") &&
                retorno.StatusHttp >= 200 && retorno.StatusHttp < 300 &&
                mensagens?.Length == 1 &&
                string.Equals(mensagens[0].Value.Trim().TrimEnd('.'), "NFS-e válida para emissão",
                    StringComparison.OrdinalIgnoreCase) && ConfirmarRetornoDeTeste(raiz))
            {
                retorno.Tipo = TipoRetorno.TesteValido;
                return retorno;
            }

            var interpretado = Interpretar(retorno, identificador: identificador);
            if (interpretado.Tipo == TipoRetorno.Autorizada)
                interpretado.Tipo = TipoRetorno.Inconclusivo;
            return interpretado;
        }

        private bool ConfirmarRetornoDeTeste(XElement raiz)
        {
            var numeros = raiz.Descendants("numero_nfse")
                .Where(e => !string.IsNullOrWhiteSpace(e.Value)).ToArray();
            var autenticidades = raiz.Descendants("cod_verificador_autenticidade")
                .Where(e => !string.IsNullOrWhiteSpace(e.Value)).ToArray();
            if (numeros.Length == 0 && autenticidades.Length == 0)
                return true;
            if (numeros.Length != 1 || autenticidades.Length != 1 || numeros[0].Parent != autenticidades[0].Parent ||
                autenticidades[0].Value.Trim().Length > 40)
                return false;

            // O IPM de Guarapuava pode simular um número e um código mesmo com nfse_teste=1.
            // Confirma que o código simulado não é encontrado antes de considerar o teste aprovado.
            try
            {
                var consulta = ConsultarPorAutenticidade(autenticidades[0].Value.Trim());
                return consulta.StatusHttp >= 200 && consulta.StatusHttp < 300 &&
                    consulta.Tipo != TipoRetorno.Autorizada && consulta.CodigoEmissor == 206;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
            {
                return false;
            }
        }

        private static void ValidarEnvio(byte[] xmlPersistido, string identificador, bool teste)
        {
            if (string.IsNullOrWhiteSpace(identificador) || identificador.Length > 80)
                throw new ArgumentException("Identificador IPM inválido.", nameof(identificador));

            var raiz = LerRaiz(xmlPersistido);
            var marcadoresTeste = raiz?.Elements("nfse_teste").ToArray();
            var modoValido = teste
                ? marcadoresTeste?.Length == 1 && raiz.Elements().First() == marcadoresTeste[0]
                    && marcadoresTeste[0].Value == "1" && !marcadoresTeste[0].HasElements
                : marcadoresTeste?.Length == 0;
            if (raiz?.Name != "nfse" || raiz.Elements("identificador").Count() != 1 ||
                Valor(raiz, "identificador") != identificador || raiz.Elements("pesquisa").Any() ||
                !modoValido || raiz.Elements("nf").Count() != 1 ||
                raiz.Element("nf").Elements().Any(e => e.Name == "situacao" || e.Name == "situacao_codigo_nfse"
                    || e.Name == "numero_nfse" || e.Name == "cod_verificador_autenticidade") ||
                string.IsNullOrWhiteSpace(Valor(raiz.Element("nf"), "valor_total")) ||
                string.IsNullOrWhiteSpace(Valor(raiz.Element("prestador"), "cpfcnpj")))
                throw new ArgumentException("O XML deve ter o identificador persistido e representar uma emissão IPM.",
                    nameof(xmlPersistido));

        }

        public RetornoFiscal ConsultarPorAutenticidade(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 40)
                throw new ArgumentException("Código de autenticidade IPM inválido.", nameof(codigo));
            var resposta = Consultar(new XElement("codigo_autenticidade", codigo));
            return Interpretar(resposta, autenticidade: codigo);
        }

        public RetornoFiscal ConsultarPorNumero(string numero, string serie, string cadastro)
        {
            ValidarDigitos(numero, 9, nameof(numero));
            ValidarDigitos(serie, 1, nameof(serie));
            ValidarDigitos(cadastro, 9, nameof(cadastro));
            var resposta = Consultar(new XElement("numero", numero), new XElement("serie_nfse", serie),
                new XElement("cadastro", cadastro));
            return Interpretar(resposta, numero: numero, serie: serie);
        }

        private RetornoFiscal Consultar(params XElement[] campos)
        {
            var doc = new XElement("nfse", new XElement("pesquisa", campos));
            return EnviarXml(Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)));
        }

        private RetornoFiscal EnviarXml(byte[] xml) => EnviarXmlAsync(xml).GetAwaiter().GetResult();

        private async Task<RetornoFiscal> EnviarXmlAsync(byte[] xml)
        {
            using (var cancelamento = new CancellationTokenSource(timeout))
            {
                await requisicao.WaitAsync(cancelamento.Token).ConfigureAwait(false);
                try
                {
                    using (var mensagem = new HttpRequestMessage(HttpMethod.Post, endpoint))
                    using (var corpo = new MultipartFormDataContent())
                    {
                        var arquivo = new ByteArrayContent(xml);
                        arquivo.Headers.ContentType = new MediaTypeHeaderValue("text/xml");
                        corpo.Add(arquivo, "xml", "nfse.xml");
                        mensagem.Content = corpo;
                        mensagem.Headers.Authorization = autenticacao;

                        using (var resposta = await http.SendAsync(mensagem, HttpCompletionOption.ResponseHeadersRead,
                            cancelamento.Token).ConfigureAwait(false))
                        {
                            var retorno = new RetornoFiscal { StatusHttp = (int)resposta.StatusCode };
                            if (resposta.Content == null)
                                return retorno;
                            if (resposta.Content.Headers.ContentLength > LimiteResposta)
                                return retorno;
                            using (var stream = await resposta.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var buffer = new MemoryStream())
                            {
                                var bloco = new byte[8192];
                                int lidos;
                                while ((lidos = await stream.ReadAsync(bloco, 0, bloco.Length,
                                    cancelamento.Token).ConfigureAwait(false)) != 0)
                                {
                                    if (buffer.Length + lidos > LimiteResposta)
                                        return retorno;
                                    buffer.Write(bloco, 0, lidos);
                                }
                                retorno.Xml = buffer.ToArray();
                                return retorno;
                            }
                        }
                    }
                }
                finally
                {
                    requisicao.Release();
                }
            }
        }

        private static RetornoFiscal Interpretar(RetornoFiscal retorno, string identificador = null,
            string autenticidade = null, string numero = null, string serie = null)
        {
            var raiz = LerRaiz(retorno.Xml);
            if (raiz?.Name != "retorno" && raiz?.Name != "nfse")
                return retorno;
            var codigos = raiz.Elements("mensagem")
                .Concat(raiz.Elements("nfse").Elements("mensagem"))
                .SelectMany(mensagem => mensagem.Elements("codigo"))
                .Select(elemento => Regex.Match(elemento.Value.Trim(), @"\A([0-9]{1,5})(?:\s*-|\s*\z)"))
                .Where(match => match.Success)
                .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
                .ToArray();
            if (codigos.Length > 0)
                retorno.CodigoEmissor = codigos[0];
            if (retorno.StatusHttp < 200 || retorno.StatusHttp >= 300)
                return retorno;
            var grupos = new[] { raiz }.Concat(raiz.Elements("nfe")).Concat(raiz.Elements("nf"))
                .Concat(raiz.Elements("nfse").SelectMany(nota => new[] { nota }
                    .Concat(nota.Elements("nfe")).Concat(nota.Elements("nf"))));
            var documentos = grupos.Where(g => Valor(g, "numero_nfse") != null).ToArray();
            if (documentos.Length == 1)
            {
                var grupo = documentos[0];
                var numeroRetorno = Valor(grupo, "numero_nfse");
                var codigo = Valor(grupo, "cod_verificador_autenticidade");
                var identificadorRetorno = Valor(raiz, "identificador") ??
                    Valor(raiz.Element("nfse"), "identificador");
                if (Valor(grupo, "situacao_codigo_nfse") == "1" &&
                    Regex.IsMatch(numeroRetorno, @"\A[0-9]{1,9}\z") && !string.IsNullOrWhiteSpace(codigo) &&
                    codigos.All(c => c == 1) &&
                    (identificador == null || identificadorRetorno == null || identificadorRetorno == identificador) &&
                    (autenticidade == null || codigo == autenticidade) &&
                    (numero == null || (MesmoNumero(numero, numeroRetorno) &&
                                        MesmoNumero(serie, Valor(grupo, "serie_nfse")))))
                {
                    retorno.Tipo = TipoRetorno.Autorizada;
                    retorno.Numero = numeroRetorno;
                    retorno.CodigoVerificacao = codigo;
                }
            }
            else if (documentos.Length == 0 && identificador != null && codigos.Length > 0 &&
                codigos.All(CodigoDeValidacaoFiscal))
            {
                retorno.Tipo = TipoRetorno.Rejeitada;
            }
            return retorno;
        }

        private static bool CodigoDeValidacaoFiscal(int codigo)
        {
            switch (codigo)
            {
                case 2: case 3: case 7: case 8: case 11: case 12: case 13: case 14:
                case 15: case 16: case 17: case 18: case 19: case 20: case 21: case 22:
                case 23: case 24: case 26: case 34:
                    return true;
                default:
                    return false;
            }
        }

        private static bool MesmoNumero(string esperado, string recebido) =>
            recebido != null && Regex.IsMatch(recebido, @"\A[0-9]{1,9}\z") &&
            esperado.TrimStart('0') == recebido.TrimStart('0');

        private static void ValidarDigitos(string valor, int tamanho, string parametro)
        {
            if (string.IsNullOrEmpty(valor) || valor.Length > tamanho || !Regex.IsMatch(valor, @"\A[0-9]+\z"))
                throw new ArgumentException("Chave de consulta IPM inválida.", parametro);
        }

        private static string Valor(XElement elemento, string nome) => elemento?.Element(nome)?.Value.Trim();

        private static XElement LerRaiz(byte[] xml)
        {
            if (xml == null || xml.Length == 0 || xml.Length > LimiteResposta)
                return null;
            try
            {
                using (var stream = new MemoryStream(xml, writable: false))
                using (var leitor = XmlReader.Create(stream, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = LimiteResposta
                }))
                    return XDocument.Load(leitor).Root;
            }
            catch (XmlException)
            {
                return null;
            }
        }

        public void Dispose()
        {
            http.Dispose();
            requisicao.Dispose();
        }
    }
}
