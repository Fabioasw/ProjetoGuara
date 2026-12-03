-- A chave mestra do banco deve estar disponível para a conta do SQL Server.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF CERT_ID(N'ZDEVNFSEIPMTeste') IS NULL
    CREATE CERTIFICATE ZDEVNFSEIPMTeste WITH SUBJECT = N'Credencial de teste IPM do conector Guarapuava';

IF OBJECT_ID(N'dbo.ZDEVNFSECONFIGTESTE', N'U') IS NULL
    CREATE TABLE dbo.ZDEVNFSECONFIGTESTE (
        CodColigada int NOT NULL,
        CodFilial int NOT NULL,
        IdMov int NOT NULL,
        OperadorRm nvarchar(128) NOT NULL,
        UrlIpm nvarchar(512) NOT NULL,
        UsuarioIpm varchar(14) NOT NULL,
        SenhaIpm varbinary(512) NOT NULL,
        PerfilXml xml NOT NULL,
        Ativa bit NOT NULL,
        RECCREATEDBY nvarchar(128) NOT NULL,
        RECCREATEDON datetime NOT NULL,
        RECMODIFIEDBY nvarchar(128) NOT NULL,
        RECMODIFIEDON datetime NOT NULL,
        CONSTRAINT PK_ZDEVNFSECONFIGTESTE PRIMARY KEY (CodColigada, CodFilial, IdMov)
    );

COMMIT TRANSACTION;
