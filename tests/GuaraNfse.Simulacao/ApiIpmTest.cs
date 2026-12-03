using System;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RM.Cst.NfseGuarapuava.Data;
using RM.Cst.NfseGuarapuava.Intf;

internal static class ApiIpmTest
{
    private const string Documento = "<nfse><identificador>id-1</identificador><nf><valor_total>100,00</valor_total></nf><prestador><cpfcnpj>00000000000000</cpfcnpj></prestador></nfse>";
    private const string Autorizada = "<retorno><mensagem><codigo>00001 - Sucesso</codigo></mensagem><numero_nfse>42</numero_nfse><serie_nfse>1</serie_nfse><situacao_codigo_nfse>1</situacao_codigo_nfse><cod_verificador_autenticidade>123456</cod_verificador_autenticidade></retorno>";

    public static void Executar()
    {
        var handler = new RespostaSimulada();
        using (var cliente = new ClienteNfseIpm(new Uri("https://guarapuava.invalid/"), new NetworkCredential("00000000000000", "simulada"), TimeSpan.FromSeconds(1), handler))
        {
            var xml = Encoding.UTF8.GetBytes(Documento);
            handler.Corpo = Autorizada;
            var retorno = cliente.Enviar(xml, "id-1");
            Exigir(retorno.Tipo == TipoRetorno.Autorizada && retorno.Numero == "42" && retorno.StatusHttp == 200 && retorno.CodigoEmissor == 1);
            Exigir(handler.Dados.SequenceEqual(xml));
            Exigir(cliente.ConsultarPorNumero("042", "1", "83").Tipo == TipoRetorno.Autorizada);
            Exigir(Encoding.UTF8.GetString(handler.Dados) == "<nfse><pesquisa><numero>042</numero><serie_nfse>1</serie_nfse><cadastro>83</cadastro></pesquisa></nfse>");
            Exigir(cliente.ConsultarPorAutenticidade("123456").Tipo == TipoRetorno.Autorizada);
            Exigir(cliente.ConsultarPorAutenticidade("999999").Tipo == TipoRetorno.Inconclusivo);

            handler.Corpo = "<retorno><mensagem><codigo>00026 - Valor inválido</codigo></mensagem></retorno>";
            Exigir(cliente.Enviar(xml, "id-1").Tipo == TipoRetorno.Rejeitada);
            handler.Corpo = "<retorno><mensagem><codigo>00209 - Duplicidade</codigo></mensagem></retorno>";
            Exigir(cliente.Enviar(xml, "id-1").Tipo == TipoRetorno.Inconclusivo);
            handler.Corpo = "<retorno><mensagem><codigo>00001 - Sucesso</codigo></mensagem></retorno>";
            Exigir(cliente.Enviar(xml, "id-1").Tipo == TipoRetorno.Inconclusivo);
            handler.Corpo = Autorizada;
            handler.Status = HttpStatusCode.ServiceUnavailable;
            Exigir(cliente.Enviar(xml, "id-1").Tipo == TipoRetorno.Inconclusivo);
            var antes = handler.Chamadas;
            try { cliente.Enviar(xml, "outro"); throw new Exception("Identificador deveria ser recusado."); }
            catch (ArgumentException) { }
            Exigir(handler.Chamadas == antes);

            handler.Status = HttpStatusCode.OK;
            handler.Corpo = "<!DOCTYPE retorno [<!ENTITY teste SYSTEM 'https://guarapuava.invalid/externo'>]><retorno>&teste;</retorno>";
            Exigir(cliente.Enviar(xml, "id-1").Tipo == TipoRetorno.Inconclusivo);
            handler.Interromper = true;
            antes = handler.Chamadas;
            try { cliente.Enviar(xml, "id-1"); throw new Exception("Timeout deveria interromper o envio."); }
            catch (OperationCanceledException) { }
            Exigir(handler.Chamadas == antes + 1);
        }
        Console.WriteLine("11 cenários HTTP/IPM simulados aprovados.");
    }

    private static void Exigir(bool condicao)
    {
        if (!condicao) throw new Exception("Validação IPM falhou.");
    }

    private sealed class RespostaSimulada : HttpMessageHandler
    {
        public string Corpo { get; set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public byte[] Dados { get; private set; }
        public int Chamadas { get; private set; }
        public bool Interromper { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancelamento)
        {
            Chamadas++;
            var parte = ((MultipartFormDataContent)request.Content).Single();
            Exigir(request.Method == HttpMethod.Post && request.Headers.Authorization.Scheme == "Basic" &&
                parte.Headers.ContentDisposition.Name.Trim('"') == "xml" && parte.Headers.ContentType.MediaType == "text/xml");
            Dados = await parte.ReadAsByteArrayAsync();
            if (Interromper)
                await Task.Delay(Timeout.Infinite, cancelamento);
            return new HttpResponseMessage(Status) { Content = new StringContent(Corpo, Encoding.UTF8, "text/xml") };
        }
    }
}
