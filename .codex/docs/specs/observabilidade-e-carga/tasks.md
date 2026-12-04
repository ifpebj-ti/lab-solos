# Tarefas: Observabilidade e teste de carga

- Status: T001–T009 concluídas. T007 validou telemetria persistente no host público; #519 foi concluída e fechada após a promoção a main em 2026-12-04. #520 mantém evidência sintética limitada.
- PRD: `./prd.md`
- Especificação técnica: `./techspec.md`
- Atualizado em: 2026-12-04

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002 | Backend e cenários de carga têm caminhos independentes. |
| 2 | T003, T004 | Overlay consome contrato de T001; CI consome contratos de T002; caminhos independentes. |
| 3 | T006 | Monta um laboratório CI efêmero sobre a stack sintética e os contratos existentes. |
| 4 | T005 | Executa a medição controlada no laboratório de T006 e consolida evidência sanitizada. |
| 5 | T008, T009 | Ajusta o deploy automático para preservar a stack e a configuração OTLP antes da validação operacional de T007. |
| 6 | T007 | Aplica e valida no host público as correções do deploy e a persistência operacional. |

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

## T005 — Executar ensaio integrado e publicar evidência sanitizada (#519, #520)

- Status: concluída — CI e ensaio sintético no host OCI registrados; nenhuma carga na aplicação pública. O trace só ficou consultável durante o laboratório efêmero.
- Dependências: T001, T002, T003, T004, T006
- Paralela: não
- Issues: #519, #520.
- Requisitos: RF-001, RF-002, RF-003, RF-004, RF-005, RNF-001, RNF-002, CA-001, CA-002, CA-003, CA-004, CA-005, CA-006
- Caminhos sob responsabilidade: `.codex/docs/specs/observabilidade-e-carga/evidencias/T005.md`, `.github/scripts/run_observability_load_lab.py`, `.github/scripts/tests/test_observability_load_lab.py`, `docker-compose-observability-lab.yml`, `infra/testing/load/README.md`

### Escopo
Confirmar isolamento e capacidade da VM/ambiente, versão, dados sintéticos e limites de interrupção antes de ativar stack e ensaiar carga; usar acesso OCI/SSH disponível. Adaptar o relatório sanitizado para identificar separadamente CI e medição do host OCI, limitar os serviços sintéticos e executar k6 como processo host para alcançar somente os encaminhamentos de loopback. Registrar acesso negado, retenção, variação de métricas, trace com duração/etapas correlacionado com log e, para cada cenário, volume, p95, erros, recursos e intervalo. Analisar gargalos com evidências e limites; nenhuma métrica do ensaio será atribuída à aplicação pública.

### Critérios de conclusão
Relatório contém resultados reais e sanitizados, comandos reproduzíveis sem segredos e recomendações proporcionais. Ambiente inseguro, capacidade insuficiente ou ausência de acesso impede execução e deve ser relatado como bloqueio; dados simulados não substituem a evidência.

### Plano TDD
- RED: checklist de evidência identifica campos e medições ausentes antes do ensaio.
- GREEN: executar e preencher somente resultados observados.
- REFACTOR: revisar sanitização e rastreabilidade dos intervalos.

### Validação
- `python -m unittest discover -s .github/scripts/tests -p test_observability_stack.py -v`
- `python -m unittest discover -s .github/scripts/tests -p test_load_scenarios.py -v`
- `python -m unittest discover -s .github/scripts/tests -p test_observability_load_lab.py -v`
- `python -m py_compile .github/scripts/run_observability_load_lab.py`
- `docker compose --env-file .env.example --env-file infra/observability/.env.example -f docker-compose-e2e.yml -f infra/observability/compose.yml -f docker-compose-observability-lab.yml config --quiet`
- Repetir os comandos reais documentados pelo cenário e registrar saída agregada, versão e intervalo.

## T006 — Preparar laboratório isolado de observabilidade e carga em CI (#519, #520)

- Status: concluída
- Dependências: T001, T002, T003, T004
- Paralela: não
- Requisitos: RF-001, RF-002, RF-003, RF-004, RF-005, RNF-001, RNF-002, CA-001, CA-002, CA-003, CA-004, CA-005, CA-006
- Caminhos sob responsabilidade: `.github/workflows/observability-load-lab.yml`, `docker-compose-observability-lab.yml`, `.github/scripts/run_observability_load_lab.py`, `.github/scripts/tests/test_observability_load_lab.py`, `infra/testing/load/README.md`, `infra/observability/README.md`

