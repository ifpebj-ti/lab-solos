# Evidência de rastreabilidade dos fluxos — issue #521 / T004

- Data da verificação: 2026-11-30
- Responsável: `nathannmvr`
- Revisão consultada: `264a9354ec4dd97e450778ac02f1f1c107cdebe2`
- CI de referência: [Container CI 46493200050](https://github.com/ifpebj-ti/lab-solos/actions/runs/46493200050), conclusão `success`, SHA `264a9354ec4dd97e450778ac02f1f1c107cdebe2`.
- Issue: [#521](https://github.com/ifpebj-ti/lab-solos/issues/521), aberta e atribuída a `nathannmvr`.
- Project #41: item `PVTI_lADOCHXT-84BDe_FzhNMEtw`, status `In Progress` confirmado pela leitura GraphQL do item e assignee `nathannmvr`.
- TDD documental: verificação inicial confirmou ausentes `docs/entregas/unidade-2/fluxos.md` e esta evidência. O critério da issue requer demos frontend+API+persistência com versão; não existe teste automatizado que possa fabricar essa observação. A checagem objetiva falha inicialmente pela ausência do índice; o GREEN desta etapa é a matriz versionada com resultados pendentes explícitos.

## Fontes consultadas

O README define os seis fluxos e referencia o Project #41 e o site de apresentações. Os PRDs listados no índice fornecem requisitos e critérios. As referências de teste apontam para artefatos existentes no commit de base. O workflow `container-ci.yml` tem gatilho pré-merge para PR em `develop`; a execução remota desta branch está vinculada à [PR #528](https://github.com/ifpebj-ti/lab-solos/pull/528); consulte o estado atualizado no índice de validação. Não foi encontrado PR específico associado a cada fluxo nas fontes relacionadas ao issue. O vínculo comum é a [PR #528](https://github.com/ifpebj-ti/lab-solos/pull/528).

## Impedimentos observados

1. T003 (#526) está bloqueada: o health público respondeu 200, mas SSH expirou, a chamada OCI não retornou e Docker não estava disponível. Não há evidência de versão implantada, logs, deploy, reinício ou demo integrada.
2. As apresentações versionadas de 04/11 (fluxos 1–2), 11/11 (fluxo 3) e 18/11 (fluxo 4) foram localizadas no repositório público LabOn-Presentation. Seus roteiros dizem que as capturas usam frontend local e API sintética em memória; servem como demonstração visual, não como prova de integração ou persistência.
3. A busca local por registro de review de 25/11 e demo integrada não encontrou evidência datada. O site geral de apresentações não basta para afirmar que a review ocorreu.
4. A linha de base CI 46493200050 comprova somente a revisão `264a935`; os testes/alterações desta PR precisam de execução pré-merge própria.

Por causa desses pontos, o mapeamento é útil para navegação, mas RF-001/CA-001 e T004 permanecem **bloqueados para aceite integrado** até a evidência real de demo e review de recuperação. Não registrar critérios como aprovados por existir um arquivo de teste.

## Revisão

A tabela completa e os links versionados estão em [`docs/entregas/unidade-2/fluxos.md`](../../../../../docs/entregas/unidade-2/fluxos.md). A rechecagem `git diff --check` e a validação de destinos internos devem ser executadas pelo coordenador antes da PR.
