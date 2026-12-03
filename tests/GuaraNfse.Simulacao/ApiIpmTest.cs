using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Xml.Serialization;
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
            VerificarModoTeste(cliente, handler, xml);
            handler.Corpo = "<!DOCTYPE retorno [<!ENTITY teste SYSTEM 'https://guarapuava.invalid/externo'>]><retorno>&teste;</retorno>";
            Exigir(cliente.Enviar(xml, "id-1").Tipo == TipoRetorno.Inconclusivo);
            handler.Interromper = true;
            antes = handler.Chamadas;
            try { cliente.Enviar(xml, "id-1"); throw new Exception("Timeout deveria interromper o envio."); }
            catch (OperationCanceledException) { }
            Exigir(handler.Chamadas == antes + 1);
        }
        Console.WriteLine("11 cenários HTTP/IPM simulados aprovados.");
        Console.WriteLine("Geração IBS/CBS, validação IPM e isolamento entre teste e emissão aprovados.");
        VerificarDescricaoEscolar();
    }

    private static void VerificarDescricaoEscolar()
    {
        const string historico = "Mensalidade - ALUNO: Aluno simulado RA: 0001 - SERVIÇO: ENSINO MÉDIO VENC 12/10/2026";
        var descricao = LeituraMovimento2203.DescreverServico("Mensalidade", historico, null, "ENSINO MÉDIO - 1ª SÉRIE A");
        Exigir(descricao == historico + " - Série: 1ª SÉRIE A");
        Exigir(LeituraMovimento2203.DescreverServico("Mensalidade", "Observação interna", null, null) == "Mensalidade");
        Exigir(LeituraMovimento2203.DescreverServico("Mensalidade", historico, null, null) == historico);
        Console.WriteLine("Descrição escolar da NFS-e validada.");
    }

    private static void VerificarModoTeste(ClienteNfseIpm cliente, RespostaSimulada handler, byte[] xmlNormal)
    {
        var perfil = new EmissaoIpm2203
        {
            MapeamentoConfirmado = true, RequerAssinaturaDigital = false, RequerRps = false,
            RequerUnidades = false, DestacarIbsCbs = true, IdentificadorFiscal = "teste-1",
            CidadeTomPrestador = "7583", CidadeTomTomador = "7583", TipoTomador = "J",
            DataFatoGerador = new DateTime(2026, 12, 2), ValorTotal = 100m,
            IbsCbs = new IbsCbsIpm2203
            {
                MunicipioIncidenciaIbge = "4109401", ConsumidorFinal = false, IndicadorOperacao = "030101",
                Cst = "200", ClassificacaoTributaria = "200028"
            },
            Itens = new[]
            {
                new ItemEmissaoIpm2203
                {
                    SequenciaItem = 1, CodigoLc116 = "80101002", CodigoNbs = "122011900",
                    CodigoLocalPrestacao = "7583", TributaMunicipioPrestador = true,
                    TributaMunicipioTomador = false, SituacaoTributaria = 7, AliquotaIss = 2m, ValorTributavel = 100m
                }
            }
        };
        var serializer = new XmlSerializer(typeof(EmissaoIpm2203));
        using (var perfilXml = new MemoryStream())
        {
            serializer.Serialize(perfilXml, perfil);
            perfilXml.Position = 0;
            perfil = (EmissaoIpm2203)serializer.Deserialize(perfilXml);
        }
        var movimento = new Movimento2203
        {
            Chave = new MovimentoKey(1, 1), CodFilial = 4, DataMovimento = perfil.DataFatoGerador.Value,
            DocumentoPrestador = "00000000000000", DocumentoTomador = "00000000000000",
            NomeTomador = "Tomador simulado",
            Itens = new[] { new ItemMovimento2203 { Sequencia = 1, DescricaoServico = "Serviço simulado" } }
        };
        var fiscal = GeradorXmlNfseIpm.Preparar(movimento, perfil, teste: true);
        var xml = XDocument.Parse(Encoding.UTF8.GetString(fiscal.XmlEnvio)).Root;
        Exigir(xml.Elements().First().Name == "nfse_teste" && (string)xml.Element("nfse_teste") == "1");
        Exigir((string)xml.Element("nf").Element("IBSCBS").Element("cLocalidadeIncid") == "4109401");
        Exigir((string)xml.Element("IBSCBS").Element("valores").Element("trib").Element("gIBSCBS")
            .Element("cClassTrib") == "200028");
        Exigir((string)xml.Element("itens").Element("lista").Element("codigo_nbs") == "122011900");

        perfil.IdentificadorFiscal = "oficial-1";
        var oficial = GeradorXmlNfseIpm.Preparar(movimento, perfil);
        Exigir(TesteEmissaoIpm.PossuiOsMesmosDadosFiscais(fiscal.XmlEnvio, oficial.XmlEnvio));
        Exigir(!TesteEmissaoIpm.PossuiOsMesmosDadosFiscais(fiscal.XmlEnvio, fiscal.XmlEnvio));
        perfil.ValorDesconto = 0m;
        var comDescontoZero = GeradorXmlNfseIpm.Preparar(movimento, perfil);
        Exigir(TesteEmissaoIpm.PossuiOsMesmosDadosFiscais(fiscal.XmlEnvio, comDescontoZero.XmlEnvio));
        perfil.ValorDesconto = 10m;
        var comDesconto = GeradorXmlNfseIpm.Preparar(movimento, perfil);
        Exigir(!TesteEmissaoIpm.PossuiOsMesmosDadosFiscais(fiscal.XmlEnvio, comDesconto.XmlEnvio));
        perfil.ValorDesconto = 0m;
        perfil.ValorTotal = 99m;
        var alterado = GeradorXmlNfseIpm.Preparar(movimento, perfil);
        Exigir(!TesteEmissaoIpm.PossuiOsMesmosDadosFiscais(fiscal.XmlEnvio, alterado.XmlEnvio));

        var antes = handler.Chamadas;
        try { cliente.ValidarEmissao(xmlNormal, "id-1"); throw new Exception("XML real aceito no modo teste."); }
        catch (ArgumentException) { }
        try { cliente.Enviar(fiscal.XmlEnvio, fiscal.IdentificadorFiscal); throw new Exception("XML de teste aceito no modo real."); }
        catch (ArgumentException) { }
        Exigir(handler.Chamadas == antes);

        handler.Corpo = "<retorno><mensagem><codigo>NFS-e válida para emissão.</codigo></mensagem></retorno>";
        Exigir(cliente.ValidarEmissao(fiscal.XmlEnvio, fiscal.IdentificadorFiscal).Tipo == TipoRetorno.TesteValido);
        Exigir(handler.Dados.SequenceEqual(fiscal.XmlEnvio));
        handler.Corpo = Autorizada;
        Exigir(cliente.ValidarEmissao(fiscal.XmlEnvio, fiscal.IdentificadorFiscal).Tipo == TipoRetorno.Inconclusivo);

        var simulado = Autorizada.Replace("00001 - Sucesso", "NFS-e válida para emissão.");
        handler.Corpo = simulado;
        handler.CorpoSeguinte = "<retorno><mensagem><codigo>00206 - Nota não encontrada</codigo></mensagem></retorno>";
        Exigir(cliente.ValidarEmissao(fiscal.XmlEnvio, fiscal.IdentificadorFiscal).Tipo == TipoRetorno.TesteValido);
        Exigir(Encoding.UTF8.GetString(handler.Dados).Contains("<codigo_autenticidade>123456</codigo_autenticidade>"));
        handler.Corpo = simulado;
        handler.CorpoSeguinte = Autorizada;
        Exigir(cliente.ValidarEmissao(fiscal.XmlEnvio, fiscal.IdentificadorFiscal).Tipo == TipoRetorno.Inconclusivo);
        handler.Corpo = "<retorno><mensagem><codigo>00034 - Alíquota inválida</codigo></mensagem></retorno>";
        Exigir(cliente.ValidarEmissao(fiscal.XmlEnvio, fiscal.IdentificadorFiscal).Tipo == TipoRetorno.Rejeitada);
    }

    private static void Exigir(bool condicao)
    {
        if (!condicao) throw new Exception("Validação IPM falhou.");
    }

    private sealed class RespostaSimulada : HttpMessageHandler
    {
        public string Corpo { get; set; }
        public string CorpoSeguinte { get; set; }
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
            var corpo = Corpo;
            if (CorpoSeguinte != null)
            {
                Corpo = CorpoSeguinte;
                CorpoSeguinte = null;
            }
            return new HttpResponseMessage(Status) { Content = new StringContent(corpo, Encoding.UTF8, "text/xml") };
        }
    }
}