### Escopo
Criar um job pré-merge em runner Linux efêmero que constrói a aplicação a partir do SHA testado, combina a stack E2E com o overlay de observabilidade e usa somente banco, usuários e dados sintéticos. No CI, executar `health` e `products` com 5 VUs por 30 segundos, usando autenticação sintética sem imprimir token. Para o ensaio no OCI de recuperação, manter o perfil conservador de 1 VU/15 s por cenário porque a VM também hospeda serviços públicos. Não publicar portas Docker no host: validar os IPs dos containers dentro de sub-redes internas e usar relays temporários limitados a listeners em loopback. Consultar Grafana, Prometheus e Tempo apenas por essas interfaces; confirmar negação anônima, variação de métricas, recurso do host, trace de uma requisição sintética e correlação do trace com os logs sanitizados. Nunca atingir host público, VM de produção ou serviço persistente. Publicar somente um resumo agregado e sanitizado e remover o projeto Compose descartável mesmo em falha.

### Critérios de conclusão
O teste de contrato falha inicialmente sem o laboratório ou quando o workflow permite alvo público, excede os limites, publica portas de coleta ou tenta anexar saída bruta. O workflow executa ambos os cenários contra a stack E2E local; o relatório registra SHA, intervalo, requisições, p95, erros, sinais de recursos, acesso anônimo negado, trace e correlação observados. Credenciais sintéticas e trace bruto não aparecem em log ou artefato. A execução e o resumo ficam disponíveis para T005; nenhum resultado de CI é descrito como medição da VM de produção.

### Plano TDD
- RED: acrescentar contratos do workflow, limites, rede, sanitização e formato do relatório; confirmar falha antes de criar o laboratório.
- GREEN: implementar composição e script de execução; produzir resumo apenas com campos permitidos.
- REFACTOR: reduzir duplicação de comandos, tornar o teardown idempotente e repetir os contratos.

### Validação
- `python -B -m unittest discover -s .github/scripts/tests -p test_observability_load_lab.py -v`
- `docker compose -p labon-observability-lab -f docker-compose-e2e.yml -f infra/observability/compose.yml -f docker-compose-observability-lab.yml config --quiet` com caminho de segredo sintético temporário e nome da rede de teste.
- Execução remota do job `Observability load lab` na PR; revisar o resumo sanitizado e o teardown.

## T007 — Confirmar telemetria persistente no ambiente público (#519)

- Status: concluída em 2026-12-03; T008 e T009 aplicadas no host e deploy/rollback verificados.
- Dependências: T003, T005, T006, T008, T009
- Paralela: não
- Requisitos: RF-001, RF-002, RF-003, RNF-001, RNF-002, RNF-003, CA-001, CA-002, CA-003, CA-006, CA-007
- Caminhos sob responsabilidade: `.codex/docs/specs/observabilidade-e-carga/evidencias/T005.md`, `.codex/docs/specs/observabilidade-e-carga/tasks.md`, `infra/observability/README.md`

### Escopo
Confirmar novamente qual instância atende o DNS público e acessar seu sistema operacional por SSH autorizado ou rede privada temporária. Antes de qualquer implantação, verificar backup, janela, recursos e armazenamento. Ativar a stack versionada com volumes persistentes, Grafana autenticado somente em loopback e retenção documentada; depois validar métricas da aplicação e do host, consulta anônima negada, trace sintético correlacionado a log sanitizado e retenção após reinício controlado. Não alterar a VM separada `labon-prod` presumindo que ela seja o host público. Aguardar T008 e T009 aplicadas no host antes de reativar o overlay; confirmar que deploy e rollback mantêm a configuração OTLP do backend, os serviços e volumes consultáveis.

### Critérios de conclusão
Os sinais consultados vêm da instância que efetivamente atende o DNS público e permanecem disponíveis após reinício controlado e deploy/rollback da aplicação pela automação. O acesso ao Grafana exige autenticação e só funciona por túnel SSH; as portas de coleta não são públicas. A evidência registra intervalos, versão, estado, retenção e correlação sem dados pessoais ou segredos. Falta de rota ou de credencial Linux mantém a tarefa bloqueada e a issue #519 aberta.

### Plano de execução
- Confirmar a instância pública por DNS e inspeção read-only da configuração ativa.
- Confirmar a rota privada autorizada e a credencial de sistema antes de qualquer comando remoto.
- Validar Compose e capacidade sem iniciar serviços; revisar backup e janela.
- Ativar a stack apenas após essas verificações e registrar evidências sanitizadas.
- Repetir consultas após reinício controlado e atualizar o estado da issue.

### Validação
- `python -B -m unittest discover -s .github/scripts/tests -p test_observability_stack.py -v`
- `docker compose --env-file .env --env-file infra/observability/.env -f docker-compose-prod.yml -f infra/observability/compose.yml config --quiet`
- Consultas read-only de métricas, trace, autenticação e retenção no host que atende o DNS público.

