-- Executar somente por uma conexão que valide o certificado do servidor.
IF DB_NAME() <> N'Corpore_Week' OR COALESCE(CONVERT(sysname, SERVERPROPERTY('InstanceName')), N'') <> N'csc'
    THROW 50001, 'Conexão fora de Corpore_Week na instância csc.', 1;

DECLARE @Inicio date = DATEFROMPARTS(2026, 1, 11);
DECLARE @Tipo varchar(10) = '2.2.03';

SELECT COUNT_BIG(*) AS Quantidade, MIN(DATAMOVIMENTO) AS PrimeiroMovimento,
       MAX(DATAMOVIMENTO) AS UltimoMovimento
FROM dbo.TMOV
WHERE CODTMV = @Tipo AND DATAMOVIMENTO >= @Inicio;

SELECT TOP (20) CODCOLIGADA, IDMOV, CODFILIAL, CODTMV, DATAMOVIMENTO
FROM dbo.TMOV
WHERE CODTMV = @Tipo AND DATAMOVIMENTO >= @Inicio
ORDER BY DATAMOVIMENTO DESC, CODCOLIGADA, IDMOV DESC;
