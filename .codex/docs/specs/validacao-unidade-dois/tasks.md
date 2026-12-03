# Tarefas: Evidências e operação da Unidade 2

- Status: parcial — T001–T005 documentadas; T004 concluída na branch da PR #536 com seis demos integradas, artefatos versionados e alternativa de recuperação datada para a review não localizada de 25/11; T006 concluída como minuta interna não aprovada; T007 depende de avaliação humana com leitor de tela.
- PRD: `./prd.md`
- Especificação técnica: `./techspec.md`
- Atualizado em: 2026-12-02

## Ondas de execução
| Onda | Tarefas | Segurança |
|---|---|---|
| 1 | T001, T002, T003 | Caminhos independentes; recursos de avaliação e VM distintos |
| 2 | T004, T006 | T004 depende da evidência de operação; T006 depende do inventário institucional. Caminhos sem sobreposição. |
| 3 | T005 | Consolida as demais e as issues #518–#523 |

## T001 — Levantar manual por versão (#525)
- Status: concluída com dispensa explícita de sessão humana para a Unidade 2
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-003, RNF-001, RNF-003, CA-003
- Caminhos sob responsabilidade: `.codex/docs/specs/validacao-unidade-dois/evidencias/manual.md`, `docs/manual/**`

### Escopo e conclusão
Revisar onze jornadas por perfil e versão, validar fontes e Wiki e registrar sessões ou dispensa comprovada; não afirmar autonomia sem evidência. Alterar manual somente onde houver defasagem observada; não publicar Wiki sem revisão da fonte.
### Plano TDD
Verificação objetiva inicial de versões e correspondência; corrigir lacunas observadas; repetir validadores. Não é mudança de comportamento.
### Validação
- `python -m unittest discover -s .github/scripts/tests -p "test_delivery_docs*.py" -v`
- Conferência de `docs/manual/manual.json` e Wiki.

## T002 — Investigar aviso institucional (#524)
- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-002, RNF-001, RNF-002, CA-002
- Caminhos sob responsabilidade: `.codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md`, `frontend/src/pages/CreateAccount*`, `frontend/src/routes*`, `frontend/src/pages/Privacy*`, `docs/privacidade/**`

### Escopo e conclusão
Inventariar tratamento e buscar fontes institucionais de responsáveis, retenção, canal e aprovação. Implementar aviso e ligação somente com fatos verificáveis e aprovação efetiva; registrar lacunas externas se ausentes.
### Plano TDD
Teste falho de acesso anônimo e navegação por teclado, implementação mínima e refatoração. Inventário documental usa verificação objetiva inicial.
### Validação
- `npm --prefix frontend run test -- --run`
- `npm --prefix frontend run lint`
- `npm --prefix frontend run build`

## T003 — Ensaiar operação da VM (#526)
- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-004, RNF-001, RNF-003, CA-004
- Caminhos sob responsabilidade: `.codex/docs/specs/validacao-unidade-dois/evidencias/operacao.md`, `infra/oci/README.md`

### Escopo e conclusão
Consultar produção somente em leitura; ensaiar deploy e reinício em ambiente preparado, registrar versão, saúde, serviços, logs sanitizados e gestão. Registrar limites de acesso e critério de painel não verificado.
### Plano TDD
Verificação objetiva inicial das evidências ausentes, ensaio e rechecagem; sem teste comportamental de produção previsto.
### Validação
- `git diff --check`
- Comandos de leitura e ensaio registrados com resultados sanitizados.

## T004 — Rastrear seis fluxos e publicar demos integradas (#521)
- Status: concluída; integrada em `develop` pela PR #536 e promovida pela PR #538 — os seis casos integrados passaram, as capturas/manifesto foram inspecionados e versionados, e a lacuna de 25/11 aponta para a demo de recuperação executada em 02/12/2026.
- Dependências: T003
- Paralela: sim
- Requisitos: RF-001, RNF-001, RNF-003, CA-001
- Caminhos sob responsabilidade: `docs/entregas/unidade-2/fluxos.md`, `.codex/docs/specs/validacao-unidade-dois/evidencias/fluxos.md`, `frontend/e2e/demos/unidade-dois/**`

### Escopo e conclusão
Mapear seis fluxos, requisitos, resultados, issue, PR, teste, execução de CI e demonstração integrada com versão e dados sintéticos. Produzir artefatos reproduzíveis de demonstração usando a pilha E2E real quando os fluxos forem cobertos; localizar review de 25/11 ou documentar lacuna e demo visual de recuperação efetiva. Não descrever mock/UI isolada como integração.
### Plano TDD
Checagem inicial de ligações ausentes; preencher com fontes verificáveis; repetir percurso e registrar pendências.
### Validação
- `git diff --check`
- Percorrer links e observar os artefatos integrados publicados; registrar individualmente cobertura e lacunas.

