# Tarefas: Observabilidade e teste de carga

- Status: parcial — T001–T004 concluídas; T005 bloqueada, sem laboratório isolado para medir observabilidade e carga (#519, #520).
- PRD: `./prd.md`
- Especificação técnica: `./techspec.md`
- Atualizado em: 2026-12-01

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002 | Backend e cenários de carga têm caminhos independentes. |
| 2 | T003, T004 | Overlay consome contrato de T001; CI consome contratos de T002; caminhos independentes. |
| 3 | T005 | Operação e evidências dependem de instrumentação, cenários e overlay. |

## T001 — Instrumentar requisições e correlação segura (#519)

- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RF-002, RNF-001, RNF-002, CA-001, CA-002, CA-006
- Caminhos sob responsabilidade: `backend/LabSolos-Server-DotNet8/**`, `backend/Tests/**`

### Escopo
Ler PRD e especificação; implementar instrumentação desativável e exportação de métricas e spans com filtragem explícita de atributos e correlação entre cabeçalho, auditoria e logs. Não confiar em IDs externos nem expor dados sensíveis. Não mudar o contrato funcional quando o coletor está indisponível.

### Critérios de conclusão
Há teste de integração para correlação, sanitização e indisponibilidade do coletor e para contagem/duração/status; qualquer limitação fica explícita. Usar versões de dependências compatíveis com .NET 8 e fixadas no projeto.

### Plano TDD
- RED: escrever testes exigindo igualdade de identificadores e exportação filtrada, reproduzir falha.
- GREEN: implementar caminho mínimo e dependências necessárias.
- REFACTOR: centralizar política de atributos sem perder testes.

### Validação
- `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~Observability`
- `dotnet test backend/Tests/Tests.csproj`

## T002 — Criar cenários k6 limitados e testáveis (#520)

- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-004, RNF-001, RNF-002, CA-004, CA-006
- Caminhos sob responsabilidade: `infra/testing/load/**`, `.github/scripts/tests/test_load_scenarios.py`

### Escopo
Criar scripts k6 de leitura com URL explícita, limites de VUs e duração, interrupção por erros e autorização explícita para destino não local. Não registrar credenciais; documentar pré-condições e como gerar resumo por cenário. Não disparar carga real nesta tarefa.

### Critérios de conclusão
Casos de configuração inválida, limites e vazamento de segredos têm testes; comandos reproduzíveis e uso de dados sintéticos estão descritos.

### Plano TDD
- RED: teste de contrato falha para arquivo ausente e configurações inseguras.
- GREEN: implementar validações e cenários mínimos.
- REFACTOR: simplificar configuração mantendo limites verificáveis.

### Validação
- `python -m unittest discover -s .github/scripts/tests -p test_load_scenarios.py -v`
- `k6 inspect infra/testing/load/scenarios.js` quando k6 estiver instalado; registrar ausência caso contrário.

## T003 — Preparar consulta restrita de métricas e traces (#519)

- Status: concluída
- Dependências: T001
- Paralela: sim
- Requisitos: RF-001, RF-002, RF-003, RNF-001, CA-001, CA-002, CA-003
- Caminhos sob responsabilidade: `infra/observability/**`, `.github/scripts/tests/test_observability_stack.py`

### Escopo
Adicionar overlay isolado de coleta e consulta conforme techspec, com versões fixas, autenticação, acesso por loopback e SSH, retenção de sete dias, limites de recursos, filtro e métricas de host. Não publicar portas de coleta e não montar socket Docker. Documentar implantação, exclusões, rollback e diagnóstico.

### Critérios de conclusão
Testes de contrato provam limites e exposição restrita; configuração não contém credenciais; execução controlada permanece para T005.

### Plano TDD
- RED: teste de configuração falha para exposição pública/ausência de retenção.
- GREEN: criar overlay e configuração mínima restrita.
- REFACTOR: consolidar valores seguros e documentar.

### Validação
- `python -m unittest discover -s .github/scripts/tests -p test_observability_stack.py -v`
- `docker compose -f infra/observability/compose.yml config --quiet` com variáveis de exemplo não secretas documentadas.

## T004 — Garantir verificações pré-merge dos contratos (#520)

- Status: concluída
- Dependências: T002
- Paralela: sim
- Requisitos: infraestrutura para RF-004, RNF-001, RNF-002, CA-004 e CA-006
- Caminhos sob responsabilidade: `.github/workflows/container-ci.yml`, `.github/scripts/tests/test_observability_ci.py`

### Escopo
Confirmar cobertura do job existente para testes Python e incluir gate de contratos de carga e observabilidade em PR para develop se não estiverem cobertos; não executar carga real contra ambiente público.

### Critérios de conclusão
Testes verificam gatilhos e comandos, incluindo execução dos contratos de T003 quando presentes; falha não é mascarada.

### Plano TDD
- RED: teste de contrato do workflow falha se os testes não forem executados em PR.
- GREEN: adicionar gate explícito ou demonstrar que já existe (caracterização).
- REFACTOR: remover duplicação sem enfraquecer proteção.

### Validação
- `python -m unittest discover -s .github/scripts/tests -p test_observability_ci.py -v`
- `python -m unittest discover -s .github/scripts/tests -p test_load_scenarios.py -v`

## T005 — Executar ensaio integrado e publicar evidência sanitizada (#519)

- Status: bloqueada
- Dependências: T001, T002, T003, T004
- Paralela: não
- Requisitos: RF-001, RF-002, RF-003, RF-004, RF-005, RNF-001, RNF-002, CA-001, CA-002, CA-003, CA-004, CA-005, CA-006
- Caminhos sob responsabilidade: `.codex/docs/specs/observabilidade-e-carga/evidencias/**`

### Escopo
Confirmar isolamento e capacidade da VM/ambiente, versão, dados sintéticos e limites de interrupção antes de ativar stack e ensaiar carga; usar acesso OCI/SSH disponível. Registrar acesso negado, retenção, variação de métricas, trace/log correlacionados e, para cada cenário, volume, p95, erros, recursos e intervalo. Analisar gargalos com evidências e limites.

### Critérios de conclusão
Relatório contém resultados reais e sanitizados, comandos reproduzíveis sem segredos e recomendações proporcionais. Ambiente inseguro, capacidade insuficiente ou ausência de acesso impede execução e deve ser relatado como bloqueio; dados simulados não substituem a evidência.

### Plano TDD
- RED: checklist de evidência identifica campos e medições ausentes antes do ensaio.
- GREEN: executar e preencher somente resultados observados.
- REFACTOR: revisar sanitização e rastreabilidade dos intervalos.

### Validação
- `python -m unittest discover -s .github/scripts/tests -p test_observability_stack.py -v`
- `python -m unittest discover -s .github/scripts/tests -p test_load_scenarios.py -v`
- Repetir os comandos reais documentados pelo cenário e registrar saída agregada, versão e intervalo.

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|

| 2026-11-30 | T002 | Concluída | RED arquivos ausentes; 5 testes e k6 inspect passaram | Nenhuma carga executada. |

| 2026-11-30 | T004 | Concluída | 3 testes de caracterização CI e 5 de carga verdes | Workflow existente cobre contratos no PR. |

| 2026-11-30 | T001 | Concluída | RED divergência; 2 testes de integração verdes com SDK 8.0.428; NuGet vulneráveis: nenhum | Acesso/ensaio operacional permanece em T005. |

| 2026-11-30 | T003 | Concluída | 8/8 contratos de stack; `docker compose config --quiet`; README, referências e diff validados | Nenhum container iniciado; validação de configuração não comprova serviço ativo. |

| 2026-11-30 | T005 | Bloqueada | Configuração e testes locais disponíveis; CLI OCI 3.94.0 identificada | API OCI não respondeu em 15 s, SSH à VM expirou e daemon Docker local indisponível; sem métricas, traces, carga real ou publicação. Ver `evidencias/T005.md`. |
| 2026-12-01 | T005 | Bloqueada | Evidências/T005.md; 8 testes de stack, 5 de cenários e `docker compose config --quiet` passaram | Docker daemon local e k6 ausentes; SSH a `labon-prod` expirou; regra `/32` removida; nenhuma carga foi enviada à produção. Critérios de medição das issues #519 e #520 continuam sem evidência. |
