-- Aplicar no banco do RM selecionado para o teste do conector.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.ZDEVTNFEMUNICIPAL', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZDEVTNFEMUNICIPAL (
        Id bigint IDENTITY NOT NULL CONSTRAINT PK_ZDEVTNFEMUNICIPAL PRIMARY KEY,
        CodColigada int NOT NULL,
        CodFilial int NOT NULL,
        IdMov int NOT NULL,
        Identificador nvarchar(80) NOT NULL CONSTRAINT UQ_ZDEVTNFEMUNICIPAL_Identificador UNIQUE,
        Usuario nvarchar(128) NOT NULL,
        InicioUtc datetime2(3) NOT NULL CONSTRAINT DF_ZDEVTNFEMUNICIPAL_Inicio DEFAULT (SYSUTCDATETIME()),
        FimUtc datetime2(3) NULL,
        XmlEnvio varbinary(max) NOT NULL,
        XmlRetorno varbinary(max) NULL,
        Resultado varchar(24) NOT NULL,
        StatusHttp int NULL,
        CodigoIpm int NULL,
        RECCREATEDBY nvarchar(128) NOT NULL,
        RECCREATEDON datetime NOT NULL,
        RECMODIFIEDBY nvarchar(128) NOT NULL,
        RECMODIFIEDON datetime NOT NULL,
        CONSTRAINT CK_ZDEVTNFEMUNICIPAL_Resultado CHECK
            ((Resultado = 'EnvioIniciado' AND FimUtc IS NULL) OR
             (Resultado IN ('TesteValido','Rejeitada','Inconclusivo','FalhaComunicacao') AND FimUtc IS NOT NULL))
    );

    CREATE INDEX IX_ZDEVTNFEMUNICIPAL_Movimento
        ON dbo.ZDEVTNFEMUNICIPAL (CodColigada, CodFilial, IdMov, Id DESC);
END;

COMMIT TRANSACTION;