## T005 — Consolidar checklist final (#527)
- Status: concluída
- Dependências: T001, T002, T003, T004
- Paralela: não
- Requisitos: RF-005, RNF-003, CA-005
- Caminhos sob responsabilidade: `docs/entregas/unidade-2/validacao.md`, `README.md`

### Escopo e conclusão
Consolidar cada critério e pendência das issues #518–#527, versão, data, responsável, fontes de bugs e vulnerabilidades, CI e acesso pelo perfil avaliador ou alternativa aprovada. Não declarar pendências como aceitas.
### Plano TDD
Verificar inicialmente ausência de índice; criar inventário rastreável e repetir validação de links e acesso. Tarefa documental.
### Validação
- `git diff --check`
- `python -m unittest discover -s .github/scripts/tests -p "test_delivery_docs*.py" -v`

## T006 — Preparar aviso de privacidade rastreável (#524)
- Status: concluída como rascunho interno; publicação e fechamento da issue continuam bloqueados por confirmação institucional.
- Dependências: T002
- Paralela: sim
- Requisitos: RF-002, RNF-001, RNF-002, CA-002
- Caminhos sob responsabilidade: `.codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md`, `docs/privacidade/aviso-rascunho.md`, `frontend/src/pages/CreateAccount*`, `frontend/src/routes*`, `frontend/src/pages/Privacy*`, testes de privacidade no frontend

### Escopo e conclusão
Conferir fontes oficiais atuais para encarregado/canal, relacionar categorias, finalidades e prazos observáveis ao inventário técnico e produzir rascunho claramente não aprovado para revisão institucional. Implementar/publicar no cadastro somente se controlador, retenção efetiva e aprovação do conteúdo estiverem comprovados; caso contrário, deixar a publicação bloqueada e registrar o pedido objetivo de confirmação. Nunca inventar fatos nem apresentar rascunho como aviso oficial.
### Plano TDD
Para UI pública aprovada: RED com teste anônimo de rota/link e navegação por teclado; GREEN com a página e referência; REFACTOR mantendo testes. Se depender de aprovação ainda ausente, usar verificação documental objetiva que falhe pelos campos sem fonte/aprovação.
### Validação
- `npm --prefix frontend run test -- --run`
- `npm --prefix frontend run lint`
- `npm --prefix frontend run build`
- `git diff --check`

## Log de execução
| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|


| 2026-11-30 | T003 | Bloqueada | HTTP 200; SSH expirou, OCI não retornou, Docker indisponível | Ver evidências/operacao.md; sem ensaio ou logs. |

| 2026-11-30 | T001 | Bloqueada | 72 testes manual e 24 documentais verdes com 3 skips; ver evidências/manual.md | Wiki divergente, versão atual e autonomia sem ensaio. |

| 2026-11-30 | T002 | Bloqueada | Inventário e 13 fontes em evidências/privacidade.md | Canal geral IFPE localizado; controlador e aplicabilidade ao LabOn, retenção aprovada e anuência ainda pendentes. |

| 2026-11-30 | T005 | Concluída | Índice validado; PR pública HTTP 200; execução documental local 24 testes aprovados e 1 ignorado por Docker indisponível | Run 46541850812 concluiu com sucesso na tentativa 2; cobertura crítica ≥90% em ambos os módulos e Browser security E2E passaram após reexecução. Critérios humanos/operacionais permanecem explicitamente pendentes. |
| 2026-11-30 | T004 | Bloqueada | Matriz dos 6 fluxos e links internos válidos | Demos e review de 25/11 pendentes; ver evidências/fluxos.md. |
| 2026-12-01 | T003 (retomada) | Bloqueada | OCI falhou no preflight local; SSH/health expiraram; sem daemon Docker; suíte documental 24 testes aprovados e 1 ignorado após configurar `core.autocrlf=false` somente no processo | Nenhuma alteração de produção. Ver retomada em evidências/operacao.md; item #526 permanece `In Progress`. |