## T008 — Impedir remoção de órfãos no auto-update (#519)

- Status: concluída
- Dependências: T003, T006
- Paralela: não
- Requisitos: RNF-003, CA-007
- Caminhos sob responsabilidade: `infra/oci/scripts/deploy-release.sh`, `.github/scripts/tests/test_automatic_deployment.py`

### Escopo
Ajustar o deploy de release e seu caminho de rollback para que o Compose base atualize apenas os serviços da aplicação explicitamente selecionados e não remova serviços de overlays do mesmo projeto por limpeza global de órfãos. Não remover volumes, não alterar o banco de negócio e não reduzir a validação/rollback existentes. A preservação da configuração OTLP quando o backend é recriado é coberta por T009.

### Critérios de conclusão
Um teste de contrato falha enquanto o deploy/rollback usa `--remove-orphans` e passa depois da correção. O script continua validando imagens e health antes de gravar estado; os comandos de sucesso e rollback preservam serviços e volumes fora do Compose base ao não executar limpeza global de órfãos.

### Plano TDD
- RED: acrescentar ao teste de deploy a verificação de que os caminhos de sucesso e rollback não removem serviços órfãos; observar a falha na implementação atual.
- GREEN: retirar a remoção global de órfãos mantendo explícita a lista de serviços gerenciados.
- REFACTOR: revisar ambos os caminhos para manter a mesma proteção e executar todos os contratos de deploy.

### Validação
- `python -B -m unittest discover -s .github/scripts/tests -p test_automatic_deployment.py -v`
- `bash -n infra/oci/scripts/deploy-release.sh`
- `git diff --check`

## T009 — Preservar a configuração OTLP no deploy e rollback (#519)

- Status: concluída
- Dependências: T003, T008
- Paralela: não
- Requisitos: RNF-003, CA-007
- Caminhos sob responsabilidade: `infra/oci/scripts/deploy-release.sh`, `.github/scripts/tests/test_automatic_deployment.py`, `.codex/docs/specs/observabilidade-e-carga/prd.md`, `.codex/docs/specs/observabilidade-e-carga/techspec.md`, `.codex/docs/specs/observabilidade-e-carga/tasks.md`

### Escopo
Combinar de forma opcional o Compose e env-file base com o overlay privado de observabilidade, mantendo a ordem base-first em todas as operações de deploy e rollback. Se o env-file do overlay existir sem o Compose correspondente, interromper antes de qualquer mutação. Preservar serviços selecionados, health gate, rollback e banco de negócio; não imprimir valores secretos.

### Critérios de conclusão
Testes de contrato exercitam os caminhos sem overlay, com overlay e env-file sem Compose; todos os comandos de deploy, rollback e health herdam as mesmas opções base-first. O health gate e o rollback existentes permanecem ativos e não há alteração no banco de negócio.

### Plano TDD
- RED: exigir configuração opcional e base-first do overlay, incluindo fail-closed para env-file sem Compose; confirmar falha antes de alterar o script.
- GREEN: compartilhar as opções Compose e env-file entre configuração, pull, up, health e rollback.
- REFACTOR: revisar os caminhos de sucesso e rollback e repetir os contratos.

### Validação
- `python -B -m unittest discover -s .github/scripts/tests -p test_automatic_deployment.py -v`
- `bash -n infra/oci/scripts/deploy-release.sh`
- `git diff --check`

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|

| 2026-11-30 | T002 | Concluída | RED arquivos ausentes; 5 testes e k6 inspect passaram | Nenhuma carga executada. |

| 2026-11-30 | T004 | Concluída | 3 testes de caracterização CI e 5 de carga verdes | Workflow existente cobre contratos no PR. |

| 2026-11-30 | T001 | Concluída | RED divergência; 2 testes de integração verdes com SDK 8.0.428; NuGet vulneráveis: nenhum | Acesso/ensaio operacional permanece em T005. |

| 2026-11-30 | T003 | Concluída | 8/8 contratos de stack; `docker compose config --quiet`; README, referências e diff validados | Nenhum container iniciado; validação de configuração não comprova serviço ativo. |

