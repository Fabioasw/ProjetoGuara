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

        public Movimento2203 LerMovimento2203(MovimentoKey chave, int filial)
        {
            using (var connection = Abrir())
            using (var cmd = Comando(connection, chave, LeituraMovimento2203.Consultas))
            {
                Parametro(cmd, "@filial", SqlDbType.Int, filial);
                Parametro(cmd, "@tipo", SqlDbType.VarChar, Movimento2203.CodigoTipo, 10);
                Parametro(cmd, "@inicio", SqlDbType.Date, Movimento2203.InicioRecorte);
                using (var leitor = cmd.ExecuteReader())
                    return LeituraMovimento2203.Mapear(leitor, chave, filial);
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
