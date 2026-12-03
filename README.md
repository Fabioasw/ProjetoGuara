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
- O script `sql/002_RegistrarMenuPendencias.sql` registra a ação em `GCSTINSTACTION`. Informe o servidor aprovado no parâmetro do script. Ele consulta por padrão, exige o banco `CorporeRM` do servidor informado e preserva um cadastro existente. Vincule a ação à visão desejada pela personalização do RM e valide o perfil de acesso.
- Durante o piloto, a consulta exibe os movimentos do tipo `2.2.03` que têm perfil ativo na coligada e filial da sessão.
- A tela segue a fila visual de `FrmImportQueue` e a integração nativa de `FrmDocumentosMovimento`. O operador pode buscar por ID, número ou tomador, filtrar por data e consultar as abas Movimento, Itens, Tributos, Códigos de serviço e XML de envio. O valor apresentado na fila é o líquido do RM. Ao abrir a aba de XML, a consulta mostra os bytes gravados como texto. A prévia usa o gerador em memória e depende do mapeamento fiscal confirmado no Host. Essas ações são de consulta.

## Primeiro teste de emissão pelo RM Host

Na tela de pendências, selecione um movimento com perfil ativo e clique em **Gerar XML de teste**. Confira o arquivo na aba **XML de envio** e clique em **Enviar teste à IPM**. Se os dados mudarem depois da geração, será necessário gerar o XML novamente. A sessão do RM fornece a filial e a conexão. O processo `CstNfseTransmitirProcData` registra o XML conferido em `dbo.ZDEVTNFEMUNICIPAL`, chama a IPM com `nfse_teste=1` e guarda o resultado. **Consultar retorno** abre os dados da tentativa mais recente e os dois XMLs. O teste não atualiza a nota municipal.

Aplique `sql/003_ControleTesteIpm.sql` no banco selecionado para o teste e disponibilize ao RM Host acesso de consulta, inserção e atualização na tabela de teste. As tabelas próprias usam o prefixo `ZDEV`.

O cliente usa o Broker padrão do TOTVS. O teste consulta `dbo.ZDEVNFSECONFIGTESTE` pela conexão da sessão do RM. O cadastro vincula coligada, filial e movimento ao perfil fiscal e à credencial da IPM. Em `OperadorRm`, o valor `*` permite qualquer usuário autenticado naquela sessão com acesso à ação. A senha é criptografada pelo certificado `ZDEVNFSEIPMTeste` e é lida apenas ao enviar. O script `sql/004_ConfiguracaoTesteIpm.sql` cria a tabela e o certificado em um banco com chave mestra.

Em outro Host que já tem a ação registrada e aponta para o mesmo `CorporeRM`, pare o Host, feche o cliente, atualize as três DLLs da mesma compilação em `RM.Net` e `RM.Net\Custom` e abra o TOTVS novamente. A rotina de teste não usa arquivo de configuração no servidor.

O perfil é um XML com raiz `EmissaoIpm2203` e elementos do mesmo nome das propriedades de [EmissaoIpm2203](RM.Cst.NfseGuarapuava.Intf/EmissaoIpm2203.cs), com um elemento `Itens/Item` por sequência do RM. Use decimais com ponto no perfil. O conector aplica o formato IPM no envio. Informe `MapeamentoConfirmado=true` após confirmar o fato gerador, valores, regras de assinatura, RPS e unidades, códigos TOM e a tributação. Informe `DestacarIbsCbs` e, quando aplicável, o grupo `IbsCbs`. O identificador é criado automaticamente por execução. A implementação cobre a NFS-e regular com tomador nacional e sem exigência de assinatura. Operações com regras adicionais exigem validação do layout antes do teste.

