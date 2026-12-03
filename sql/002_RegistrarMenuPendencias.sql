-- Preparação local. O modo padrão apenas consulta o cadastro da ação.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Aplicar bit = 0;
DECLARE @IdAction varchar(200) = 'RM.Cst.NfseGuarapuava.Form.CstNfsePendenciasAction';
DECLARE @UsuarioAuditoria varchar(100) = 'mestre';
DECLARE @IdInserido varchar(50) = NULL;

IF DB_NAME() <> N'Corpore_Week' OR COALESCE(CONVERT(sysname, SERVERPROPERTY('InstanceName')), N'') <> N'csc'
    THROW 50002, 'Conexão fora de Corpore_Week na instância csc.', 1;

IF OBJECT_ID(N'dbo.GCSTINSTACTION', N'U') IS NULL
    THROW 50003, 'Cadastro de ações customizadas do RM não localizado.', 1;

IF @Aplicar = 1
BEGIN
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM dbo.GCSTINSTACTION WITH (UPDLOCK, HOLDLOCK) WHERE IDACTION = @IdAction)
    BEGIN
        SET @IdInserido = CONVERT(varchar(50), NEWID());
        INSERT dbo.GCSTINSTACTION
            (ID, IDACTION, ACTIVE, TIPOACTION, SECURITYKEY, RECCREATEDBY, RECCREATEDON, RECMODIFIEDBY, RECMODIFIEDON)
        VALUES
            (@IdInserido, @IdAction, 1, 0, '', @UsuarioAuditoria, GETDATE(), @UsuarioAuditoria, GETDATE());
    END;
    COMMIT TRANSACTION;

    IF @IdInserido IS NOT NULL
        PRINT 'Registro inserido. ID: ' + @IdInserido;
    ELSE
        PRINT 'Registro ja existente. Cadastro preservado.';
END;
ELSE
    PRINT 'Modo de consulta. Nenhum registro sera alterado.';

SELECT ID, IDACTION, ACTIVE, TIPOACTION, SECURITYKEY
FROM dbo.GCSTINSTACTION
WHERE IDACTION = @IdAction;
