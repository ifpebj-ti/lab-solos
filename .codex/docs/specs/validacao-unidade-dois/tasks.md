# Tarefas: Evidências e operação da Unidade 2

- Status: parcial — T001 e T003 bloqueadas; T002 concluída como investigação; T004 bloqueada; T005 concluída.
- PRD: `./prd.md`
- Especificação técnica: `./techspec.md`
- Atualizado em: 2026-12-01

## Ondas de execução
| Onda | Tarefas | Segurança |
|---|---|---|
| 1 | T001, T002, T003 | Caminhos independentes; recursos de avaliação e VM distintos |
| 2 | T004 | Depende da evidência da operação |
| 3 | T005 | Consolida as demais e as issues #518–#523 |

## T001 — Levantar manual por versão (#525)
- Status: bloqueada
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
- Status: bloqueada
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

## T004 — Rastrear seis fluxos (#521)
- Status: bloqueada
- Dependências: T003
- Paralela: não
- Requisitos: RF-001, RNF-001, RNF-003, CA-001
- Caminhos sob responsabilidade: `docs/entregas/unidade-2/fluxos.md`, `.codex/docs/specs/validacao-unidade-dois/evidencias/fluxos.md`

### Escopo e conclusão
Mapear seis fluxos, requisitos, resultados, issue, PR, teste, execução de CI e demonstração integrada com versão e dados sintéticos. Localizar review de 25/11 ou documentar lacuna e demo de recuperação efetiva.
### Plano TDD
Checagem inicial de ligações ausentes; preencher com fontes verificáveis; repetir percurso e registrar pendências.
### Validação
- `git diff --check`
- Percorrer links e observar demos integradas.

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
