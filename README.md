# Conector NFS-e de Guarapuava para TOTVS RM

Solução .NET Framework 4.8 em três projetos. `Form` recebe a chave do movimento no RM, `Intf` contém os contratos e `Data` executa o processo no RM Host.

## Compilar

Execute `dotnet build NfseGuarapuava.sln -c Release`. A propriedade MSBuild `RmNetPath` aponta para a pasta das DLLs do RM. O padrão é `C:\totvs\CorporeRM\RM.Net`. Use as DLLs da versão do Host de destino.

## Estado da integração

Consulte `MAPEAMENTO_2203.md` para as origens fiscais do 2.2.03, o vínculo com a nota municipal e os limites da gravação nativa. `sql/MapearMovimento2203.sql` foi preparado para a futura conferência somente leitura por chave.

A execução no Host vem desabilitada. O processo exige `GuaraNfse.Habilitada`, uma conexão `GuaraNfse` com certificado validado e uma implementação de `IIntegracaoFiscalRm` no projeto Data, configurada em `GuaraNfse.Integracao`. O adaptador depende de confirmar o emissor habilitado, validar a origem dos dados fiscais de 2.2.03 e identificar o mecanismo de atualização fiscal suportado pelo RM. O adaptador deve validar as permissões do operador, verificar emissão anterior inclusive manual, confirmar a associação do retorno ao documento e aplicar a atualização fiscal de forma idempotente.

O arquivo `sql/001_ControleTransmissao.sql` define o esquema. A consulta somente leitura `sql/DiagnosticoMovimentos.sql` verifica o nome da base e da instância antes de consultar o recorte na Corpore_Week. Aplique o esquema apenas com autorização específica.

## Menu de pendências

- Ação a cadastrar: `RM.Cst.NfseGuarapuava.Form.CstNfsePendenciasAction`.
- Caminho no cliente desktop: **NFS-e de Guarapuava → Transmissão fiscal → Pendências de NFS-e**.
- O script `sql/002_RegistrarMenuPendencias.sql` segue o cadastro `GCSTINSTACTION` da ação Financeiro do legado. Ele consulta por padrão, exige o banco Corpore_Week na instância csc e preserva um cadastro existente. Após autorização e implantação do esquema e das DLLs, vincule essa ação à visão desejada pela personalização do RM e valide o perfil de acesso.
- O menu só abre a consulta. São exibidos os candidatos 2.2.03 a partir de 11/01/2026, restritos à coligada e à filial da sessão.
- A tela segue a fila visual de `FrmImportQueue` e a integração nativa de `FrmDocumentosMovimento`. O operador pode buscar por ID, número ou tomador, filtrar por data e consultar as abas Movimento, Itens, Tributos, Códigos de serviço e XML de envio. O valor apresentado na fila é o líquido do RM. Ao abrir a aba de XML, a consulta mostra os bytes gravados como texto. A prévia usa o gerador em memória e depende do mapeamento fiscal confirmado no Host. Essas ações são de consulta.

## API municipal IPM

O cliente `ClienteNfseIpm` usa a Nota Técnica 35/2021, versão 2.9. O envio é um POST HTTPS com autenticação Basic e parte multipart `xml` conforme o exemplo PHP da página 6. A URL e a credencial devem ser fornecidas por filial, no Host. Cookies ficam isolados por instância do cliente e redirecionamentos estão desativados. O envio usa exatamente os bytes persistidos e exige o mesmo identificador gravado no controle de transmissão.

As consultas seguem as páginas 18–19 e aceitam chave de autenticidade ou número, série e cadastro. Quando a única chave é o identificador enviado e a nota ainda é desconhecida, a tentativa continua indeterminada. O cliente distingue autorização, rejeições documentadas e respostas inconclusivas.

O adaptador `IntegracaoIpmRm` lê o 2.2.03 e usa `GeradorXmlNfseIpm` para gerar uma nota por arquivo em UTF-8. O gerador exige `EmissaoIpm2203` com mapeamento confirmado, total, data do fato gerador, códigos TOM e regras por item. Usa os dados cadastrais e a descrição do movimento. Valores fiscais e datas sem regra confirmada ficam pendentes. RPS, unidades, deduções e retenções são incluídos quando aplicáveis e informados.

Para habilitar a emissão, confirme o canal IPM para a filial e implemente os pontos específicos do RM em `IntegracaoIpmRm`: validar acesso, resolver a parametrização fiscal, identificar notas manuais, fornecer chaves confiáveis de consulta e aplicar o retorno de forma idempotente. A consulta tem dois caminhos documentados. Com somente o identificador do envio, a situação continua indeterminada.

O cliente HTTP já implementa envio, consulta e interpretação da resposta. A integração com a filial ainda precisa de endpoint e credencial do Web Service em configuração protegida do RM Host. A autenticação Basic e o certificado TLS do servidor são distintos da eventual assinatura XML com certificado do contribuinte. O gerador bloqueia quando a exigência de assinatura está indefinida ou habilitada. Se a prefeitura exigir assinatura, a etapa futura deverá usar a chave privada no Host e persistir o XML assinado antes do POST.

## Logs

O `Trace` do processo servidor emite eventos `GuaraNfse` para reserva, início do envio, resultado gravado e atualização do RM. Configure a coleta de Trace no Host de homologação. Os eventos usam chaves internas, identificador da tentativa, códigos HTTP/IPM e tipo de falha.

A auditoria persistente fica nas tabelas `GuaraNfseTransmissao` e `GuaraNfseRetorno`. Consulte os metadados de um movimento com `sql/ConsultarAuditoriaNfse.sql`. O XML fiscal é armazenado nas tabelas de controle e fica fora do log de diagnóstico.

## Esteira local

Quando começar a fase de testes, execute `./tests/Executar-EsteiraLocal.ps1` no PowerShell. A esteira compila, simula o emissor via `HttpMessageHandler`, simula persistência e atualização em memória e analisa a sintaxe dos arquivos SQL com o ScriptDom da instalação do RM. Ela funciona sem credenciais, acesso à prefeitura, conexão com banco ou publicação de resultados. `-SomenteCompilar` encerra após a compilação.

A simulação cobre emissão anterior, retorno indeterminado, recuperação de nota autorizada, falha na atualização do RM e o contrato HTTP do cliente IPM. A reserva concorrente no SQL Server, o cadastro do menu e a leitura real do tipo 2.2.03 exigem homologação separada.

## Recuperação

- Antes do início do envio, a reserva pode ser assumida após o vencimento. O token impede que o proprietário anterior inicie a transmissão.
- O marco do início do envio e o XML são gravados antes do contato com o emissor. Depois do marco, uma interrupção leva à reconciliação. Uma consulta inconclusiva mantém o bloqueio. A ausência reportada após uma tentativa interrompida também permanece bloqueada para tratamento controlado.
- A autorização e o XML fiscal são gravados antes da atualização do movimento. Uma retomada usa o mesmo retorno fiscal e verifica se a escrita anterior já foi efetivada.
