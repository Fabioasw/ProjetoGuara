using System;
using System.Text;
using RM.Cst.NfseGuarapuava.Data;
using RM.Cst.NfseGuarapuava.Intf;

sealed class Test : IIntegracaoFiscalRm, ITransmissaoRepository
{
    private static readonly MovimentoKey Key = new MovimentoKey(1, 2);
    private static readonly byte[] Xml = Encoding.UTF8.GetBytes("<nfse />");
    private readonly MovimentoFiscal fiscal = new MovimentoFiscal
    { CodFilial = 1, Emissor = "Simulado", EscopoFiscal = "A", IdentificadorFiscal = "B", XmlEnvio = Xml };
    private Transmissao registro;
    private TipoRetorno anterior = TipoRetorno.AusenciaConfirmada;
    private TipoRetorno envio = TipoRetorno.Autorizada;
    private TipoRetorno consulta = TipoRetorno.Inconclusivo;
    private bool falharRm;
    private int envios;
    private int aplicacoes;
    private byte[] salvo;

    public static void Main()
    {
        var recuperacao = new Test { falharRm = true };
        recuperacao.Rodar();
        Exigir(recuperacao.registro.Estado == SituacaoFiscal.Autorizada &&
            recuperacao.registro.EstadoRm == SituacaoRm.Pendente);
        recuperacao.falharRm = false;
        recuperacao.Rodar();
        Exigir(recuperacao.envios == 1 && recuperacao.aplicacoes == 2 &&
            recuperacao.registro.EstadoRm == SituacaoRm.Atualizada);

        var indeterminada = new Test { envio = TipoRetorno.Inconclusivo };
        indeterminada.Rodar();
        indeterminada.Rodar();
        Exigir(indeterminada.envios == 1 && indeterminada.registro.Estado == SituacaoFiscal.Indeterminada);
        indeterminada.consulta = TipoRetorno.Autorizada;
        indeterminada.Rodar();
        Exigir(indeterminada.envios == 1 && indeterminada.registro.EstadoRm == SituacaoRm.Atualizada);

        var anterior = new Test { anterior = TipoRetorno.Autorizada };
        anterior.Rodar();
        Exigir(anterior.envios == 0 && anterior.registro.Estado == SituacaoFiscal.Autorizada);
        var verificacao = new Test { anterior = TipoRetorno.Inconclusivo };
        verificacao.Rodar();
        Exigir(verificacao.envios == 0 && verificacao.registro.Estado == SituacaoFiscal.VerificacaoPendente);
        Console.WriteLine("4 cenários simulados aprovados.");
        ApiIpmTest.Executar();
    }

    private void Rodar() => new TransmissaoNfse(this, this).Executar("operador", Key);
    private static void Exigir(bool condicao) { if (!condicao) throw new Exception("Validação falhou."); }
    private static RetornoFiscal Retorno(TipoRetorno tipo) =>
        new RetornoFiscal { Tipo = tipo, Xml = Xml, Numero = "42" };
    public void ValidarAcesso(string usuario, MovimentoKey chave) { }
    public MovimentoFiscal PrepararMovimento(MovimentoKey chave) => fiscal;
    public RetornoFiscal VerificarEmissaoAnterior(MovimentoKey chave, MovimentoFiscal f) => Retorno(anterior);
    public RetornoFiscal ConsultarTransmissao(MovimentoKey chave, MovimentoFiscal f) => Retorno(consulta);
    public RetornoFiscal Transmitir(MovimentoFiscal f, byte[] xml)
    {
        Exigir(registro.Estado == SituacaoFiscal.EnvioIniciado && ReferenceEquals(salvo, xml));
        envios++;
        return Retorno(envio);
    }
    public void AplicarRetornoNoRm(MovimentoKey chave, RetornoFiscal r)
    {
        Exigir(ReferenceEquals(registro.Retorno, r) && r.Numero == "42");
        aplicacoes++;
        if (falharRm) throw new InvalidOperationException();
    }
    public Transmissao Ler(MovimentoKey chave) => registro;
    public bool Reservar(MovimentoKey chave, MovimentoFiscal f, string usuario, Guid reserva)
    {
        registro = new Transmissao { Estado = SituacaoFiscal.Reservada, Reserva = reserva, Fiscal = f };
        return true;
    }
    public bool Iniciar(MovimentoKey chave, Guid reserva, byte[] xml)
    {
        registro.Estado = SituacaoFiscal.EnvioIniciado;
        salvo = xml;
        return true;
    }
    public bool GravarRetorno(MovimentoKey chave, Guid reserva, RetornoFiscal r, string origem, SituacaoFiscal estado)
    {
        registro.Estado = estado;
        registro.Retorno = r;
        if (estado == SituacaoFiscal.Autorizada) registro.EstadoRm = SituacaoRm.Pendente;
        return true;
    }
    public bool AtualizarRm(MovimentoKey chave, Action<RetornoFiscal> aplicar)
    {
        try { aplicar(registro.Retorno); }
        catch (InvalidOperationException) { return false; }
        registro.EstadoRm = SituacaoRm.Atualizada;
        return true;
    }
}
