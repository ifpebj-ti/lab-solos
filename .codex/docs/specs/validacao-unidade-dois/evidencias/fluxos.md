# Evidência de rastreabilidade dos fluxos — issue #521 / T004

- Data da verificação: 2026-12-01
- Responsável: `nathannmvr`
- Revisão consultada: `03ab0e58ccf8da265fb372737673aa37c7afc6cd` (`develop`, após merge da PR #528)
- CI de referência: [Container CI 46493200050](https://github.com/ifpebj-ti/lab-solos/actions/runs/46493200050), conclusão `success`, SHA `264a9354ec4dd97e450778ac02f1f1c107cdebe2`.
- Issue: [#521](https://github.com/ifpebj-ti/lab-solos/issues/521), aberta e atribuída a `nathannmvr`.
- Project #41: item `PVTI_lADOCHXT-84BDe_FzhNMEtw`, status `In Progress` confirmado pela leitura GraphQL do item e assignee `nathannmvr`.
- TDD documental: verificação inicial confirmou ausentes `docs/entregas/unidade-2/fluxos.md` e esta evidência. O critério da issue requer demos frontend+API+persistência com versão; não existe teste automatizado que possa fabricar essa observação. A checagem objetiva falha inicialmente pela ausência do índice; o GREEN desta etapa é a matriz versionada com resultados pendentes explícitos.

## Fontes consultadas

O README define os seis fluxos e referencia o Project #41 e o site de apresentações. Os PRDs listados no índice fornecem requisitos e critérios. As referências de teste apontam para artefatos existentes no commit de base. O workflow `container-ci.yml` tem gatilho pré-merge para PR em `develop`; a execução remota desta branch está vinculada à [PR #528](https://github.com/ifpebj-ti/lab-solos/pull/528); consulte o estado atualizado no índice de validação. Não foi encontrado PR específico associado a cada fluxo nas fontes relacionadas ao issue. O vínculo comum é a [PR #528](https://github.com/ifpebj-ti/lab-solos/pull/528).

## Impedimentos observados

1. T003 (#526) continua bloqueada. Em 2026-12-01, a API OCI confirmou `labon-prod` em execução e a instância de recuperação separada; SSH para `labon-prod` expirou mesmo com regra TCP/22 temporária limitada ao `/32` atual, depois removida. Não há ambiente isolado, versão ensaiada, logs, deploy, reinício ou demo integrada; veja [evidência operacional](operacao.md).
2. As apresentações versionadas de 04/11 (fluxos 1–2), 11/11 (fluxo 3) e 18/11 (fluxo 4) foram localizadas no repositório público LabOn-Presentation. Seus roteiros dizem que as capturas usam frontend local e API sintética em memória; servem como demonstração visual, não como prova de integração ou persistência.
3. A busca local por registro de review de 25/11 e demo integrada não encontrou evidência datada. O site geral de apresentações não basta para afirmar que a review ocorreu.
4. A linha de base CI 46493200050 comprova somente a revisão `264a935`. A PR #528 foi mesclada em `develop` em 2026-12-01; o run [46541850812](https://github.com/ifpebj-ti/lab-solos/actions/runs/46541850812) concluiu com sucesso no SHA `8b90e6d`. Esse resultado de CI não substitui a demo integrada exigida pela issue.

Por causa desses pontos, o mapeamento é útil para navegação, mas RF-001/CA-001 e T004 permanecem **bloqueados para aceite integrado** até a evidência real de demo e review de recuperação. Não registrar critérios como aprovados por existir um arquivo de teste.

## Rechecagem de 2026-12-01

- A PR comum [#528](https://github.com/ifpebj-ti/lab-solos/pull/528) foi mesclada em `develop` (merge SHA `03ab0e58`). O run mais recente [46541850812](https://github.com/ifpebj-ti/lab-solos/actions/runs/46541850812) concluiu com sucesso no SHA `8b90e6d`; a esteira não contém demonstração manual integrada para cada fluxo.
- A timeline da issue #521 não apresentou evento em 25/11/2026. A busca por `2026-11-25`, `25/11` e `25-11` no diretório público `LabOn-Presentation/public` não encontrou registro dessa data. A review de 25/11 permanece sem comprovação.
- A demonstração continua limitada aos fluxos 1–4 em frontend local com API sintética; faltam os fluxos 5–6 e uma execução com frontend, API e persistência na mesma versão.

### Apresentação de 2026-12-01

- A apresentação [versionada em `6e97cfb63388b8bcb7de4166bb3a332adef946f1`](https://github.com/nathannmvr/LabOn-Presentation/tree/6e97cfb63388b8bcb7de4166bb3a332adef946f1/public/reports/2026-12-01) acrescenta capturas visuais de produtos, catálogo, alertas e notificações. Os 14 hashes declarados em `capturas.json` conferem com os arquivos.
- O README e o script registram frontend local da tag 2.9.0 e respostas sintéticas interceptadas por `page.route('**/api/**', ...)`; portanto, as capturas não comprovam integração da API nem persistência no banco. Não há cobertura do fluxo Mentor/Mentorado com frontend, API e banco na mesma versão.
- A captura do GitHub mostra o release 2.8.0 publicado em 25/11, mas não contém ata ou registro de review; esse release não altera o bloqueio de aceite da issue #521.

## Revisão anterior (2026-12-01)

A tabela completa e os links versionados estão em [`docs/entregas/unidade-2/fluxos.md`](../../../../../docs/entregas/unidade-2/fluxos.md). A rechecagem `git diff --check` e a validação de destinos internos devem ser executadas pelo coordenador antes da PR.

## Rechecagem de 2026-12-02

- Referência atual de `develop`: `af48cea07677a459d776f3355f17864fde359cbe`, após a PR #535. A issue #521 continua aberta e o aceite integrado não foi presumido.
- A timeline e os comentários de #521 foram consultados; não há evento nem comentário em 25/11/2026. A busca na área pública do repositório `LabOn-Presentation` também não encontrou uma nota ou demo dessa data. O release 2.8.0 nessa data não comprova a review.
- O [Container CI 46862259130](https://github.com/ifpebj-ti/lab-solos/actions/runs/46862259130), iniciado em `2026-12-02T10:32:48Z` no SHA atual, concluiu com sucesso. O job [Authentication E2E](https://github.com/ifpebj-ti/lab-solos/actions/runs/46862259130/job/143394334156) executou `npm run test:e2e -- --project=real --project=ui` contra `docker-compose-e2e.yml`, com frontend, API, PostgreSQL e seed sintético. O resumo do job registra 259 testes aprovados em 10,5 minutos, sem resultado por arquivo/cenário.
- Os arquivos reais configurados no Playwright incluem `critical/registration-approval.spec.ts` (acesso/cadastro), `critical/loans.spec.ts` (empréstimo/devolução), `critical/product-integrity.spec.ts`, `critical/product-alerts.spec.ts` e `critical/product-expiry.spec.ts` (materiais/estoque), `authentication-protection.real.spec.ts`, `user-data-contract.real.spec.ts` e `notifications-audit.real.spec.ts` (consulta/acompanhamento), e `credential-lifecycle.spec.ts` (conta/credenciais). Não há E2E real dedicado a equipe/turma listado no projeto `real`; seus contratos e navegação continuam em testes locais de frontend/API.
- O projeto `ui` é separado e não substitui a pilha integrada. As apresentações visuais existentes dos fluxos 1–4 usam frontend local e respostas sintéticas/mocks; não comprovam persistência. Fluxos 5–6 não têm demo visível identificada. A busca de artefatos do run não encontrou artefato de `Authentication E2E`/Playwright; o sucesso oferece log agregado, não uma gravação ou relatório de demo por fluxo.
- A T003 (#526) agora registra, na [evidência operacional](operacao.md), uma pilha Compose descartável com dados sintéticos, health, reinício e teardown. Esse ensaio operacional não percorreu fluxos de negócio no frontend e não cobre os critérios de demo desta T004.
- Na etapa de rechecagem documental anterior ao ensaio T004, não houve acesso à produção ou à stack pública, nem inicialização de contêineres ou tráfego. A execução T004 posterior está registrada abaixo.

### Cobertura separada por tipo

| Fluxo | E2E real no CI | Testes de contrato/UI/mock | Demo visível publicada |
|---|---|---|---|
| Acesso e cadastro | `registration-approval.spec.ts`; integrado ao seed/PostgreSQL do Compose efêmero | Testes de Auth/registro existentes | Visual 04/11; API em memória |
| Empréstimo e devolução | `loans.spec.ts`; integrado ao seed/PostgreSQL do Compose efêmero | Testes backend de criação, decisão e devolução | Visual 04/11; API em memória |
| Materiais e estoque | `product-integrity.spec.ts`, `product-alerts.spec.ts`, `product-expiry.spec.ts` | Testes de ciclo, projeção e alertas | Visuais 11/11 e 01/12; respostas interceptadas |
| Consulta e acompanhamento | `authentication-protection.real.spec.ts`, `user-data-contract.real.spec.ts`, `notifications-audit.real.spec.ts` | Histórico/navegação e contratos listados no índice | Visuais 18/11 e 01/12; sem persistência demonstrada |
| Equipe e turma | Nenhum E2E real dedicado identificado | `Class.contract.test.ts`, `Class.approval.test.ts`, `ViewClass.navigation.test.tsx` | Nenhuma localizada |
| Conta e credenciais | `credential-lifecycle.spec.ts`; parte de `authentication-protection.real.spec.ts` | Contratos de Auth, sessões e testes backend | Nenhuma localizada |

O status agregado de 259 testes não foi atribuído individualmente a cada arquivo nem elevado a demonstração publicável. A retomada de 2026-12-02 registra a recuperação das evidências disponíveis e a lacuna objetiva; a review de 25/11 e a demo integrada de recuperação continuam pendentes. T004/#521 permanece **parcial e bloqueada para aceite**.

## Revisão

A matriz está em [`docs/entregas/unidade-2/fluxos.md`](../../../../../docs/entregas/unidade-2/fluxos.md). Nesta retomada, `git diff --check` passou e a checagem de destinos Markdown encontrou 62 links locais resolvidos e nenhum destino ausente. Isso não transforma a CI ou os testes em demo manual.

## Execução integrada T004 — 2026-12-02

O [runner e seu roteiro](../../../../../frontend/e2e/demos/unidade-dois/README.md) selecionam casos Playwright do projeto `real`, usam dados sintéticos e produzem manifesto limitado a versão, SHA, perfis, status e hashes/tamanhos. A execução final ocorreu às `2026-12-02T18:05:01.748Z`, no commit do runner `da2e041d40c4a7ddba24eaa1d44066a9bd656926`, com aplicação 2.9.0 e banco PostgreSQL efêmero recém-criado.

Os cinco casos selecionados passaram: aprovação de cadastro; devolução de empréstimo; inventário/alertas de estoque; consulta do vínculo por Mentor (E2E real de API, sem visual); login e recusa de senha inválida. Há capturas/vídeos para os quatro casos com interface e manifesto versionado em [`demo-t004-2026-12-02`](../../../../../docs/entregas/unidade-2/evidencias/demo-t004-2026-12-02/README.md). O banco foi recriado antes da execução final para descartar dados das tentativas de diagnóstico. A suíte completa `real` não foi executada; só os casos identificados no catálogo do runner.

O projeto descartável usou redes Docker `internal:true`, dados de seed `example.invalid` e imagens já cacheadas. A configuração solicitava binds de loopback, mas o daemon manteve `NetworkSettings.Ports` nulos e não publicou portas no host. Para conservar o isolamento, frontend, API e Mailpit foram acessados pelo coordenador através de túneis SSH locais até os IPs privados dos contêineres; health HTTP 200 nas três rotas. Não houve acesso ou tráfego para a stack pública nem produção.

Após a execução, o `docker compose down --volumes --remove-orphans` removeu o projeto; a verificação encontrou zero contêineres, volumes e redes. Os quatro contêineres públicos mantiveram os mesmos IDs antes/depois e zero reinícios; PostgreSQL permaneceu `healthy`. O host ficou com 2.858.213.376 bytes de memória disponível e 28.374.126.592 bytes livres em disco. Os diretórios de staging T004/T005 foram removidos depois do teardown.

A evidência não cobre equipe/turma (`not-covered`), a consulta/aprovação de vínculo só tem prova E2E de API e a review humana de 25/11 continua sem registro. Portanto, T004/#521 permanece parcial; não atribuir aceite aos seis fluxos nem fechar a issue.
