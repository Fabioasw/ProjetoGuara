using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using RM.Cst.NfseGuarapuava.Intf;

namespace RM.Cst.NfseGuarapuava.Data
{
    internal sealed class Transmissao
    {
        public MovimentoFiscal Fiscal { get; set; }
        public SituacaoFiscal Estado { get; set; }
        public SituacaoRm EstadoRm { get; set; }
        public Guid Reserva { get; set; }
        public bool ReservaVencida { get; set; }
        public RetornoFiscal Retorno { get; set; }
    }

    internal interface ITransmissaoRepository
    {
        Transmissao Ler(MovimentoKey chave);
        bool Reservar(MovimentoKey chave, MovimentoFiscal fiscal, string usuario, Guid reserva);
        bool Iniciar(MovimentoKey chave, Guid reserva, byte[] xml);
        bool GravarRetorno(MovimentoKey chave, Guid reserva, RetornoFiscal retorno, string origem,
            SituacaoFiscal estado);
        bool AtualizarRm(MovimentoKey chave, Action<RetornoFiscal> aplicar);
    }

    internal sealed class TransmissaoRepository : ITransmissaoRepository
    {
        private readonly string connectionString;

        public TransmissaoRepository(string connectionString)
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            builder.Encrypt = true;
            builder.TrustServerCertificate = false;
            connectionString = builder.ConnectionString;
            if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
                throw new ArgumentException("Configure explicitamente o banco de transmissão.");
            this.connectionString = connectionString;
        }

        public Transmissao Ler(MovimentoKey chave)
        {
            using (var connection = Abrir())
                return Ler(connection, chave);
        }

