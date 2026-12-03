# Movimento 2.2.03 e retorno de NFS-e no TOTVS RM

O recorte usa `TMOV.CODTMV='2.2.03'` e `TMOV.DATAMOVIMENTO >= 11/01/2026`. A identidade do movimento é `CODCOLIGADA + IDMOV`. O mapeamento abaixo foi confrontado com o projeto XML e com as DLLs locais TOTVS 12.1.2606. A consulta `sql/MapearMovimento2203.sql` permite confirmar os valores efetivos de um movimento na Corpore_Week quando a leitura for liberada.

## Dados do movimento para o XML IPM

| Dados | Origem confirmada no RM | Regra para o 2.2.03 |
|---|---|---|
| Filial e prestador | `TMOV.CODFILIAL` → `GFILIAL` por `CODCOLIGADA + CODFILIAL`, com `CGC`, `INSCMUN`, `CODMUNICIPIO` e `ESTADO`. | `prestador/cpfcnpj` vem da filial. Resolver a codificação municipal exigida pela tag `prestador/cidade`. A inscrição municipal e o cadastro econômico da IPM precisam ser conferidos separadamente. |
| Tomador | `TMOV.CODCOLCFO + CODCFO` → `FCFO.CODCOLIGADA + CODCFO`. `FCFO` oferece `CGCCFO`, `PESSOAFISOUJUR`, `NOME`, endereço e `CODMUNICIPIO + CODETD`. A rotina nativa também considera o tipo de destinatário de `TTMV`. | Para o tipo parametrizado com destinatário Cliente/Fornecedor, preencher `tomador` a partir desse vínculo e validar a codificação municipal. Confirmar a parametrização do 2.2.03. |
| Referência e datas | `TMOV.NUMEROMOV`, `SERIE`, `DATAEMISSAO`, `DATAMOVIMENTO` e `DATASAIDA`. | `DATAMOVIMENTO` é o corte da fila. Confirmar a origem de `nf/data_fato_gerador`. Usar `rps` somente se a filial emitir RPS e se número, série e data estiverem comprovados. O número do 2.2.03 por si só é uma referência interna. |
| Serviço, descrição e quantidade | `TITMMOV` por `CODCOLIGADA + IDMOV`, com `NSEQITMMOV`, `IDPRD`, `QUANTIDADE`, `PRECOUNITARIO` e dados de valor. O fiscal nativo usa descrição do produto/serviço e históricos conforme a parametrização. | Validar quais itens compõem a NFS-e antes de montar `itens/lista`. Quantidade e valor unitário só entram no bloco de unidades quando a prefeitura usa essa configuração. |
| Código LC 116 e código municipal | Cadastro de serviço e `DTRBMUNICIPIOPRD`, cruzando o produto, o tributo ISS e o município aplicável. | Validar separadamente `codigo_item_lista_servico` e `codigo_atividade` no cadastro da filial/provedor. A seleção depende da classificação tributária efetiva, sem reaproveitar um código para as duas tags por conveniência. |
| Local da prestação e ISS | `TMOV.CODMUNSERVICO` e classificações municipais usadas pela rotina fiscal. `TTRBMOV` usa `CODCOLIGADA + IDMOV + NSEQITMMOV` e `CODTRB`; `DTRIBUTO` identifica o tributo. Campos confirmados incluem `TIPORECOLHIMENTO`, `BASEDECALCULO`, `ALIQUOTA`, `VALOR`, `NATOPERNFSE` e `SITTRIBUTARIA`. | Confirmar a correspondência para `codigo_local_prestacao_servico`, `tributa_municipio_prestador`, `situacao_tributaria`, alíquota e ISS retido. Identificar a linha de ISS sem duplicar tributo de cabeçalho e item. |
| Totais, descontos e retenções | `TITMMOV.VALORTOTALITEM`, `VALORDESC`, `RATEIODESC`, `TMOV.VALORDESC`, `VALORDESCCONDICIONAL`, `TMOVFISCAL` para deduções e `TTRBMOV` para valores de tributos. | Confirmar a composição fiscal de `nf/valor_total` e `lista/valor_tributavel` contra um documento-modelo do 2.2.03. Valor tributável IPM é antes das deduções. Preservar os valores apurados no RM e evitar somar desconto de item e desconto rateado duas vezes. |
| Documento existente | `TNFEMUNICIPAL` por `CODCOLIGADA + IDMOV`, com `STATUS`, `NUMERONFSE`, `PROTOCOLO`, `DATAAUTORIZACAO` e `XMLNFE`. | A fila exclui registros com indícios de autorização, envio nativo pendente ou outro estado não elegível. Ausência de registro no RM exige verificar eventual emissão manual ou nota vinculada ao movimento de origem. |