| 2026-12-01 | T001 | Bloqueada | Fonte e links revisados; ver evidências/manual.md | A Wiki continua dessincronizada, as 11 jornadas não foram percorridas na versão servida e não há dispensa da Unidade 2 registrada. Issue #525 aberta. |
| 2026-12-01 | T002 | Concluída (investigação) | Inventário técnico e fontes institucionais em evidências/privacidade.md; validação documental e diff passaram | Controlador aplicável, retenção efetiva, canal aprovado e conteúdo dependem de confirmação institucional. Issue #524 continua aberta. |
| 2026-12-01 | T003 | Bloqueada | API OCI autenticada; duas instâncias RUNNING; regra de SSH temporária removida; SSH a labon-prod expirou; ver evidências/operacao.md | Nenhum deploy ou ensaio em produção; não há ambiente isolado. Issue #526 aberta. |
| 2026-12-01 | T004 | Bloqueada | Índice e matriz de seis fluxos atualizados; links internos validados; ver evidências/fluxos.md | PR #528 e run 46541850812 comprovam a CI, mas não demonstram frontend/API/persistência integrados nem review de 25/11. Issue #521 aberta. |
| 2026-12-02 | T003 | Em andamento | Acesso SSH somente leitura ao `labon-prod`; imagens 2.7.4, PostgreSQL saudável, SQLSTATE 23505 sanitizado; amostra do host registrada em evidências/operacao.md | Backend em ciclo de reinício. Falta ensaio isolado de deploy/reinício/demo e confirmação do critério de painel; nenhuma alteração ou carga em produção. |
| 2026-12-02 | T001 | Concluída com dispensa humana | `check_manual.py` passou; testes documentais 24 passaram e 3 foram ignorados por ausência de clone Wiki nos fixtures; sincronização gerada e verificada; Wiki `d9c80a7` | Dispensa de 24/11 aplicada à Unidade 2 conforme autorização do responsável. A tabela registra resultado estrutural por jornada, sem afirmar autonomia observada ou êxito funcional. |
| 2026-12-02 | T003 | Concluída | Compose E2E sintético com config oficial validada; startup saudável, reinício e health pós-restart passaram; teardown verificado; `git diff --check` passou | Versão 2.9.0; zero portas publicadas, redes internas, caps de CPU/memória; stack pública sem alteração e produção somente leitura. Sem demonstração funcional dos seis fluxos; ver evidências/operacao.md. |
| 2026-12-02 | T004 | Bloqueada/parcial | Container CI run [46862259130](https://github.com/ifpebj-ti/lab-solos/actions/runs/46862259130), SHA `af48cea`; job Authentication E2E passou, 259 aprovados no agregado; links locais 60/60 resolvidos; `git diff --check` passou | Stack E2E Compose efêmera com Postgres e seed sintético, projetos `real`/`ui`; não há artefato visual. Sem demo integrada publicável dos seis fluxos, E2E dedicado a equipe/turma ou registro da review de 25/11. Ver evidências/fluxos.md. |
| 2026-12-02 | T004 | Em andamento | Revisão do escopo para artefatos reproduzíveis integrados | Agente verifica cobertura real e gera demos/relatório apenas para fluxos observados. |
| 2026-12-02 | T006 | Concluída como rascunho interno | Aviso de privacidade e inventário técnico rastreáveis preparados | Não publicar nem fechar #524 até confirmar controlador, retenção efetiva, canal aplicável e aprovação institucional. |
| 2026-12-02 | T004 | Parcial; cinco casos passaram | Execução limpa em 2026-12-02T18:05:01Z, runner SHA `da2e041d40c4a7ddba24eaa1d44066a9bd656926`, aplicação 2.9.0; manifesto e capturas em `docs/entregas/unidade-2/evidencias/demo-t004-2026-12-02/`; 13 testes unitários do runner/seed passaram, build frontend passou | Acesso/cadastro, empréstimo/devolução, materiais/estoque, consulta API e credenciais passaram. Equipe/turma permanece `not-covered`; a consulta não produz visual. Review de 25/11 continua sem comprovação; issue #521 permanece aberta. Pilha E2E sintética e isolada; nenhuma alteração/tráfego na stack pública. |
| 2026-12-02 | T004 | Concluída na branch da PR #536 | [Container CI run 46948189290](https://github.com/ifpebj-ti/lab-solos/actions/runs/46948189290), head `0571f68`, passou Authentication E2E e os seis casos UI/API/PostgreSQL. O [manifesto e evidências](../../../../docs/entregas/unidade-2/evidencias/demo-t004-2026-12-02-ci-46948189290/README.md) registram a versão 2.9.0, perfis e capturas/vídeos; hashes e tamanhos conferidos. | Review de 25/11 não localizada; demo de recuperação datada de 02/12/2026. O critério alternativo está documentado nesta PR; a issue #521 aguarda merge em `develop`. |

| 2026-12-03 | T003 (#526) | Concluída/reconciliada | Ensaios de 02/12 na VM pública e leitura sanitizada de labon-prod; seis demos integradas na PR #536; checklist 17.2 não nomeia painel | Distinção explícita entre labon-recovery-20261014 (DNS público) e labon-prod; backend de labon-prod permaneceu em crash-loop registrado, sem alteração. |