        public byte[] LerXmlEnvio(MovimentoKey chave, int filial)
        {
            using (var connection = Abrir())
            {
                if (!ControleDisponivel(connection))
                    return null;

                using (var cmd = Comando(connection, chave, @"
SELECT CASE WHEN DATALENGTH(XmlEnvio) <= 8388608 THEN XmlEnvio END
FROM dbo.GuaraNfseTransmissao
WHERE CodColigada=@coligada AND IdMov=@movimento AND CodFilial=@filial;"))
                {
                    Parametro(cmd, "@filial", SqlDbType.Int, filial);
                    return cmd.ExecuteScalar() as byte[];
                }
            }
        }

        public Movimento2203 LerMovimento2203(MovimentoKey chave, int filial)
        {
            using (var connection = Abrir())
            using (var cmd = Comando(connection, chave, @"
SELECT m.CODFILIAL,m.NUMEROMOV,m.SERIE,m.DATAMOVIMENTO,m.DATAEMISSAO,m.DATASAIDA,
       m.VALORLIQUIDO,m.VALORDESC,m.VALORDESCCONDICIONAL,m.CODMUNSERVICO,m.CODETDMUNSERV,
       f.CGC,f.INSCMUN,f.CODMUNICIPIO,f.ESTADO,
       c.CGCCFO,c.NOME,c.PESSOAFISOUJUR,c.RUA,c.NUMERO,c.BAIRRO,c.CEP,c.CODMUNICIPIO,c.CODETD,tm.TIPODESTIN,
       mf.VLRDEDUCAOMATERIAL,mf.VLRDEDCAOSUBEMPREITADA,mf.VLRDEDUCAOOUTRO
FROM dbo.TMOV m
JOIN dbo.GFILIAL f ON f.CODCOLIGADA=m.CODCOLIGADA AND f.CODFILIAL=m.CODFILIAL
JOIN dbo.TTMV tm ON tm.CODCOLIGADA=m.CODCOLIGADA AND tm.CODTMV=m.CODTMV
LEFT JOIN dbo.FCFO c ON c.CODCOLIGADA=m.CODCOLCFO AND c.CODCFO=m.CODCFO
LEFT JOIN dbo.TMOVFISCAL mf ON mf.CODCOLIGADA=m.CODCOLIGADA AND mf.IDMOV=m.IDMOV
WHERE m.CODCOLIGADA=@coligada AND m.IDMOV=@movimento AND m.CODFILIAL=@filial
  AND m.CODTMV=@tipo AND m.DATAMOVIMENTO>=@inicio;

SELECT i.NSEQITMMOV,i.IDPRD,i.QUANTIDADE,i.PRECOUNITARIO,i.VALORTOTALITEM,i.VALORDESC,i.RATEIODESC,
       p.DESCRICAO,p.TIPO
FROM dbo.TITMMOV i
LEFT JOIN dbo.TPRD p ON p.CODCOLIGADA=i.CODCOLIGADA AND p.IDPRD=i.IDPRD
WHERE i.CODCOLIGADA=@coligada AND i.IDMOV=@movimento
ORDER BY i.NSEQITMMOV;

SELECT t.NSEQITMMOV,t.CODTRB,d.TIPOTRIBFISC,t.TIPORECOLHIMENTO,t.BASEDECALCULO,t.ALIQUOTA,t.VALOR,
       t.NATOPERNFSE,t.SITTRIBUTARIA
FROM dbo.TTRBMOV t
LEFT JOIN dbo.DTRIBUTO d ON d.CODCOLIGADA=t.CODCOLIGADA AND d.CODTRB=t.CODTRB
WHERE t.CODCOLIGADA=@coligada AND t.IDMOV=@movimento
ORDER BY t.NSEQITMMOV,t.CODTRB;

SELECT DISTINCT i.NSEQITMMOV,t.CODTRB,escopo.Origem,escopo.Municipio,cfg.CODIGOSERVICO,cfg.CODIGOSERVICOFEDERAL
FROM dbo.TMOV m
JOIN dbo.GFILIAL f ON f.CODCOLIGADA=m.CODCOLIGADA AND f.CODFILIAL=m.CODFILIAL
JOIN dbo.TITMMOV i ON i.CODCOLIGADA=m.CODCOLIGADA AND i.IDMOV=m.IDMOV
JOIN dbo.TTRBMOV t ON t.CODCOLIGADA=i.CODCOLIGADA AND t.IDMOV=i.IDMOV AND t.NSEQITMMOV=i.NSEQITMMOV
CROSS APPLY (VALUES (N'Filial',f.ESTADO,f.CODMUNICIPIO),
                    (N'Prestação',m.CODETDMUNSERV,m.CODMUNSERVICO)) escopo(Origem,Uf,Municipio)
LEFT JOIN dbo.DTRBMUNICIPIOPRD cfg ON cfg.CODCOLIGADA=i.CODCOLIGADA AND cfg.IDPRD=i.IDPRD
    AND cfg.CODTRB=t.CODTRB AND cfg.CODETDMUNICIPIO=escopo.Uf AND cfg.CODMUNICIPIO=escopo.Municipio
WHERE m.CODCOLIGADA=@coligada AND m.IDMOV=@movimento
ORDER BY i.NSEQITMMOV,t.CODTRB,escopo.Origem;"))
            {
                Parametro(cmd, "@filial", SqlDbType.Int, filial);
                Parametro(cmd, "@tipo", SqlDbType.VarChar, Movimento2203.CodigoTipo, 10);
                Parametro(cmd, "@inicio", SqlDbType.Date, Movimento2203.InicioRecorte);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read())
                        throw new InvalidOperationException("Movimento 2.2.03 fora do recorte ou da filial atual.");

                    var movimento = new Movimento2203
                    {
                        Chave = chave, CodFilial = filial, NumeroMovimento = CampoTexto(r, 1),
                        SerieMovimento = CampoTexto(r, 2), DataMovimento = r.GetDateTime(3),
                        DataEmissao = CampoData(r, 4), DataSaida = CampoData(r, 5), ValorLiquido = CampoDecimal(r, 6),
                        DescontoMovimento = CampoDecimal(r, 7), DescontoCondicional = CampoDecimal(r, 8),
                        MunicipioPrestacao = CampoTexto(r, 9), UfPrestacao = CampoTexto(r, 10),
                        DocumentoPrestador = CampoTexto(r, 11), InscricaoMunicipalPrestador = CampoTexto(r, 12),
                        MunicipioPrestador = CampoTexto(r, 13), UfPrestador = CampoTexto(r, 14),
                        DocumentoTomador = CampoTexto(r, 15), NomeTomador = CampoTexto(r, 16), TipoTomadorRm = CampoTexto(r, 17),
                        LogradouroTomador = CampoTexto(r, 18), NumeroEnderecoTomador = CampoTexto(r, 19),
                        BairroTomador = CampoTexto(r, 20), CepTomador = CampoTexto(r, 21),
                        MunicipioTomador = CampoTexto(r, 22), UfTomador = CampoTexto(r, 23), TipoDestinatarioRm = CampoTexto(r, 24),
                        DeducaoMaterial = CampoDecimal(r, 25), DeducaoSubempreitada = CampoDecimal(r, 26),
                        OutrasDeducoes = CampoDecimal(r, 27)
                    };
                    if (r.Read())
                        throw new InvalidOperationException("O movimento possui vínculos cadastrais ambíguos.");

                    movimento.Itens = LerColecao(r, item => new ItemMovimento2203
                    {
                        Sequencia = Convert.ToInt32(item[0]), IdProduto = Convert.ToInt32(item[1]),
                        Quantidade = CampoDecimal(item, 2), ValorUnitario = CampoDecimal(item, 3),
                        ValorTotalItem = CampoDecimal(item, 4), DescontoItem = CampoDecimal(item, 5),
                        DescontoRateado = CampoDecimal(item, 6), DescricaoServico = CampoTexto(item, 7),
                        TipoProdutoRm = CampoTexto(item, 8)
                    });
                    movimento.Tributos = LerColecao(r, tributo => new TributoMovimento2203
                    {
                        SequenciaItem = tributo.IsDBNull(0) ? (int?)null : Convert.ToInt32(tributo[0]),
                        CodigoTributo = CampoTexto(tributo, 1), TipoTributoFiscal = CampoTexto(tributo, 2),
                        TipoRecolhimento = CampoTexto(tributo, 3), BaseCalculo = CampoDecimal(tributo, 4),
                        Aliquota = CampoDecimal(tributo, 5), Valor = CampoDecimal(tributo, 6),
                        NaturezaOperacaoNfse = CampoTexto(tributo, 7), SituacaoTributariaRm = CampoTexto(tributo, 8)
                    });
                    movimento.CodigosServico = LerColecao(r, codigo => new CodigoServico2203
                    {
                        SequenciaItem = Convert.ToInt32(codigo[0]), CodigoTributo = CampoTexto(codigo, 1),
                        OrigemMunicipio = CampoTexto(codigo, 2), Municipio = CampoTexto(codigo, 3),
                        CodigoMunicipal = CampoTexto(codigo, 4), CodigoFederal = CampoTexto(codigo, 5)
                    });
                    return movimento;
                }
            }
        }

        private static IReadOnlyList<T> LerColecao<T>(SqlDataReader leitor, Func<SqlDataReader, T> ler)
        {
            if (!leitor.NextResult())
                throw new InvalidOperationException("A leitura fiscal retornou dados incompletos.");
            var resultados = new List<T>();
            while (leitor.Read())
                resultados.Add(ler(leitor));
            return resultados.AsReadOnly();
        }

        private static string CampoTexto(SqlDataReader leitor, int indice) =>
            leitor.IsDBNull(indice) ? null : Convert.ToString(leitor[indice]).Trim();

        private static decimal? CampoDecimal(SqlDataReader leitor, int indice) =>
            leitor.IsDBNull(indice) ? (decimal?)null : Convert.ToDecimal(leitor[indice]);

        private static DateTime? CampoData(SqlDataReader leitor, int indice) =>
            leitor.IsDBNull(indice) ? (DateTime?)null : leitor.GetDateTime(indice);

        public void ListarPendencias(DataTable tabela, int coligada, int filial)
        {
            using (var connection = Abrir())
            using (var cmd = connection.CreateCommand())
            {
                var temControle = ControleDisponivel(connection);
                var situacao = temControle
                    ? "CASE WHEN t.SituacaoFiscal=6 THEN N'Verificação fiscal pendente' ELSE N'Aguardando validação fiscal' END"
                    : "N'Consulta · controle indisponível'";
                var vinculo = temControle
                    ? "LEFT JOIN dbo.GuaraNfseTransmissao t ON t.CodColigada=m.CODCOLIGADA AND t.IdMov=m.IDMOV"
                    : string.Empty;
                var filtro = temControle
                    ? @"AND (t.SituacaoFiscal IS NULL OR (t.SituacaoFiscal IN (1,6)
                           AND t.InicioEnvioUtc IS NULL AND t.ReservaAteUtc<=SYSUTCDATETIME()))"
                    : string.Empty;

                cmd.CommandText = $@"
SELECT CONVERT(int,m.CODCOLIGADA) AS CodColigada, m.IDMOV AS IdMov,
       CONVERT(int,m.CODFILIAL) AS CodFilial, m.CODTMV AS CodTmv,
       m.DATAMOVIMENTO AS DataMovimento, m.NUMEROMOV AS NumeroMovimento,
       c.NOME AS Tomador, m.VALORLIQUIDO AS ValorLiquido,
       {situacao} AS Situacao
FROM dbo.TMOV m
LEFT JOIN dbo.FCFO c ON c.CODCOLIGADA=m.CODCOLCFO AND c.CODCFO=m.CODCFO
{vinculo}
WHERE m.CODCOLIGADA=@coligada AND m.CODFILIAL=@filial
  AND m.CODTMV=@tipo AND m.DATAMOVIMENTO>=@inicio
  {filtro}
  AND NOT EXISTS (
      SELECT 1 FROM dbo.TNFEMUNICIPAL n
      WHERE n.CODCOLIGADA=m.CODCOLIGADA AND n.IDMOV=m.IDMOV
        AND (COALESCE(NULLIF(LTRIM(RTRIM(n.STATUS)), ''), '') NOT IN ('', 'R', 'I')
             OR COALESCE(NULLIF(LTRIM(RTRIM(n.NUMERONFSE)), ''), '0') <> '0'
             OR NULLIF(LTRIM(RTRIM(n.PROTOCOLO)), '') IS NOT NULL
             OR n.DATAAUTORIZACAO IS NOT NULL)
  )
ORDER BY m.DATAMOVIMENTO DESC, m.IDMOV DESC;";
                Parametro(cmd, "@coligada", SqlDbType.Int, coligada);
                Parametro(cmd, "@filial", SqlDbType.Int, filial);
                Parametro(cmd, "@tipo", SqlDbType.VarChar, Movimento2203.CodigoTipo, 10);
                Parametro(cmd, "@inicio", SqlDbType.Date, Movimento2203.InicioRecorte);
                tabela.Load(cmd.ExecuteReader());
            }
        }

