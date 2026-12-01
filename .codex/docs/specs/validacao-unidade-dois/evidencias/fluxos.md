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

## Revisão

A tabela completa e os links versionados estão em [`docs/entregas/unidade-2/fluxos.md`](../../../../../docs/entregas/unidade-2/fluxos.md). A rechecagem `git diff --check` e a validação de destinos internos devem ser executadas pelo coordenador antes da PR.
