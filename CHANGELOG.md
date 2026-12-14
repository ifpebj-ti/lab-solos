# Changelog

As entregas relevantes são registradas aqui e nas [releases do GitHub](https://github.com/ifpebj-ti/lab-solos/releases). As versões anteriores permanecem consultáveis nas respectivas releases. Ao preparar uma entrega, mova os itens de "Não publicado" para a versão correspondente e vincule issues e PRs.

## Não publicado

## [2.13.2](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.13.2) — 2026-12-14

- Validar o template de rota da observabilidade sem `GeneratedRegex`, rejeitando também fim de linha, e forçar o `glob` 14.0.6 na árvore do `exceljs`, zerando os alertas do CodeQL e do Dependabot ([PR #597](https://github.com/ifpebj-ti/lab-solos/pull/597)).
- Estabilizar a captura passiva do Browser security E2E com a atribuição exata entre os registros pausados e as entradas do HAR ([PR #584](https://github.com/ifpebj-ti/lab-solos/pull/584), [#577](https://github.com/ifpebj-ti/lab-solos/issues/577)).
- Registrar as capturas da T007 e a carga `products` da T008 com a análise de gargalos, mais os scripts que as produzem ([PR #595](https://github.com/ifpebj-ti/lab-solos/pull/595), [PR #596](https://github.com/ifpebj-ti/lab-solos/pull/596), [#558](https://github.com/ifpebj-ti/lab-solos/issues/558), [#560](https://github.com/ifpebj-ti/lab-solos/issues/560)).

## [2.13.1](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.13.1) — 2026-12-14

- Fazer o atualizador do host sincronizar `infra/observability` e `infra/management` com a tag implantada, preservando os `.env`, guardando um backup em `/opt/labon/.infra-backups` e respeitando `LABON_SYNC_INFRA=0`, e reconciliar o Terraform da OCI com o host publicado ([PR #592](https://github.com/ifpebj-ti/lab-solos/pull/592), [#579](https://github.com/ifpebj-ti/lab-solos/issues/579)).

## [2.13.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.13.0) — 2026-12-13

- Criar a página pública `/privacidade`, ligá-la nas telas de login e de cadastro e aprovar o aviso de privacidade 1.1.0 ([PR #587](https://github.com/ifpebj-ti/lab-solos/pull/587)).
- Acrescentar o p99 ao resumo do k6, o teto remoto e o script do cenário `products` às ferramentas de carga do laboratório, e registrar na T007 o deploy automático da 2.12.1 e os limites de memória ([PR #588](https://github.com/ifpebj-ti/lab-solos/pull/588), [PR #589](https://github.com/ifpebj-ti/lab-solos/pull/589)).

## [2.12.1](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.12.1) — 2026-12-13

- Corrigir o modal de edição de produto, que fechava inteiro e travava a página ao fechar a lista de status com Escape ou clique fora ([#563](https://github.com/ifpebj-ti/lab-solos/issues/563)).
- Ajustar os limites de memória do Grafana (384 MiB) e do OpenTelemetry Collector (192 MiB, com `memory_limiter` proporcional) e trocar os aliases obsoletos `otlphttp` e `httpcheck` por `otlp_http` e `http_check` ([#576](https://github.com/ifpebj-ti/lab-solos/issues/576)).

## [2.12.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.12.0) — 2026-12-13

- Exportar os logs do backend por OTLP com `service.name` próprio e buckets de latência em segundos, preparar o Loki com sanitização de dados sensíveis, medir a disponibilidade da API pelo `httpcheck` do Collector e criar o overlay de gestão com o Portainer CE, sem portas publicadas ([#558](https://github.com/ifpebj-ti/lab-solos/issues/558), [#559](https://github.com/ifpebj-ti/lab-solos/issues/559)).
- Provisionar no Grafana os alertas de indisponibilidade da API, taxa de 5xx, latência p95 e memória do host, sem destino de notificação externo, e validar na CI o compose com os overlays e a configuração do Collector ([#559](https://github.com/ifpebj-ti/lab-solos/issues/559)).
- Corrigir textos com dupla codificação nas mensagens de e-mail, na recuperação de senha e na tela de usuários cadastrados, e impedir que o modal de edição de produto envie status vazio ou PATCH sem alterações ([#564](https://github.com/ifpebj-ti/lab-solos/pull/564)).

## [2.11.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.11.0) — 2026-12-04

- Incluir um exemplo preenchido em cada modelo de importação de materiais para mostrar o formato das datas e dos outros campos ([#532](https://github.com/ifpebj-ti/lab-solos/issues/532)).

## [2.10.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.10.0) — 2026-12-04

- Importar materiais por categoria em lote com modelos XLSX e exportar o catálogo ativo em uma planilha com as abas Químicos, Vidrarias e Outros ([#532](https://github.com/ifpebj-ti/lab-solos/issues/532)).

## [2.9.1](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.9.1) — 2026-12-03

- Corrigir a exportação OTLP de métricas e traces para os endpoints de sinal do Collector, permitindo telemetria consultável no ambiente operacional ([#519](https://github.com/ifpebj-ti/lab-solos/issues/519)).

## [2.9.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.9.0) — 2026-12-01

- Consolidar o gate de cobertura crítica e a suíte de segurança, atualizar dependências do frontend, adicionar instrumentação e cenários limitados de carga e registrar evidências da Unidade 2, mantendo os aceites operacionais e humanos pendentes ([PR #528](https://github.com/ifpebj-ti/lab-solos/pull/528)).

## [2.8.1](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.8.1) — 2026-11-30

- Corrigir a classificação das notificações de validade usando o relógio injetado e ampliar os testes de branches do backend ([PR #515](https://github.com/ifpebj-ti/lab-solos/pull/515)).
- Padronizar a exibição e a seleção de datas civis de produtos no formato brasileiro, com contratos ISO e validação consistente ([#507](https://github.com/ifpebj-ti/lab-solos/issues/507), [#508](https://github.com/ifpebj-ti/lab-solos/issues/508), [PR #509](https://github.com/ifpebj-ti/lab-solos/pull/509)).
- Aplicar gate mínimo de 70% de cobertura de branches por módulo e publicar badges automáticos de linhas e branches, além de relatórios HTML do frontend e backend ([#505](https://github.com/ifpebj-ti/lab-solos/issues/505), [PR #510](https://github.com/ifpebj-ti/lab-solos/pull/510)).
- Alinhar a medição de branches do backend ao `Summary.json` do ReportGenerator e atingir a meta de 80% por módulo, mantendo o gate em 70% ([#512](https://github.com/ifpebj-ti/lab-solos/issues/512), [PR #515](https://github.com/ifpebj-ti/lab-solos/pull/515)).
- Documentar o canal privado do GitHub para divulgação responsável de vulnerabilidades ([PR #511](https://github.com/ifpebj-ti/lab-solos/pull/511)).

## [2.8.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.8.0) — 2026-11-25

- Consolidar a entrega dos 11 PRDs, integrada pelas PRs [#501](https://github.com/ifpebj-ti/lab-solos/pull/501) e [#502](https://github.com/ifpebj-ti/lab-solos/pull/502).
- Adequar o cadastro e a listagem de produtos químicos e vidrarias, com edição seletiva de subscritos, peso molecular e marca, datas em português, confirmação de produtos vencidos, capacidade e alertas de estoque e validade ([#461](https://github.com/ifpebj-ti/lab-solos/issues/461)–[#468](https://github.com/ifpebj-ti/lab-solos/issues/468)).
- Reforçar os fluxos de empréstimo e devolução, a integridade de produtos, lotes e histórico, as contas e sessões, a API e o proxy, as notificações e a auditoria ([#469](https://github.com/ifpebj-ti/lab-solos/issues/469)–[#486](https://github.com/ifpebj-ti/lab-solos/issues/486)).
- Ampliar os gates de segurança e qualidade na CI e a rastreabilidade das releases; atualizar a documentação e as evidências da entrega ([#487](https://github.com/ifpebj-ti/lab-solos/issues/487)–[#497](https://github.com/ifpebj-ti/lab-solos/issues/497)).


## [2.7.5](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.5) — 2026-11-10

- Corrigir a configuração de produção do Caddy e da rede Docker ([#443](https://github.com/ifpebj-ti/lab-solos/pull/443)).
- Atualizar GitHub Actions e dependências .NET e publicar as correções de segurança e operação ([#444](https://github.com/ifpebj-ti/lab-solos/pull/444), [#447](https://github.com/ifpebj-ti/lab-solos/pull/447), [#448](https://github.com/ifpebj-ti/lab-solos/pull/448), [#458](https://github.com/ifpebj-ti/lab-solos/pull/458), [#459](https://github.com/ifpebj-ti/lab-solos/pull/459)).

## [2.7.4](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.4) — 2026-10-14

- Proteger o acesso por recurso e os fluxos de autenticação ([#441](https://github.com/ifpebj-ti/lab-solos/pull/441), [#442](https://github.com/ifpebj-ti/lab-solos/pull/442)).

## [2.7.3](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.3) — 2026-09-29

- Corrigir os achados Standard do CodeQL ([#429](https://github.com/ifpebj-ti/lab-solos/pull/429), [#430](https://github.com/ifpebj-ti/lab-solos/pull/430)).

## [2.7.2](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.2) — 2026-09-29

- Completar os artefatos da primeira entrega: exemplos de ambiente, template de issue, README, convenções de contribuição e revisão documental da Wiki ([#425](https://github.com/ifpebj-ti/lab-solos/issues/425)).
- Incluir vulnerabilidades sem correção nos scans de imagens e corrigir a leitura de proteção de branches por rulesets ([#425](https://github.com/ifpebj-ti/lab-solos/issues/425)).
- Substituir a imagem Debian do runtime da API por ASP.NET 8.0.30 Ubuntu Chiseled Extra, preservando ICU e fusos horários e removendo os pacotes associados às críticas encontradas no scan completo ([#425](https://github.com/ifpebj-ti/lab-solos/issues/425)).
- Modelo de ameaças importável no OWASP Threat Dragon e documentação correspondente ([#422](https://github.com/ifpebj-ti/lab-solos/issues/422), [#423](https://github.com/ifpebj-ti/lab-solos/pull/423)).

## [2.7.1](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.1) — 2026-09-23

- Corrigir a acentuação no texto da recuperação de senha ([#417](https://github.com/ifpebj-ti/lab-solos/pull/417), [#418](https://github.com/ifpebj-ti/lab-solos/pull/418)).

## [2.7.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.0) — 2026-09-23

- Reformular a interface do LabOn, com temas, componentes compartilhados, responsividade e feedback de operações ([#414](https://github.com/ifpebj-ti/lab-solos/issues/414), [#415](https://github.com/ifpebj-ti/lab-solos/pull/415), [#416](https://github.com/ifpebj-ti/lab-solos/pull/416)).

## Exceções históricas

As tags e imagens abaixo são anteriores ao fluxo atual de releases e não seguem o formato das seções acima. Elas ficam registradas aqui para que toda tag tenha uma release publicada ou uma exceção pública. Estado conferido em 2026-12-10 e reconciliado na [#562](https://github.com/ifpebj-ti/lab-solos/issues/562), a partir da matriz da [#491](https://github.com/ifpebj-ti/lab-solos/issues/491). A matriz completa, com commits e digests, está na página [Releases e Exceções Históricas](https://github.com/ifpebj-ti/lab-solos/wiki/Releases-e-Exce%C3%A7%C3%B5es-Hist%C3%B3ricas) da wiki. Nenhuma imagem foi apagada, reconstruída ou republicada.

| Tag ou versão | Situação | Tratamento |
| --- | --- | --- |
| `1.0.1` | Tag sem release. Não há imagem no GHCR; as imagens `jrrs1/frontend-labon:1.0.1` e `jrrs1/backend-labon:1.0.1` do Docker Hub não têm label de revisão que as ligue ao commit. | Release histórica [1.0.1 (histórica)](https://github.com/ifpebj-ti/lab-solos/releases/tag/1.0.1) criada sobre a tag existente, sem arquivos nem imagens novas. |
| `v1.0.0` | Tag com release em rascunho ("Jul 7"), nunca publicada, sem notas, arquivos ou imagens no GHCR. | Rascunho removido; a tag é preservada e fica documentada apenas como exceção. Não é tratada como equivalente de `1.0.0` nem de `v1.0.0-rebuild`. |
| `1.0.0` | Release publicada, em commit diferente do de `v1.0.0`; imagens GHCR sem label de revisão. | Mantida sem alteração. |
| `2.0.0`, `2.0.1`, `2.0.2` | Releases publicadas com imagens GHCR parciais: falta o frontend em `2.0.0` e o backend em `2.0.1` e `2.0.2`. | Mantidas sem alteração; as imagens ausentes não são reconstruídas. |
| `2.0.3`, `2.1.0` | Sem tag e sem release. Há imagens GHCR órfãs: frontend `2.0.3` e frontend e backend `2.1.0`. | Imagens apenas documentadas; não são associadas a uma versão nem apagadas. |