| 2026-11-30 | T005 | Bloqueada | Configuração e testes locais disponíveis; CLI OCI 3.94.0 identificada | API OCI não respondeu em 15 s, SSH à VM expirou e daemon Docker local indisponível; sem métricas, traces, carga real ou publicação. Ver `evidencias/T005.md`. |
| 2026-12-01 | T005 | Bloqueada | Evidências/T005.md; 8 testes de stack, 5 de cenários e `docker compose config --quiet` passaram | Docker daemon local e k6 ausentes; SSH a `labon-prod` expirou; regra `/32` removida; nenhuma carga foi enviada à produção. Critérios de medição das issues #519 e #520 continuam sem evidência. |
| 2026-12-01 | T006 | Em andamento | #519 e #520 confirmadas abertas, `In Progress` e atribuídas a `nathannmvr`; 4 contratos do laboratório, 5 de cenários, 8 de stack, 3 de workflow, `py_compile`, `git diff --check` e Compose config/isolamento passaram | Workflow, runner e overlay implementados; nenhum container foi iniciado localmente. A execução remota da PR ainda precisa validar a inicialização e gerar o resumo sanitizado para T005. |
| 2026-12-02 | T006 | Concluída | Job remoto `Observability load lab` passou no retry; artefato sanitizado disponível | Checkout testado: `5beb653193bd934690a1bcdb73c42b4a1e130c33`; head da PR: `9c329d97a16e96780da7916cac45049e8464eaa9`. O primeiro attempt falhou durante a inicialização do Grafana; a segunda tentativa completou. |
| 2026-12-02 | T005 | Parcial | 21 testes do laboratório; 22 testes de segurança; `py_compile`; `git diff --check`; artefato CI | Health e products medidos com k6 a 1 VU/15 s, sem erros; trace consultável e correlação de log confirmada. Métricas e recursos são do runner efêmero; não representam a VM de produção. Sem acesso SSH atual ao host e sem ensaio de deploy/reinício. Ver `evidencias/T005.md`. |
| 2026-12-02 | T005 (VM isolada) | Bloqueada/parcial | Stack Compose sintética iniciou e foi removida; verificação final do wrapper e imagem k6 `1.8.2` passou; 5/5 testes de cenários, 10/10 testes da stack (PyYAML 6.0.3 instalado só em `%TEMP%`) e `git diff --check` passaram | k6 encerrou com código 255 sem resumo; inspeção final não identificou causa objetiva e nenhum retry final foi feito. Sem métricas para a VM; projeto e artefatos descartáveis removidos; stack pública permaneceu Up e produção somente leitura. Nenhum tráfego de carga foi enviado à produção. Ver `evidencias/T005.md`. |
| 2026-12-02 | T005 (OCI, trace detalhado) | Concluída | 22 testes do runner, 5 dos cenários, `py_compile`, validação do esquema 2, Compose isolado e `git diff --check` passaram | k6 `1.8.2`, 1 VU/15 s: health 15 req/p95 21,639 ms/0%; products 14 req/p95 259,991 ms/0%. Trace de 2,7843 ms com 2 etapas e correlação; Grafana anônimo negado. Stack removida; IDs públicos inalterados, zero reinícios, DB saudável. Ver evidência JSON/Markdown. A aplicação pública não recebeu carga. |
| 2026-12-02 | T006 (perfil CI de carga) | Concluída | 23 testes do laboratório passaram; `git diff --check` passou | CI aumentado para 5 VUs/30 s em cada cenário sintético; o runner preserva 1 VU/15 s para OCI. Sem executar carga neste ajuste; novos resultados aguardam o próximo run da PR. |
| 2026-12-02 | T007 | Bloqueada | Console OCI autenticado e Cloud Shell abertos; rede pública confirmada; teste TCP/22 sem rota; nenhuma mudança de produção | A lista de redes privadas do Cloud Shell está vazia. A CLI OCI local não respondeu em 35 s e foi interrompida. Falta rota privada e credencial Linux autorizada para a VM que atende o DNS público. Ver `evidencias/T005.md`. |

| 2026-12-03 | T008 (#519) | Concluída | RED confirmado nos dois caminhos; 8/8 testes de auto-update, `bash -n` e `git diff --check` passaram | Removido `--remove-orphans` do deploy e do rollback; T007 pode aplicar o script corrigido no host. |
| 2026-12-03 | T009 (#519) | Concluída | RED: 3 contratos ausentes; GREEN/REFACTOR: 12/12 testes, `bash -n` e `git diff --check` passaram | Deploy/rollback combinam base e overlay OTLP com env-file privado quando presente; env sem Compose falha antes de chamar Docker. T007 depende desta correção antes de aplicar no host. |

| 2026-12-03 | T007 (#519) | Concluída | Script 590b966 2.9.1 validado; backend recriado isoladamente com base + overlay; rollback automatizado 2.9.1 concluiu após falha sintética antes do comando up da candidata 2.9.0; 12/12 testes deploy, 10/10 stack, bash -n, Compose config --quiet | Health 200, requests/duration 1→3 após duas chamadas sintéticas, trace mascarado com 2 spans e uma linha de log; state/env 2.9.1 preservados, DB sem migration/restart, timer ativo, cinco regras OCI permanentes intactas e regra temporária removida. Evidência em evidencias/T005.md; issue #519 fechada após PR #546 em 2026-12-04.
