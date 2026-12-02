# Tarefas: Cobertura crítica e acessibilidade

- Status: parcial — T001–T006 concluídas; T007 documentada como parcial até avaliação humana assistiva.
- PRD: `./prd.md`
- Especificação técnica: `./techspec.md`
- Atualizado em: 2026-12-01
- As tasks exigem leitura do PRD, da especificação e das fontes históricas. O coordenador é o único editor deste arquivo.

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001 | Inventário estabelece contrato e recorte para os demais. |
| 2 | T002, T003 | Verificador Python e testes backend possuem arquivos distintos; não compartilham recursos mutáveis. |
| 3 | T004 | Testes frontend depois da definição do recorte. |
| 4 | T005 | Auditoria isolada após a execução parcial de T004; dependência funcional é T001, sem edição simultânea. |
| 5 | T006 | Integração da esteira somente após contrato e testes. |
| 6 | T007 | Integração e evidência assistiva dependem das demais. |

## T001 — Inventariar fluxos críticos e linha de base (#518)

- Status: concluída
- Dependências: nenhuma
- Paralela: não
- Requisitos: RF-001, RF-002, RNF-001, CA-001, CA-002
- Caminhos sob responsabilidade: `.codex/docs/specs/qualidade-critica-e-acessibilidade/inventario.json`, `.codex/docs/specs/qualidade-critica-e-acessibilidade/linha-base.md`

### Escopo e critérios de conclusão

Mapear os seis fluxos citados no PRD a arquivos de produção dos dois módulos e testes por comportamento, justificando fronteiras, código compartilhado e exclusões. Não escolher recorte apenas para satisfazer percentual. Usar lista explícita única por módulo/arquivo, com IDs de fluxos, testes e justificativa. Documentar cobertura inicial dos arquivos e identidade da execução, ou registrar impossibilidade sem inventar número. Inventário deve ser utilizável pelo verificador T002 e revisável.

### Plano TDD

- RED: inspeção objetiva lista fluxos, fontes e testes faltantes antes de preencher o inventário.
- GREEN: inventário completo e linha de base rastreável.
- REFACTOR: normalizar caminhos e remover duplicações mantendo a justificativa.

### Validação

- `python -m json.tool .codex/docs/specs/qualidade-critica-e-acessibilidade/inventario.json`
- `git diff --check`

## T002 — Validar cobertura crítica com contagens exatas (#518)

- Status: concluída
- Dependências: T001
- Paralela: sim
- Requisitos: RF-002, RNF-001, CA-002, CA-003
- Caminhos sob responsabilidade: `.github/scripts/check_critical_coverage.py`, `.github/scripts/tests/test_check_critical_coverage.py`, `.github/scripts/tests/fixtures/critical-coverage/**`

### Escopo e critérios de conclusão

Implementar verificador para o inventário e relatórios detalhados V8/Cobertura de uma mesma execução. Validar identidade SHA/run/tentativa proveniente de metadados confiáveis, caminho, duplicidade, contagem, ausência e denominador; normalizar caminhos sem permitir ambiguidade. Relatar resultados de arquivo/fluxo/módulo com contagens exatas e erro distinto para dados inválidos ou abaixo de 90%. Não alterar a verificação agregada existente. Os dados compartilhados não podem ser contados mais de uma vez no total do módulo.

### Plano TDD

