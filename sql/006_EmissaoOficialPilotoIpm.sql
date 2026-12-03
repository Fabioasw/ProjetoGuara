-- O perfil oficial é liberado separadamente, após confirmação fiscal e verificação no portal.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.ZDEVNFSECONFIGTESTE', N'OficialLiberada') IS NULL
    ALTER TABLE dbo.ZDEVNFSECONFIGTESTE ADD
        OficialLiberada bit NOT NULL CONSTRAINT DF_ZDEVNFSECONFIGTESTE_Oficial DEFAULT (0),
        OperadorOficial nvarchar(128) NULL,
        PerfilOficialXml xml NULL;

IF COL_LENGTH(N'dbo.ZDEVTNFEMUNICIPAL', N'ModoOficial') IS NULL
    ALTER TABLE dbo.ZDEVTNFEMUNICIPAL ADD
        ModoOficial bit NOT NULL CONSTRAINT DF_ZDEVTNFEMUNICIPAL_ModoOficial DEFAULT (0),
        XmlConsulta varbinary(max) NULL,
        ConsultaUtc datetime2(3) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
    WHERE object_id=OBJECT_ID(N'dbo.ZDEVTNFEMUNICIPAL') AND name=N'UX_ZDEVTNFEMUNICIPAL_Oficial')
    EXEC(N'CREATE UNIQUE INDEX UX_ZDEVTNFEMUNICIPAL_Oficial
           ON dbo.ZDEVTNFEMUNICIPAL (CodColigada, CodFilial, IdMov) WHERE ModoOficial=1;');

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
    WHERE parent_object_id=OBJECT_ID(N'dbo.ZDEVNFSECONFIGTESTE') AND name=N'CK_ZDEVNFSECONFIGTESTE_Oficial')
    EXEC(N'ALTER TABLE dbo.ZDEVNFSECONFIGTESTE ADD CONSTRAINT CK_ZDEVNFSECONFIGTESTE_Oficial
           CHECK (OficialLiberada=0 OR (PerfilOficialXml IS NOT NULL AND OperadorOficial IS NOT NULL
                  AND LEN(OperadorOficial)>0 AND OperadorOficial<>N''*''));');

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
    WHERE parent_object_id=OBJECT_ID(N'dbo.ZDEVTNFEMUNICIPAL') AND name=N'CK_ZDEVTNFEMUNICIPAL_ModoResultado')
BEGIN
    ALTER TABLE dbo.ZDEVTNFEMUNICIPAL DROP CONSTRAINT CK_ZDEVTNFEMUNICIPAL_Resultado;
    EXEC(N'ALTER TABLE dbo.ZDEVTNFEMUNICIPAL ADD CONSTRAINT CK_ZDEVTNFEMUNICIPAL_ModoResultado CHECK (
       (Resultado=''EnvioIniciado'' AND FimUtc IS NULL)
       OR (FimUtc IS NOT NULL AND (Resultado IN (''Rejeitada'',''Inconclusivo'',''FalhaComunicacao'')
          OR (Resultado=''TesteValido'' AND ModoOficial=0)
          OR (Resultado=''Autorizada'' AND ModoOficial=1 AND ConsultaUtc IS NOT NULL AND XmlConsulta IS NOT NULL))));');
END;

COMMIT TRANSACTION;
