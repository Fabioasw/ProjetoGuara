-- Consulta de auditoria. Informe a chave no início do script.
SET NOCOUNT ON;
DECLARE @CodColigada int = NULL;
DECLARE @IdMov int = NULL;

IF DB_NAME() <> N'Corpore_Week' OR COALESCE(CONVERT(sysname, SERVERPROPERTY('InstanceName')), N'') <> N'csc'
    THROW 50002, 'Conexão fora de Corpore_Week na instância csc.', 1;

IF COALESCE(@CodColigada, 0) <= 0 OR COALESCE(@IdMov, 0) <= 0
    THROW 50004, 'Preencha a coligada e o ID do movimento.', 1;

SELECT CodColigada, IdMov, CodFilial, Emissor, SituacaoFiscal, SituacaoRm, Reserva,
       ReservaAteUtc, InicioEnvioUtc, DATALENGTH(XmlEnvio) AS BytesXmlEnvio,
       FalhaRm, UltimaAtualizacaoRmUtc, RetornoFinal
FROM dbo.GuaraNfseTransmissao
WHERE CodColigada = @CodColigada AND IdMov = @IdMov;

SELECT Id, Reserva, RecebidoUtc, Origem, Tipo, StatusHttp, CodigoEmissor, DATALENGTH(XmlRetorno) AS BytesXmlRetorno
FROM dbo.GuaraNfseRetorno
WHERE CodColigada = @CodColigada AND IdMov = @IdMov
ORDER BY Id;