- RED: testes com limiares 89,99/90, ausência, zero, arquivo duplicado e identidade divergente falham sem o novo verificador.
- GREEN: implementar a leitura, validação e cálculo com inteiros.
- REFACTOR: simplificar parser mantendo mensagens úteis e rejeição de entradas inválidas.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p 'test_check_critical_coverage.py' -v`
- `python -m unittest discover -s .github/scripts/tests -p 'test_check_coverage.py' -v`

## T003 — Cobrir decisões críticas do backend (#518)

- Status: concluída
- Dependências: T001
- Paralela: sim
- Requisitos: RF-001, RF-002, RNF-001, CA-001, CA-002
- Caminhos sob responsabilidade: `backend/Tests/**`

### Escopo e critérios de conclusão

Usar inventário e linha de base para ampliar testes comportamentais do backend nos ramos descobertos, inclusive falhas, recuperação e autorização. Não excluir arquivos do inventário para elevar o indicador. Produzir relatório de contagens da execução completa e registrar lacunas se a meta ainda não for atingida. Apenas testes sob responsabilidade; sinalizar necessidades de produção ao coordenador.

### Plano TDD

- RED: criar teste de regressão para falha real identificada ou caracterizar comportamento correto com lacuna; nunca quebrar produção para fabricar RED.
- GREEN: cobrir caminhos com dados sintéticos e assertivas comportamentais.
- REFACTOR: reduzir duplicações nas fixtures.

### Validação

- `dotnet test backend/Tests/Tests.csproj -c Release --collect:"XPlat Code Coverage"`
- `dotnet test backend/Tests/Tests.csproj -c Release --filter "FullyQualifiedName~Integration"`

## T004 — Cobrir decisões críticas do frontend (#518)

- Status: concluída
- Dependências: T001
- Paralela: não
- Requisitos: RF-001, RF-002, RNF-001, CA-001, CA-002
- Caminhos sob responsabilidade: `frontend/src/**/*.test.ts`, `frontend/src/**/*.test.tsx`, `frontend/src/test/**`

### Escopo e critérios de conclusão

Ampliar testes de comportamento do recorte frontend para decisões, erros, recuperação e permissões; sem exclusões oportunistas. Gerar relatório e comparar com a linha de base. Registrar qualquer componente restante abaixo da meta e informar se alterações de produção forem necessárias.

### Plano TDD

- RED: reproduzir falha real ou criar caracterização para comportamento correto sem cobertura.
- GREEN: testes realistas com mocks de fronteira e dados sintéticos.
- REFACTOR: simplificar fixtures sem perder os caminhos relevantes.

### Validação

- `npm --prefix frontend run test -- --run --coverage`
- `npm --prefix frontend run lint`

## T005 — Reproduzir e corrigir achados Axe (#522)

- Status: concluída
- Dependências: T001
- Paralela: não
- Requisitos: RF-003, RNF-002, CA-004
- Caminhos sob responsabilidade: `frontend/e2e/design-support.ts`, `frontend/e2e/design-system.spec.ts`, `frontend/e2e/design-pilots.spec.ts`, `frontend/src/**`, `.codex/docs/specs/qualidade-critica-e-acessibilidade/axe.md`

### Escopo e critérios de conclusão

Consultar matriz histórica T029 e T016. Reproduzir cada contraste/nome nas superfícies e estados originais e avaliar jornadas principais em móvel e desktop. Registrar telas, perfis, larguras, regra, seletor, gravidade e resultado sanitizado; corrigir achados reproduzíveis e adicionar assertivas que falhem em sua regressão. Não declarar resolvido sem execução. Manter erros não corrigidos explicitamente identificados.

### Plano TDD

- RED: executar assertiva Axe específica no estado afetado e registrar falha real; se já corrigido, caracterizar e registrar evidência.
- GREEN: correção mínima em nomes/contraste e regressão verde.
- REFACTOR: consolidar seletores e estilos preservando a cobertura e sem desabilitar regra genericamente.

### Validação

- `npm --prefix frontend run test:e2e -- --project=ui design-system.spec.ts design-pilots.spec.ts`
- `npm --prefix frontend run test -- --run`
- `npm --prefix frontend run lint`
- `npm --prefix frontend run build`

## T006 — Integrar verificação crítica e regressões à CI (#518)

- Status: concluída
- Dependências: T002, T003, T004, T005
- Paralela: não
- Requisitos: RF-002, RF-003, RNF-001, CA-002, CA-003, CA-004
- Caminhos sob responsabilidade: `.github/workflows/container-ci.yml`, `.github/scripts/tests/test_container_ci_workflow.py`, `frontend/vite.config.ts`, `.codex/docs/specs/qualidade-critica-e-acessibilidade/operacao.md`

### Escopo e critérios de conclusão

Adicionar relatório V8 detalhado e execução do verificador na CI pré-merge, usando artefatos das mesmas execuções e retendo identidade; manter gate agregado e HTML. Incluir regressão Axe em job apropriado e documentação de reprodução. Verificar não executar em dados reais. Se infraestrutura de navegador for indisponível, registrar falha; não afirmar proteção remota apenas pela definição YAML.

### Plano TDD

- RED: teste de contrato da esteira exige relatórios detalhados, identidade e execução pré-merge; falha no workflow anterior.
- GREEN: configurar jobs e publicação coerente de artefatos e reproduzir localmente.
- REFACTOR: evitar duplicar instalação e preservar gate existente.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p 'test_container_ci_workflow.py' -v`
- `npm --prefix frontend run test -- --run --coverage`
- `git diff --check`

## T007 — Validar integração e navegação assistiva (#522)

- Status: parcial — automação não observou a fala do Narrator; falta avaliação humana em ambiente observável.
- Dependências: T006
- Paralela: não
- Requisitos: RF-002, RF-004, RNF-001, RNF-002, CA-002, CA-005
- Caminhos sob responsabilidade: `.codex/docs/specs/qualidade-critica-e-acessibilidade/aceite.md`

### Escopo e critérios de conclusão

Executar e registrar avaliação real de teclado e leitor de tela, identificando software, tela, estado, perfil e viewport, além de foco e diálogos. Registrar CI e artefato com SHA, execução/tentativa e antes/depois para cobertura crítica, indicadores por componente e gate agregado separado. Se qualquer ferramenta, 90% ou execução remota estiver indisponível, registrar pendência e não declarar aceite atendido. Não simular observação humana.

### Plano TDD

- RED: checklist objetiva identifica evidências faltantes antes da execução.
- GREEN: preencher somente observações e resultados reais verificáveis.
- REFACTOR: conferir consistência de identidades, links e sanitização.

### Validação

- `npm --prefix frontend run test:e2e -- --project=ui design-system.spec.ts design-pilots.spec.ts`
- `git diff --check`
- Inspeção manual real por teclado e leitor de tela e consulta do artefato da CI.

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|

| 2026-11-30 | T001 | Concluída | JSON, caminhos e seis fluxos validados; CI 46493200050: frontend 518/646 | Backend por arquivo pendente; Project em andamento. |

| 2026-11-30 | T002 | Concluída | RED script ausente; 6 testes novos e 8 existentes verdes | Sidecars e artefatos reais aguardam T006. |

| 2026-11-30 | T003 | Bloqueada | 40 testes de caracterização passaram com SDK 8.0.425; suíte ampla incompleta | SDK fixado 8.0.428 e Docker ausentes; 90% não comprovados. |

| 2026-11-30 | T004 | Bloqueada | 1.177 testes passaram; recorte frontend 529/646 (81,89%) | 90% não alcançados; T005 replanejada pois não depende funcionalmente da meta. |

| 2026-11-30 | T003 (retomada) | Bloqueada | 57 testes direcionados passaram; cobertura crítica backend 569/1390 (40,94%), ante 495/1390 (35,61%) | Suíte ampla: 689 passaram e 487 falharam; todas as falhas são `DockerUnavailableException` em `npipe://./pipe/docker_engine`; meta 90% permanece pendente. |

| 2026-11-30 | T004 (retomada) | Concluída | 165 arquivos/1194 testes passaram; cobertura crítica frontend 584/646 (90,40%), acima de 582 necessários | Dez arquivos de teste; sem código de produção; Frontend quality passou no run 46530563785. |

| 2026-11-30 | T003 (final antes da expansão) | Bloqueada | 765 testes passaram; cobertura crítica backend 742/1390 (53,38%), ante 495/1390 (35,61%); +247 branches | 487 falhas `DockerUnavailableException` em `npipe://./pipe/docker_engine`. Artefato remoto: 1.227/1.390 (88,27%); a validação inicial também rejeitou a fonte branchless ProductStockAlertRule.cs. |
| 2026-11-30 | T003 (expansão) | Em andamento | 75/75 testes direcionados passaram sem Docker; `git diff --check` passou | +24 arcos estimados em PasswordRecovery/ProdutosController e +11 em LoanReturnService sobre o artefato remoto base; projeção 1.262/1.390 (90,79%) ainda precisa ser confirmada no novo run, pois a Cobertura local é Windows e a base é Linux. |

| 2026-12-01 | T003 | Concluída | Artefato crítico do run 46541850812: backend 1.258/1.390 (90,50%); frontend 584/646 (90,40%); cinco grupos de testes afetados 53/53 verdes | Coverage policy passou na tentativa 1; CI foi concluída com sucesso na tentativa 2 após reexecução do Browser security E2E. A fonte branchless `ProductStockAlertRule.cs` foi marcada não aplicável sem reduzir o limiar. |

| 2026-11-30 | T005 | Concluída | 9 achados reproduzidos; 31/31 E2E Axe verdes, 2 temas × 2 larguras | Leitor de tela fica pendente em T007. |

| 2026-11-30 | T006 | Concluída | RED contract; 15 testes CI, 6 checker, YAML verde | No run 46530563785, Frontend e Backend quality passaram; Coverage policy parou na classe branchless ProductStockAlertRule.cs. Correção explícita sem mudança do limiar foi validada no run 46541850812. |

| 2026-11-30 | T007 | Bloqueada | 31 E2E passaram após iniciar Vite; axe e teclado automáticos OK; cobertura crítica frontend/backend aprovada no run 46541850812 | Narrator presente sem sessão observada; uma sessão humana com Narrator continua pendente. |
| 2026-12-01 | T007 | Bloqueada | Run 46541850812 success; cobertura crítica frontend 90,40% e backend 90,50%; ver aceite.md | Narrator iniciado, mas automação não observou a fala; não houve avaliação humana de teclado/leitor de tela. Issue #522 permanece aberta. |
| 2026-12-02 | T007 | Parcial | Navegação automatizada por teclado observada; ver aceite.md | O Narrator não pôde ser inspecionado por diferença de integridade Windows. Falta avaliação humana que confirme anúncios e foco nos perfis/telas exigidos; #522 permanece aberta. |
