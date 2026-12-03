SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.ZDEVTNFEMUNICIPAL', N'VinculadoRmUtc') IS NULL
    ALTER TABLE dbo.ZDEVTNFEMUNICIPAL ADD
        VinculadoRmUtc datetime2(3) NULL,
        XmlRmAnterior varbinary(max) NULL,
        StatusRmAnterior varchar(1) NULL,
        NumeroRmAnterior varchar(20) NULL,
        ProtocoloRmAnterior varchar(100) NULL,
        AutorizacaoRmAnterior datetime NULL;

COMMIT TRANSACTION;
GO

CREATE OR ALTER PROCEDURE dbo.ZDEVNFSEVINCULARM
    @coligada smallint,
    @filial smallint,
    @movimento int,
    @usuario varchar(20)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @@TRANCOUNT <> 0 THROW 50030, N'Execute a vinculação em sua própria transação.', 1;
    BEGIN TRANSACTION;

    DECLARE @id bigint, @envio xml, @retorno xml, @consulta xml, @vinculado datetime2(3);
    SELECT @id=a.Id, @envio=TRY_CONVERT(xml,a.XmlEnvio), @retorno=TRY_CONVERT(xml,a.XmlRetorno),
           @consulta=TRY_CONVERT(xml,a.XmlConsulta), @vinculado=a.VinculadoRmUtc
    FROM dbo.ZDEVTNFEMUNICIPAL a WITH (UPDLOCK,HOLDLOCK)
    JOIN dbo.ZDEVNFSECONFIGTESTE p
      ON p.CodColigada=a.CodColigada AND p.CodFilial=a.CodFilial AND p.IdMov=a.IdMov
    WHERE a.CodColigada=@coligada AND a.CodFilial=@filial AND a.IdMov=@movimento
      AND a.ModoOficial=1 AND a.Resultado='Autorizada' AND p.OperadorOficial=@usuario;
    IF @id IS NULL OR @envio IS NULL OR @retorno IS NULL OR @consulta IS NULL
        THROW 50031, N'Não foi encontrada autorização oficial confirmada para a vinculação.', 1;

    DECLARE @numero varchar(20)=@consulta.value('(/nfse/nf/numero_nfse/text())[1]','varchar(20)'),
            @codigo varchar(100)=@consulta.value('(/nfse/nf/cod_verificador_autenticidade/text())[1]','varchar(100)'),
            @dia date=TRY_CONVERT(date,@consulta.value('(/nfse/nf/data_nfse/text())[1]','varchar(10)'),103),
            @hora time(0)=TRY_CONVERT(time(0),@consulta.value('(/nfse/nf/hora_nfse/text())[1]','varchar(8)')),
            @prestador varchar(18)=@consulta.value('(/nfse/prestador/cpfcnpj/text())[1]','varchar(18)'),
            @tomador varchar(18)=@consulta.value('(/nfse/tomador/cpfcnpj/text())[1]','varchar(18)'),
            @totalEnvio money=TRY_PARSE(@envio.value('(/nfse/nf/valor_total/text())[1]','nvarchar(30)') AS money USING 'pt-BR'),
            @totalConsulta money=TRY_PARSE(@consulta.value('(/nfse/nf/valor_total/text())[1]','nvarchar(30)') AS money USING 'pt-BR');

    IF NULLIF(@numero,'') IS NULL OR NULLIF(@codigo,'') IS NULL OR @dia IS NULL OR @hora IS NULL
       OR @envio.exist('/nfse/nfse_teste')=1
       OR @consulta.exist('/nfse/nf[situacao_codigo_nfse="1"]')<>1
       OR @consulta.exist('/nfse/itens/lista')<>1
       OR @retorno.exist('/retorno[situacao_codigo_nfse="1"]')<>1
       OR ISNULL(@retorno.value('(/retorno/numero_nfse/text())[1]','varchar(20)'),'')<>@numero
       OR ISNULL(@retorno.value('(/retorno/cod_verificador_autenticidade/text())[1]','varchar(100)'),'')<>@codigo
       OR NULLIF(@prestador,'') IS NULL OR NULLIF(@tomador,'') IS NULL
       OR ISNULL(@envio.value('(/nfse/prestador/cpfcnpj/text())[1]','varchar(18)'),'')<>@prestador
       OR ISNULL(@envio.value('(/nfse/tomador/cpfcnpj/text())[1]','varchar(18)'),'')<>@tomador
       OR @totalEnvio IS NULL OR @totalConsulta IS NULL OR @totalEnvio<>@totalConsulta
        THROW 50032, N'O XML autorizado não corresponde ao envio registrado.', 1;

    DECLARE @xmlRm varchar(max)=CONVERT(varchar(max),@consulta),
            @dataAutorizacao datetime=DATEADD(second,DATEDIFF(second,CAST('00:00:00' AS time),@hora),CAST(@dia AS datetime)),
            @agora datetime=GETDATE();
    IF TRY_CONVERT(xml,@xmlRm) IS NULL OR
       CONVERT(nvarchar(max),@consulta) COLLATE Latin1_General_100_BIN2 <>
       CONVERT(nvarchar(max),TRY_CONVERT(xml,@xmlRm)) COLLATE Latin1_General_100_BIN2
        THROW 50033, N'O XML perderia caracteres na coluna do RM.', 1;

    IF @vinculado IS NOT NULL
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM dbo.TNFEMUNICIPAL
            WHERE CODCOLIGADA=@coligada AND IDMOV=@movimento AND STATUS='A'
              AND NUMERONFSE=@numero AND PROTOCOLO=@codigo AND DATAAUTORIZACAO=@dataAutorizacao
              AND CONVERT(varbinary(max),CONVERT(varchar(max),XMLNFE))=CONVERT(varbinary(max),@xmlRm))
            THROW 50034, N'O registro fiscal do RM mudou depois da vinculação. Confira a divergência.', 1;
        COMMIT TRANSACTION;
        RETURN;
    END;

    UPDATE a
    SET a.XmlRmAnterior=CONVERT(varbinary(max),CONVERT(varchar(max),n.XMLNFE)), a.StatusRmAnterior=n.STATUS,
        a.NumeroRmAnterior=n.NUMERONFSE, a.ProtocoloRmAnterior=n.PROTOCOLO,
        a.AutorizacaoRmAnterior=n.DATAAUTORIZACAO, a.VinculadoRmUtc=SYSUTCDATETIME(),
        a.RECMODIFIEDBY=@usuario,a.RECMODIFIEDON=@agora
    FROM dbo.ZDEVTNFEMUNICIPAL a
    JOIN dbo.TNFEMUNICIPAL n WITH (UPDLOCK,HOLDLOCK) ON n.CODCOLIGADA=a.CodColigada AND n.IDMOV=a.IdMov
    JOIN dbo.TMOV m ON m.CODCOLIGADA=n.CODCOLIGADA AND m.IDMOV=n.IDMOV
    WHERE a.Id=@id AND m.CODFILIAL=@filial AND m.CODTMV='2.2.03' AND m.VALORLIQUIDO=@totalConsulta
      AND n.STATUS='R' AND NULLIF(LTRIM(RTRIM(n.NUMERONFSE)),'') IS NULL
      AND NULLIF(LTRIM(RTRIM(n.PROTOCOLO)),'') IS NULL;
    IF @@ROWCOUNT<>1 THROW 50035, N'O registro fiscal do movimento não está elegível para vinculação.', 1;

    UPDATE dbo.TNFEMUNICIPAL
    SET STATUS='A',NUMERONFSE=@numero,PROTOCOLO=@codigo,DATAAUTORIZACAO=@dataAutorizacao,
        XMLNFE=@xmlRm,RECMODIFIEDBY=@usuario,RECMODIFIEDON=@agora
    WHERE CODCOLIGADA=@coligada AND IDMOV=@movimento AND STATUS='R';
    IF @@ROWCOUNT<>1 THROW 50036, N'A atualização do registro municipal falhou.', 1;

    DECLARE @sequencia table(Id int);
    UPDATE dbo.GAUTOINC
    SET VALAUTOINC=VALAUTOINC+1,RECMODIFIEDBY=@usuario,RECMODIFIEDON=@agora
    OUTPUT inserted.VALAUTOINC INTO @sequencia
    WHERE CODCOLIGADA=@coligada AND CODSISTEMA='D' AND CODAUTOINC='IDHISTORICONFSE';
    IF @@ROWCOUNT<>1 THROW 50037, N'Contador do histórico municipal não encontrado.', 1;

    INSERT dbo.TNFEMUNICIPALHIST (
        CODCOLIGADA,IDMOV,IDHISTORICONFSE,STATUS,PROTOCOLO,DATASTATUS,CODUSUARIO,OBSERVACAO,
        RECCREATEDBY,RECCREATEDON,RECMODIFIEDBY,RECMODIFIEDON)
    SELECT @coligada,@movimento,Id,'A',@codigo,@agora,@usuario,
           'NFS-e '+@numero+' autorizada na IPM e vinculada pelo conector Guarapuava.',
           @usuario,@agora,@usuario,@agora
    FROM @sequencia;
    IF @@ROWCOUNT<>1 THROW 50038, N'O histórico da vinculação não foi gravado.', 1;

    COMMIT TRANSACTION;
END;