Confirme a alíquota e a classificação aplicáveis ao movimento antes de preparar o perfil. Consulte a [Nota Técnica IPM 122/2025, seção 5.4](https://wiki.ipm.com.br/?download=2025122#page=37) para o layout com IBS e CBS.

O piloto oficial pela grid usa `sql/006_EmissaoOficialPilotoIpm.sql` e `sql/007_VincularAutorizacaoRm.sql`. O cadastro oficial exige perfil fiscal e operador específicos. Na grid, marque **Emissão oficial**, gere e confira o XML e clique em **Emitir NFS-e oficial**. O piloto usa o desconto do movimento (`VALORDESC`, ou zero quando vazio), compara o XML com o teste aprovado e registra uma única tentativa oficial por movimento antes de enviar. **Consultar retorno oficial** confirma a autenticidade na IPM, permite copiar o link e vincula o XML completo ao registro fiscal rejeitado do mesmo movimento. O vínculo registra a autorização em `TNFEMUNICIPALHIST` e conserva o XML anterior, o retorno original e o XML autorizado em `ZDEVTNFEMUNICIPAL`. A atualização não altera os valores financeiros do movimento.

Na descrição do serviço escolar, o gerador prefere o histórico do item quando ele já contém aluno, RA e vencimento. Se a turma vinculada ao contrato identifica uma única série e o histórico ainda não a menciona, o gerador a acrescenta. Notas já autorizadas conservam a descrição recebida da prefeitura.

O modo legado `Emissao` continua dependente da configuração `GuaraNfse.Integracao`, do controle SQL e da implementação concreta das regras fiscais do RM para outros movimentos.

## API municipal IPM

O cliente `ClienteNfseIpm` usa a Nota Técnica 35/2021, versão 2.9. O envio é um POST HTTPS com autenticação Basic e parte multipart `xml` conforme o exemplo PHP da página 6. A URL e a credencial devem ser fornecidas por filial, no Host. Cookies ficam isolados por instância do cliente e redirecionamentos estão desativados. O envio usa exatamente os bytes persistidos e exige o mesmo identificador gravado no controle de transmissão.

As consultas seguem as páginas 18–19 e aceitam chave de autenticidade ou número, série e cadastro. Quando a única chave é o identificador enviado e a nota ainda é desconhecida, a tentativa continua indeterminada. O cliente distingue autorização, rejeições documentadas e respostas inconclusivas.

O adaptador `IntegracaoIpmRm` lê o 2.2.03 e usa `GeradorXmlNfseIpm` para gerar uma nota por arquivo em UTF-8. O gerador exige `EmissaoIpm2203` com mapeamento confirmado, total, data do fato gerador, códigos TOM e regras por item. Usa os dados cadastrais e a descrição do movimento. Valores fiscais e datas sem regra confirmada ficam pendentes. RPS, unidades, deduções e retenções são incluídos quando aplicáveis e informados.

Para habilitar a emissão, confirme o canal IPM para a filial e implemente os pontos específicos do RM em `IntegracaoIpmRm`: validar acesso, resolver a parametrização fiscal, identificar notas manuais, fornecer chaves confiáveis de consulta e aplicar o retorno de forma idempotente. A consulta tem dois caminhos documentados. Com somente o identificador do envio, a situação continua indeterminada.

O cliente HTTP já implementa envio, consulta e interpretação da resposta. A integração com a filial ainda precisa de endpoint e credencial do Web Service em configuração protegida do RM Host. A autenticação Basic e o certificado TLS do servidor são distintos da eventual assinatura XML com certificado do contribuinte. O gerador bloqueia quando a exigência de assinatura está indefinida ou habilitada. Se a prefeitura exigir assinatura, a etapa futura deverá usar a chave privada no Host e persistir o XML assinado antes do POST.

## Logs

O `Trace` do processo servidor emite eventos `GuaraNfse` para reserva, início do envio, resultado gravado e atualização do RM. Configure a coleta de Trace no Host de homologação. Os eventos usam chaves internas, identificador da tentativa, códigos HTTP/IPM e tipo de falha.

A auditoria persistente fica nas tabelas `ZDEVNFSETRANSMISSAO` e `ZDEVNFSERETORNO`. Consulte os metadados de um movimento com `sql/ConsultarAuditoriaNfse.sql`. O XML fiscal é armazenado nas tabelas de controle e fica fora do log de diagnóstico.

## Esteira local

Quando começar a fase de testes, execute `./tests/Executar-EsteiraLocal.ps1` no PowerShell. A esteira compila, simula o emissor via `HttpMessageHandler`, simula persistência e atualização em memória e analisa a sintaxe dos arquivos SQL com o ScriptDom da instalação do RM. Ela funciona sem credenciais, acesso à prefeitura, conexão com banco ou publicação de resultados. `-SomenteCompilar` encerra após a compilação.

A simulação cobre emissão anterior, retorno indeterminado, recuperação de nota autorizada, falha na atualização do RM e o contrato HTTP do cliente IPM. A reserva concorrente no SQL Server, o cadastro do menu e a leitura real do tipo 2.2.03 exigem homologação separada.

## Recuperação

- Antes do início do envio, a reserva pode ser assumida após o vencimento. O token impede que o proprietário anterior inicie a transmissão.
- O marco do início do envio e o XML são gravados antes do contato com o emissor. Depois do marco, uma interrupção leva à reconciliação. Uma consulta inconclusiva mantém o bloqueio. A ausência reportada após uma tentativa interrompida também permanece bloqueada para tratamento controlado.
- A autorização e o XML fiscal são gravados antes da atualização do movimento. Uma retomada usa o mesmo retorno fiscal e verifica se a escrita anterior já foi efetivada.