        private static bool ControleDisponivel(SqlConnection connection)
        {
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = "SELECT OBJECT_ID(N'dbo.GuaraNfseTransmissao',N'U');";
                return cmd.ExecuteScalar() is int;
            }
        }

        private static Transmissao Ler(SqlConnection connection, MovimentoKey chave)
        {
            using (var cmd = Comando(connection, chave, @"
SELECT t.CodFilial,t.Emissor,t.EscopoFiscal,t.Identificador,t.SituacaoFiscal,t.SituacaoRm,
       t.Reserva,CONVERT(bit, IIF(t.ReservaAteUtc <= SYSUTCDATETIME(), 1, 0)),
       r.Tipo,r.XmlRetorno,r.Numero,r.CodigoVerificacao,r.Protocolo,r.StatusHttp,r.CodigoEmissor
FROM dbo.GuaraNfseTransmissao t
LEFT JOIN dbo.GuaraNfseRetorno r ON r.Id=t.RetornoFinal
WHERE t.CodColigada=@coligada AND t.IdMov=@movimento;"))
            using (var reader = cmd.ExecuteReader())
            {
                if (!reader.Read())
                    return null;
                return new Transmissao
                {
                    Fiscal = new MovimentoFiscal
                    {
                        CodFilial = reader.GetInt32(0),
                        Emissor = reader.GetString(1),
                        EscopoFiscal = reader.GetString(2),
                        IdentificadorFiscal = reader.GetString(3)
                    },
                    Estado = (SituacaoFiscal)reader.GetByte(4),
                    EstadoRm = (SituacaoRm)reader.GetByte(5),
                    Reserva = reader.GetGuid(6),
                    ReservaVencida = reader.GetBoolean(7),
                    Retorno = reader.IsDBNull(8) ? null : new RetornoFiscal
                    {
                        Tipo = (TipoRetorno)reader.GetByte(8),
                        Xml = reader.IsDBNull(9) ? null : (byte[])reader.GetValue(9),
                        Numero = Texto(reader, 10),
                        CodigoVerificacao = Texto(reader, 11),
                        Protocolo = Texto(reader, 12),
                        StatusHttp = Inteiro(reader, 13),
                        CodigoEmissor = Inteiro(reader, 14)
                    }
                };
            }
        }

        public bool Reservar(MovimentoKey chave, MovimentoFiscal fiscal, string usuario, Guid reserva)
        {
            using (var connection = Abrir())
            using (var cmd = Comando(connection, chave, @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @reservada bit = 0;

UPDATE dbo.GuaraNfseTransmissao WITH (UPDLOCK, HOLDLOCK)
SET Reserva=@reserva, ReservaAteUtc=DATEADD(minute, 5, SYSUTCDATETIME()),
    Usuario=@usuario, SituacaoFiscal=1
WHERE CodColigada=@coligada AND IdMov=@movimento
  AND SituacaoFiscal IN (1,6) AND InicioEnvioUtc IS NULL
  AND ReservaAteUtc <= SYSUTCDATETIME()
  AND CodFilial=@filial AND Emissor=@emissor AND EscopoFiscal=@escopo AND Identificador=@identificador;

IF @@ROWCOUNT = 1 SET @reservada = 1;
ELSE IF NOT EXISTS (SELECT 1 FROM dbo.GuaraNfseTransmissao WITH (UPDLOCK,HOLDLOCK)
                    WHERE CodColigada=@coligada AND IdMov=@movimento)
BEGIN
    INSERT dbo.GuaraNfseTransmissao
        (CodColigada,IdMov,CodFilial,Emissor,EscopoFiscal,Identificador,SituacaoFiscal,Reserva,ReservaAteUtc,Usuario)
    VALUES
        (@coligada,@movimento,@filial,@emissor,@escopo,@identificador,1,@reserva,
         DATEADD(minute,5,SYSUTCDATETIME()),@usuario);
    SET @reservada = 1;
END;
COMMIT TRANSACTION;
SELECT @reservada;"))
            {
                Parametro(cmd, "@reserva", SqlDbType.UniqueIdentifier, reserva);
                Parametro(cmd, "@usuario", SqlDbType.NVarChar, usuario, 128);
                Parametro(cmd, "@filial", SqlDbType.Int, fiscal.CodFilial);
                Parametro(cmd, "@emissor", SqlDbType.NVarChar, fiscal.Emissor, 40);
                Parametro(cmd, "@escopo", SqlDbType.NVarChar, fiscal.EscopoFiscal, 80);
                Parametro(cmd, "@identificador", SqlDbType.NVarChar, fiscal.IdentificadorFiscal, 128);
                return (bool)cmd.ExecuteScalar();
            }
        }

        public bool Iniciar(MovimentoKey chave, Guid reserva, byte[] xml)
        {
            using (var connection = Abrir())
            using (var cmd = Comando(connection, chave, @"
UPDATE dbo.GuaraNfseTransmissao
SET XmlEnvio=@xml, InicioEnvioUtc=SYSUTCDATETIME(), SituacaoFiscal=2,
    ReservaAteUtc=DATEADD(minute, 5, SYSUTCDATETIME())
WHERE CodColigada=@coligada AND IdMov=@movimento
  AND Reserva=@reserva AND SituacaoFiscal=1 AND ReservaAteUtc > SYSUTCDATETIME();
SELECT @@ROWCOUNT;"))
            {
                Parametro(cmd, "@reserva", SqlDbType.UniqueIdentifier, reserva);
                Parametro(cmd, "@xml", SqlDbType.VarBinary, xml, -1);
                return (int)cmd.ExecuteScalar() == 1;
            }
        }

        public bool GravarRetorno(MovimentoKey chave, Guid reserva, RetornoFiscal retorno, string origem,
            SituacaoFiscal estado)
        {
            using (var connection = Abrir())
            using (var cmd = Comando(connection, chave, @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @atual tinyint;
SELECT @atual=SituacaoFiscal FROM dbo.GuaraNfseTransmissao WITH (UPDLOCK,HOLDLOCK)
WHERE CodColigada=@coligada AND IdMov=@movimento AND Reserva=@reserva
  AND ((@origem=N'verificacao' AND SituacaoFiscal=1 AND ReservaAteUtc > SYSUTCDATETIME())
       OR (@origem=N'envio' AND InicioEnvioUtc IS NOT NULL)
       OR (@origem=N'consulta' AND SituacaoFiscal IN (2,3)
           AND (SituacaoFiscal=3 OR ReservaAteUtc <= SYSUTCDATETIME())));

DECLARE @gravado bit = 0;
IF @atual IS NOT NULL
BEGIN
    INSERT dbo.GuaraNfseRetorno
        (CodColigada,IdMov,Reserva,Origem,Tipo,XmlRetorno,Numero,CodigoVerificacao,Protocolo,StatusHttp,CodigoEmissor)
    VALUES (@coligada,@movimento,@reserva,@origem,@tipo,@xml,@numero,@codigo,@protocolo,@http,@codigoEmissor);

    IF @atual IN (1,2,3)
    BEGIN
        UPDATE dbo.GuaraNfseTransmissao
        SET SituacaoFiscal=@estado,
            SituacaoRm=CASE WHEN @estado=4 THEN 1 ELSE SituacaoRm END,
            RetornoFinal=CASE WHEN @estado IN (4,5) THEN CONVERT(bigint,SCOPE_IDENTITY()) ELSE RetornoFinal END,
            ReservaAteUtc=CASE WHEN @estado=6 THEN SYSUTCDATETIME() ELSE ReservaAteUtc END
        WHERE CodColigada=@coligada AND IdMov=@movimento;
        SET @gravado = 1;
    END;
END;
COMMIT TRANSACTION;
SELECT @gravado;"))
            {
                Parametro(cmd, "@reserva", SqlDbType.UniqueIdentifier, reserva);
                Parametro(cmd, "@origem", SqlDbType.NVarChar, origem, 20);
                Parametro(cmd, "@tipo", SqlDbType.TinyInt, (byte)retorno.Tipo);
                Parametro(cmd, "@estado", SqlDbType.TinyInt, (byte)estado);
                Parametro(cmd, "@xml", SqlDbType.VarBinary, retorno.Xml, -1);
                Parametro(cmd, "@numero", SqlDbType.NVarChar, retorno.Numero, 60);
                Parametro(cmd, "@codigo", SqlDbType.NVarChar, retorno.CodigoVerificacao, 100);
                Parametro(cmd, "@protocolo", SqlDbType.NVarChar, retorno.Protocolo, 100);
                Parametro(cmd, "@http", SqlDbType.Int, retorno.StatusHttp);
                Parametro(cmd, "@codigoEmissor", SqlDbType.Int, retorno.CodigoEmissor);
                return (bool)cmd.ExecuteScalar();
            }
        }

        public bool AtualizarRm(MovimentoKey chave, Action<RetornoFiscal> aplicar)
        {
            using (var connection = Abrir())
            {
                var recurso = $"GuaraNfse:Rm:{chave.CodColigada}:{chave.IdMov}";
                if (BloquearAtualizacao(connection, chave, recurso) < 0)
                    return false;

                try
                {
                    var atual = Ler(connection, chave);
                    if (atual?.Estado != SituacaoFiscal.Autorizada)
                        return false;
                    if (atual.EstadoRm == SituacaoRm.Atualizada)
                        return true;

                    var retorno = atual.Retorno;
                    if (retorno == null || string.IsNullOrWhiteSpace(retorno.Numero) ||
                        string.IsNullOrWhiteSpace(retorno.CodigoVerificacao))
                        return false;

                    try
                    {
                        var situacao = ConsultarRetornoNativo(connection, chave, retorno);
                        if (situacao == VinculoFiscalRm.SemAutorizacao)
                        {
                            aplicar(retorno);
                            situacao = ConsultarRetornoNativo(connection, chave, retorno);
                        }

                        if (situacao != VinculoFiscalRm.Confirmado)
                        {
                            Trace.TraceWarning("GuaraNfse retorno_rm_nao_confirmado coligada={0} movimento={1} situacao={2}",
                                chave.CodColigada, chave.IdMov, situacao);
                            MarcarAtualizacao(connection, chave, SituacaoRm.Pendente, true);
                            return false;
                        }
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceWarning("GuaraNfse falha_atualizacao_rm coligada={0} movimento={1} erro={2}",
                            chave.CodColigada, chave.IdMov, ex.GetType().Name);
                        MarcarAtualizacao(connection, chave, SituacaoRm.Pendente, true);
                        return false;
                    }

                    MarcarAtualizacao(connection, chave, SituacaoRm.Atualizada, false);
                    return true;
                }
                finally
                {
                    using (var cmd = Comando(connection, chave,
                        "EXEC sys.sp_releaseapplock @Resource=@recurso,@LockOwner='Session';"))
                    {
                        Parametro(cmd, "@recurso", SqlDbType.NVarChar, recurso, 255);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        private enum VinculoFiscalRm { SemAutorizacao, Confirmado, Divergente }

        private static VinculoFiscalRm ConsultarRetornoNativo(SqlConnection connection, MovimentoKey chave,
            RetornoFiscal retorno)
        {
            using (var cmd = Comando(connection, chave, @"
SELECT STATUS, NUMERONFSE, PROTOCOLO, DATAAUTORIZACAO
FROM dbo.TNFEMUNICIPAL
WHERE CODCOLIGADA=@coligada AND IDMOV=@movimento;"))
            using (var reader = cmd.ExecuteReader())
            {
                if (!reader.Read())
                    return VinculoFiscalRm.SemAutorizacao;

                var status = Texto(reader, 0)?.Trim();
                var numero = Texto(reader, 1)?.Trim();
                var verificacao = Texto(reader, 2)?.Trim();
                var temData = !reader.IsDBNull(3);
                if (reader.Read())
                    return VinculoFiscalRm.Divergente;

                if (status == "A" && numero == retorno.Numero.Trim() &&
                    verificacao == retorno.CodigoVerificacao.Trim())
                    return VinculoFiscalRm.Confirmado;

                var statusSemEnvio = string.IsNullOrEmpty(status) || status == "R" || status == "I";
                var temNumero = !string.IsNullOrEmpty(numero) && numero.TrimStart('0').Length != 0;
                return statusSemEnvio && !temNumero && string.IsNullOrEmpty(verificacao) && !temData
                    ? VinculoFiscalRm.SemAutorizacao
                    : VinculoFiscalRm.Divergente;
            }
        }

        private static int BloquearAtualizacao(SqlConnection connection, MovimentoKey chave, string recurso)
        {
            using (var cmd = Comando(connection, chave, @"
DECLARE @resultado int;
EXEC @resultado=sys.sp_getapplock @Resource=@recurso,@LockMode='Exclusive',
    @LockOwner='Session',@LockTimeout=0;
SELECT @resultado;"))
            {
                Parametro(cmd, "@recurso", SqlDbType.NVarChar, recurso, 255);
                return (int)cmd.ExecuteScalar();
            }
        }

        private static void MarcarAtualizacao(SqlConnection connection, MovimentoKey chave, SituacaoRm estado, bool falha)
        {
            using (var cmd = Comando(connection, chave, @"
UPDATE dbo.GuaraNfseTransmissao SET SituacaoRm=@rm,FalhaRm=@falha,UltimaAtualizacaoRmUtc=SYSUTCDATETIME()
WHERE CodColigada=@coligada AND IdMov=@movimento AND SituacaoFiscal=4 AND SituacaoRm=1;"))
            {
                Parametro(cmd, "@rm", SqlDbType.TinyInt, (byte)estado);
                Parametro(cmd, "@falha", SqlDbType.Bit, falha);
                cmd.ExecuteNonQuery();
            }
        }

        private SqlConnection Abrir()
        {
            var connection = new SqlConnection(connectionString);
            try
            {
                connection.Open();
                return connection;
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }

        private static SqlCommand Comando(SqlConnection connection, MovimentoKey chave, string sql)
        {
            var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            Parametro(cmd, "@coligada", SqlDbType.Int, chave.CodColigada);
            Parametro(cmd, "@movimento", SqlDbType.Int, chave.IdMov);
            return cmd;
        }

        private static void Parametro(SqlCommand cmd, string nome, SqlDbType tipo, object valor, int tamanho = 0)
        {
            var parametro = tamanho == 0 ? cmd.Parameters.Add(nome, tipo) : cmd.Parameters.Add(nome, tipo, tamanho);
            parametro.Value = valor ?? DBNull.Value;
        }

        private static string Texto(SqlDataReader reader, int indice) =>
            reader.IsDBNull(indice) ? null : reader.GetString(indice);

        private static int? Inteiro(SqlDataReader reader, int indice) =>
            reader.IsDBNull(indice) ? (int?)null : reader.GetInt32(indice);
    }
}