Fontes: [Cadastros do RM para NFS-e](https://centraldeatendimento.totvs.com/hc/pt-br/articles/360028239072-Cross-Segmentos-TOTVS-Backoffice-Linha-RM-NFSE-Doc-Eletr%C3%B4nicos-Verificar-cadastros-para-emiss%C3%A3o-de-NFS-e) e [Nota Técnica IPM 35/2021 v2.9, pp. 7–15 e 19–28](https://wiki.ipm.com.br/?QR=&download=202135).

### Contrato e operações SQL

O contrato `Movimento2203` entrega os dados de leitura em quatro partes: cabeçalho e cadastros, itens, tributos e códigos de serviço por município da filial e da prestação. Manter tributação e cadastro municipal em conjuntos distintos evita multiplicar os valores de item na composição fiscal. O adaptador em `Data` conserva as datas, valores e códigos de origem; a regra de seleção do fato gerador, total fiscal e código aplicável precisa ser confirmada em uma amostra do 2.2.03.

As operações de escrita do conector ficam nas tabelas próprias:

| Operação | Comportamento |
|---|---|
| Reserva | `INSERT` em `ZDEVNFSETRANSMISSAO` para a primeira reserva e `UPDATE` para assumir reserva vencida antes do envio. A chave do movimento e o identificador fiscal são únicos. |
| Início | `UPDATE` condicional ao token válido, persistindo o XML de envio antes da chamada à IPM. |
| Resposta | `INSERT` em `ZDEVNFSERETORNO` com origem, token, códigos e XML, seguido de `UPDATE` do estado fiscal na mesma transação curta. |
| Retomada | `SELECT` em `TNFEMUNICIPAL` pela chave original e `UPDATE` no controle próprio para refletir confirmação ou pendência. |
| Menu | O registro em `GCSTINSTACTION` está no script de implantação separado e parte em modo de consulta. |

O transporte fiscal do projeto é o cliente IPM da camada Data. O material nativo do RM serve para localizar a origem dos dados, preservar a segurança e identificar os efeitos do salvamento. Qualquer XML nativo recuperado precisa ser identificado como rascunho de envio ou documento autorizado antes de ser reutilizado.

## Gravação e reconciliação no RM

O caminho suportado para conferência e lançamento é **Vendas → Faturamento → SPED Municipal**, edição da NFS-e da chave original com a permissão **04.01.02.06.01.01 — Alterar Status NFSe**. A tela oficial grava status, número e código de verificação e registra a mudança no **Histórico da NFS-e**. A aba **XML NFSe** tem importação manual e não valida o conteúdo, portanto só use nela o documento fiscal autorizado, com identidade previamente conferida. O envelope de resposta IPM fica preservado no controle próprio.

| Retorno autorizado da IPM | Destino e validação |
|---|---|
| `situacao_codigo_nfse=1` e uma nota correlacionada | Comprovar autorização fiscal. No RM, `TNFEMUNICIPAL.STATUS='A'` conforme `FisNFeStatusEnum`. |
| `numero_nfse` | Número da NFS-e em `TNFEMUNICIPAL.NUMERONFSE`. Usar o movimento original, sem renumerar `TMOV.NUMEROMOV`. |
| `cod_verificador_autenticidade` | Campo Código de Verificação da tela municipal, ligado a `TNFEMUNICIPAL.PROTOCOLO` no formulário nativo. O código de verificação e o protocolo retornado pelo provedor continuam distintos no controle próprio. |
| XML autorizado | Preservar a resposta original em `ZDEVNFSERETORNO`. O destino fiscal nativo é `TNFEMUNICIPAL.XMLNFE`. Antes da importação, confirmar qual XML da nota autorizada é aceito pelos consumidores do RM. |
| `data_nfse`, `hora_nfse` e `serie_nfse` | Preservar no XML. `DATAAUTORIZACAO` existe no RM, mas sua origem e regra de preenchimento precisam ser validadas. A série retornada pertence à nota autorizada. |

As DLLs locais confirmam o DataServer público `RM.Fis.RotinasFiscais.Municipais.FisNFeMunicipalData` e o serviço `IFisNFeMunicipalService.VerificaPermissaoEditarStatusNota(int)`. O DataServer lê pela chave do movimento. No fluxo nativo de gravação, `SavingRow` registra histórico e chama rotinas que podem atualizar segundo número/data do movimento ou lançamento financeiro. Para 2.2.xx também pode acionar `MovAtualizaDadosConsultaNFSe`, que altera dados em `TMOVFISCAL` e a alíquota em `TTRBMOV`. Esses efeitos foram inspecionados em `RM.Fis.RotinasFiscais.Data.dll` 12.1.2606.101, `RM.Fis.RotinasFiscais.Service.dll` 12.1.2606.125 e `RM.Mov.Movimento.Service.dll` 12.1.2606.125.

**Vinculação do piloto:** a consulta oficial chama `dbo.ZDEVNFSEVINCULARM` para atualizar a situação fiscal, o número, a autenticidade, a data da autorização e o XML completo da nota no movimento original. O procedimento exige emissão oficial e consulta confirmadas, conserva o XML anterior e grava a mudança de situação no histórico municipal. Os campos financeiros e o número do movimento não são alterados. Esse vínculo tem escopo de piloto. A rotina genérica do RM que pode criar outro movimento ou alterar valores financeiros fica fora desse fluxo.

**Retomada:** ler novamente a situação nativa pela chave original. Quando status, número e código de verificação já coincidirem com a autorização salva, concluir como atualizada. Divergência mantém pendência para conciliação. Preservar a autorização já registrada e bloquear nova transmissão em ambos os casos.

Fontes: [Alterar status da NFS-e no RM](https://centraldeatendimento.totvs.com/hc/pt-br/articles/56891256558483-Cross-Segmentos-TOTVS-Backoffice-Linha-RM-Doc-Eletr%C3%B4nicos-NFE-Como-alterar-o-status-da-Nota-Fiscal-de-Servi%C3%A7o-NFS-e) e [Fluxo nativo que gera outro movimento](https://centraldeatendimento.totvs.com/hc/pt-br/articles/56890887745683-Cross-Segmentos-TOTVS-Backoffice-Linha-RM-Doc-Eletr%C3%B4nicos-Como-gerar-movimento-com-n%C3%BAmero-da-NFS-e).
