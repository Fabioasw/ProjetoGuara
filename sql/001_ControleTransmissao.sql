-- Aplicar somente em ambiente autorizado, após revisão e aprovação.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.GuaraNfseTransmissao (
    CodColigada int NOT NULL,
    IdMov int NOT NULL,
    CodFilial int NOT NULL,
    Emissor nvarchar(40) NOT NULL,
    EscopoFiscal nvarchar(80) NOT NULL,
    Identificador nvarchar(128) NOT NULL,
    SituacaoFiscal tinyint NOT NULL,
    SituacaoRm tinyint NOT NULL CONSTRAINT DF_GuaraNfse_SituacaoRm DEFAULT (0),
    Reserva uniqueidentifier NOT NULL,
    ReservaAteUtc datetime2(3) NOT NULL,
    Usuario nvarchar(128) NOT NULL,
    XmlEnvio varbinary(max) NULL,
    InicioEnvioUtc datetime2(3) NULL,
    RetornoFinal bigint NULL,
    FalhaRm bit NOT NULL CONSTRAINT DF_GuaraNfse_FalhaRm DEFAULT (0),
    UltimaAtualizacaoRmUtc datetime2(3) NULL,
    CONSTRAINT PK_GuaraNfse PRIMARY KEY (CodColigada, IdMov),
    CONSTRAINT UQ_GuaraNfse_Identificador UNIQUE (Emissor, EscopoFiscal, Identificador),
    CONSTRAINT CK_GuaraNfse_Situacao CHECK (SituacaoFiscal BETWEEN 1 AND 6 AND SituacaoRm BETWEEN 0 AND 2),
    CONSTRAINT CK_GuaraNfse_Xml CHECK (InicioEnvioUtc IS NULL OR XmlEnvio IS NOT NULL)
);

CREATE TABLE dbo.GuaraNfseRetorno (
    Id bigint IDENTITY NOT NULL CONSTRAINT PK_GuaraNfseRetorno PRIMARY KEY,
    CodColigada int NOT NULL,
    IdMov int NOT NULL,
    Reserva uniqueidentifier NOT NULL,
    RecebidoUtc datetime2(3) NOT NULL CONSTRAINT DF_GuaraNfseRetorno_Utc DEFAULT (SYSUTCDATETIME()),
    Origem nvarchar(20) NOT NULL,
    Tipo tinyint NOT NULL,
    StatusHttp int NULL,
    CodigoEmissor int NULL,
    XmlRetorno varbinary(max) NULL,
    Numero nvarchar(60) NULL,
    CodigoVerificacao nvarchar(100) NULL,
    Protocolo nvarchar(100) NULL,
    CONSTRAINT FK_GuaraNfseRetorno_Transmissao FOREIGN KEY (CodColigada, IdMov)
        REFERENCES dbo.GuaraNfseTransmissao (CodColigada, IdMov)
);

CREATE INDEX IX_GuaraNfseRetorno_Movimento ON dbo.GuaraNfseRetorno(CodColigada, IdMov, Id);

COMMIT TRANSACTION;
