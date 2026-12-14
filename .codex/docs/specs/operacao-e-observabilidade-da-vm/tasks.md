# Tarefas: Gestão de contêineres, logs, alertas e carga no ambiente publicado

- Status: planejado
- PRD: [prd.md](./prd.md)
- Especificação técnica: [techspec.md](./techspec.md)
- Atualizado em: 2026-12-12

Leia o PRD e a especificação técnica antes de cada tarefa. Use somente dados sintéticos. Nenhuma chave, senha, OCID real ou IP de operador entra no repositório.

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002, T004 | Backend, overlay de observabilidade e overlay de gestão têm arquivos distintos. |
| 2 | T003, T006 | Alertas e validação de CI/deploy têm posses distintas; dependem da onda 1. |
| 3 | T005 | O laboratório da CI verifica logs, `httpcheck` e alertas, então depende de T001, T002 e T003. |
| 4 | T007 | Ativação operacional no host publicado, sequencial e em janela combinada. |
| 5 | T008 | Carga no ambiente publicado depois da observabilidade completa. |

Coordenação entre planos: `.github/workflows/container-ci.yml` e `.github/scripts/tests/test_container_ci_workflow.py` foram alterados por [qualidade-e-releases-unidade-2](../qualidade-e-releases-unidade-2/tasks.md) (já integrada em `develop`). Partir sempre de `origin/develop` atualizado antes da T006.

## Validação comum

Na raiz:

- `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`
- `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~Observability`
- `docker compose --env-file .env.prod.example --env-file infra/observability/.env.example --env-file infra/management/.env.example -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet`

Laboratório: `observability-load-lab.yml` no PR.

## T001 — Exportar logs do backend por OTLP

- Status: concluída
- Issue: #559
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-003, RNF-003, CA-003
- Caminhos sob responsabilidade: `backend/LabSolos-Server-DotNet8/Program.cs`, `backend/LabSolos-Server-DotNet8/appsettings.example.json`, `backend/Tests/Integration/ObservabilityTests.cs`

### Escopo

- `ConfigureResource(r => r.AddService("labon-backend"))` no `AddOpenTelemetry()`.
- `builder.Logging.AddOpenTelemetry` com exportador OTLP em `<endpoint>/v1/logs`, ativo quando `Observability:Enabled` e `Observability:Logs:Enabled` (padrão `true`).
- `BuildOtlpSignalEndpoint` passa a aceitar `logs`.
- `AddView` de `labon.http.duration` com buckets em segundos (techspec, "Backend"), incluindo 1,5.
- `IncludeFormattedMessage` ativado e escopos desativados. O console continua ativo.

### Critérios de conclusão

- O endpoint de logs termina em `/v1/logs`.
- Com a flag de logs em `false`, o provider não é registrado.
- O recurso tem `service.name = labon-backend`.
- O histograma `labon.http.duration` usa os buckets em segundos; uma requisição de 0,2 s não cai no bucket `le="5"`.
- Com o Collector indisponível, as requisições continuam funcionando.

### Plano TDD

- RED:
  - em `ObservabilityTests.cs`, `OtlpSignalEndpointRejectsUnknownSignals` (linha 31) usa `"logs"` como sinal desconhecido. **Mudança declarada:** trocar esse dado por um sinal realmente desconhecido (`"profiles"`) e acrescentar `logs` → `/v1/logs` aos casos válidos. O caso novo falha hoje;
  - testes novos para o provider registrado, a flag desligada, o `service.name` e os buckets do histograma (com um `MeterListener` ou exportador em memória). Falham hoje.
- GREEN: recurso, view do histograma, registro do logging OpenTelemetry e a flag.
- REFACTOR: unificar a montagem dos três endpoints.

### Validação

- `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~ObservabilityTests`
- `dotnet build backend/backend.sln --no-restore -c Release`

## T002 — Adicionar Loki, pipeline de logs, `httpcheck` e rotação no overlay

- Status: concluída
- Issue: #559
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-003, RF-004, RNF-001, RNF-002, RNF-003, RNF-004, CA-003, CA-005
- Caminhos sob responsabilidade: `infra/observability/compose.yml`, `infra/observability/.env.example`, `infra/observability/otel-collector.yml`, `infra/observability/loki.yml`, `infra/observability/grafana/provisioning/datasources/**`, `infra/observability/README.md`, `.github/scripts/tests/test_observability_stack.py`

### Escopo

- Serviço `loki`:
  - imagem `grafana/loki` 3.x fixada por versão e digest;
  - limites de 256 MiB e 0,5 CPU, volume próprio, sem `ports`;
  - **somente na rede `observability`**;
  - `loki.yml` com `store: tsdb`, `schema: v13`, `allow_structured_metadata: true`, retenção de 168 h, `compactor.retention_enabled: true` e `delete_request_store: filesystem`.
- Collector:
  - pipeline `logs` com `transform/redact-logs` (e-mail, Bearer, JWT e IPs no `body`) e exportador `otlphttp/loki` em `http://loki:3100/otlp`;
  - receptor `httpcheck` com alvo `http://backend:8080/health`, `collection_interval: 30s` e `headers: {Host: labon.nmvr.me}`, num pipeline `metrics/httpcheck` com `attributes/httpcheck` removendo `http.status_code`.
- Grafana:
  - datasource `labon-loki` com `derivedFields` (`matcherType: label`, `matcherRegex: trace_id`) para o Tempo;
  - `tracesToLogsV2` no datasource do Tempo apontando para `labon-loki`, com `tags` mapeando `service.name` para `service_name`.
- Serviço `backend` do overlay com `Observability__Logs__Enabled: ${OBSERVABILITY_LOGS_ENABLED:-false}` e `OBSERVABILITY_LOGS_ENABLED=false` em `infra/observability/.env.example` (ver "Fluxos e componentes" da techspec).
- Âncora `x-logging` em todos os serviços do overlay, exceto o override `backend`.
- README: ativação, ordem de chegada e reversão.

### Critérios de conclusão

Os testes de contrato cobrem o pipeline, o `httpcheck`, a sanitização, a configuração do Loki, a rede, a ausência de portas, os limites e a rotação.

### Plano TDD

- RED: em `test_observability_stack.py`, casos novos para:
  - o pipeline `logs` e o processador `transform/redact-logs` com os padrões;
  - o receptor `httpcheck` com o cabeçalho `Host`, no pipeline `metrics/httpcheck`, e o processador que remove `http.status_code`;
  - a interpolação de `OBSERVABILITY_LOGS_ENABLED` com padrão `false` no override `backend`;
  - Loki fixado por digest, sem `ports`, só na rede `observability`, com `tsdb`/`v13`, `allow_structured_metadata`, retenção ≤ 168 h e `delete_request_store`;
  - datasource com `derivedFields` por `label`;
  - `logging` limitado em todos os serviços, exceto `backend`;
  - a porta 3100 na lista de portas que não podem ser publicadas.

  Falham hoje.
- GREEN: configuração.
- REFACTOR: âncora única de recursos e logging no arquivo.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_observability_stack.py" -v`
- `docker run --rm -v "$PWD/infra/observability:/cfg" otel/opentelemetry-collector-contrib:0.166.0 validate --config /cfg/otel-collector.yml`

## T003 — Provisionar as regras de alerta e a política de notificação

- Status: concluída
- Issue: #559
- Dependências: T002
- Paralela: sim
- Requisitos: RF-004, CA-004
- Caminhos sob responsabilidade: `infra/observability/grafana/provisioning/alerting/**`, `.github/scripts/tests/test_observability_alerts.py`, `.github/scripts/tests/test_observability_stack.py`

### Escopo

- `labon-alerts.yml` com as quatro regras da tabela da techspec (UID, consulta, limiar, `for`, `noDataState` e `execErrState`), pasta "LabOn", avaliação a cada 1 min.
- `notification-policies.yml` e contact point `labon-sem-envio` sem destino real, para não cair no `grafana-default-email`.
- `README.md` do diretório descrevendo as regras e o tempo esperado de disparo.
- Remover de `test_observability_stack.py` a asserção "sem regras" (linha 90), substituída pelo teste novo.

### Critérios de conclusão

As regras e a política estão fixadas por teste de contrato. A carga real no Grafana é verificada pelo laboratório na T005.

### Plano TDD

- RED: `test_observability_alerts.py` exige as quatro regras com os campos da tabela (inclusive o rótulo `http_response_status_code` e a consulta `httpcheck_status`) e a política sem destino real. Falha com o diretório vazio.
- GREEN: arquivos de provisionamento.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_observability_alerts.py" -v`
- `python -m unittest discover -s .github/scripts/tests -p "test_observability_stack.py" -v`

## T004 — Criar o overlay de gestão com o Portainer CE

- Status: concluída
- Issue: #558
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RF-002, RNF-001, RNF-002, CA-001, CA-002
- Caminhos sob responsabilidade: `infra/management/**`, `.github/scripts/tests/test_management_stack.py`, `SECURITY.md`

### Escopo

- `infra/management/compose.yml`:
  - Portainer CE LTS fixado por digest;
  - rede `management` interna, `expose 9443` e sem `ports`;
  - `mem_limit 192m`, `cpus 0.25`, `no-new-privileges`;
  - `--admin-password-file` e `--no-analytics`, depois de confirmar as flags no `--help` da imagem fixada (registrar a saída nas Notas; se não existirem, registrar a alternativa antes do GREEN);
  - volume `portainer_data`;
  - âncora `x-logging` própria (âncoras YAML não atravessam arquivos do Compose).
- `infra/management/.env.example` com caminhos de segredo.
- `infra/management/README.md` com o roteiro de túnel da techspec: sessão SSH (Bastion gerenciado com `oci bastion session create-managed-ssh` ou SSH direto), `docker inspect` para o IP interno e `ssh -L`. Também ativação e reversão.
- `SECURITY.md`: risco aceito do `docker.sock`.

### Critérios de conclusão

O contrato garante a ausência de portas, a imagem fixada, os limites, a senha em arquivo e a rotação. O roteiro não contém chave, IP de operador nem OCID real, e não usa *port forwarding* do Bastion.

### Plano TDD

- RED: `test_management_stack.py` com os casos acima, incluindo a verificação de que o README não cita `create-port-forwarding`. Falha porque o diretório não existe.
- GREEN: compose, exemplo de ambiente e README.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_management_stack.py" -v`
- `docker compose --env-file .env.prod.example --env-file infra/management/.env.example -f docker-compose-prod.yml -f infra/management/compose.yml config --quiet`

### Notas

- Imagem fixada: `portainer/portainer-ce:2.45.5@sha256:5511b5ce4f5d40edc4cacb639e1e901cb13483caebbe921fd8b2818bfe556d6a` (mesmo digest da tag `lts`).
- Saída do `--help` da imagem fixada (trecho):

  ```text
  --[no-]no-analytics        Disable Analytics in app (deprecated)
  --admin-password-file=ADMIN-PASSWORD-FILE
  ```

  As duas flags existem; `--no-analytics` aparece como obsoleta, mas é aceita.

## T005 — Estender o laboratório da CI com Loki, `httpcheck` e alertas

- Status: concluída
- Issue: #559
- Dependências: T001, T002, T003
- Paralela: não
- Requisitos: RF-003, RF-004, RNF-003, CA-003, CA-004
- Caminhos sob responsabilidade: `.github/scripts/run_observability_load_lab.py`, `.github/scripts/tests/test_observability_load_lab.py`, `docker-compose-observability-lab.yml`, `.github/workflows/observability-load-lab.yml`

### Escopo

- O laboratório sobe o Loki com os limites do overlay, liga os logs do backend (`OBSERVABILITY_LOGS_ENABLED=true`) e usa `AllowedHosts: labon.nmvr.me` no backend, como em produção, para provar que o `httpcheck` passa pelo filtro de host.
- Após a requisição sintética, consulta `query_range` com `{service_name="labon-backend"} | trace_id="<id>"` e exige ao menos uma linha, sem o e-mail nem o token sintéticos.
- Confere que `httpcheck_status{http_status_class="2xx"}` chega ao Prometheus com valor 1 e numa única série. Depois para o backend e confere que o valor vai a 0 em até 90 s; em seguida religa o backend.
- Confere, pela API do Grafana, que as quatro regras de alerta foram carregadas sem erro.
- Para o Loki e confirma que `/health` continua 200.
- O resumo sanitizado inclui a contagem de logs e o estado das regras.

### Critérios de conclusão

O workflow do laboratório passa no PR. Ele falha se o log não chegar, se trouxer dado sensível, se o `httpcheck` não aparecer, se não for a 0 com o backend parado, se alguma regra não carregar ou se o backend cair com o Loki parado.

### Plano TDD

- RED: em `test_observability_load_lab.py`, casos para resposta vazia do Loki, resposta com e-mail sintético, `httpcheck` ausente, `httpcheck` que continua em 1 com o backend parado, regra com erro de carga e `/health` diferente de 200 com o Loki parado. Todos devem falhar no runner atual.
- GREEN: implementação no runner e no compose do laboratório.
- REFACTOR: cliente HTTP comum entre Prometheus, Tempo, Loki e Grafana no runner.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_observability_load_lab.py" -v`
- Run do `observability-load-lab.yml` no PR

## T006 — Validar composes e Collector na CI e garantir que o deploy preserva os overlays

- Status: concluída
- Issue: #559
- Dependências: T002, T004
- Paralela: sim
- Requisitos: RNF-001, RNF-006, CA-002, CA-006
- Caminhos sob responsabilidade: `.github/workflows/container-ci.yml`, `.github/scripts/tests/test_container_ci_workflow.py`, `.github/scripts/tests/test_automatic_deployment.py`

### Escopo

- Passos no job `workflow-quality` (não um job novo, para não mudar o `quality-gate`):
  - `docker compose --env-file .env.prod.example --env-file infra/observability/.env.example --env-file infra/management/.env.example -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet`;
  - `otelcol validate` com a imagem fixada.
- `test_automatic_deployment.py`: o deploy nunca cita `loki` ou `portainer` e continua sem `--remove-orphans`.

### Critérios de conclusão

A CI falha com compose ou configuração do Collector inválidos. O deploy fica provadamente restrito aos 4 serviços.

### Plano TDD

- RED: `test_container_ci_workflow.py` exige os novos passos; `test_automatic_deployment.py` exige a ausência dos serviços dos overlays. O primeiro falha.
- GREEN: passos no workflow.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_container_ci_workflow.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_automatic_deployment.py" -v`
- `actionlint .github/workflows/container-ci.yml`

## T007 — Ativar no host publicado e registrar a operação

- Status: concluída
- Issue: #558
- Dependências: T003, T004, T005, T006
- Paralela: não
- Requisitos: RF-001, RF-002, RF-003, RF-004, RNF-001, RNF-002, RNF-006, CA-001, CA-002, CA-003, CA-004, CA-006
- Caminhos sob responsabilidade: `.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T007.md`, `infra/oci/README.md`

### Escopo

Em janela combinada com o usuário e com autorização explícita para cada passo no host, depois da release que contém T001 a T006:

1. Medir a memória livre.
2. Abrir a sessão SSH e o encaminhamento conforme o roteiro.
3. Ativar Loki, o Collector atualizado e o Grafana; ligar os logs do backend (`OBSERVABILITY_LOGS_ENABLED=true` em `/opt/labon/infra/observability/.env`); ativar o Portainer. Todo `docker compose` no host usa os três `--env-file` da techspec ("Fluxos e componentes").
4. Registrar o login no Portainer, a lista de contêineres e a consulta ao Loki por `trace_id`.
5. Testar o alerta de indisponibilidade com o backend parado por até 5 minutos: registrar `Firing` e a volta a `Normal`.
6. Fazer a varredura externa de portas.
7. Observar um deploy automático preservando os serviços.
8. Medir a memória depois.

O `infra/oci/README.md` registra a divergência entre o Terraform e o host publicado.

### Critérios de conclusão

- Todos os CAs operacionais registrados com data, versão e capturas sanitizadas.
- Memória livre ≥ 15%; caso contrário, rollback registrado.

### Plano TDD

- RED: o checklist operacional executado antes da ativação falha (Portainer inexistente, Loki sem dados, alerta inexistente).
- GREEN: ativação e verificação.
- REFACTOR: não se aplica.

### Validação

- `nmap -Pn -p 1-10000 167.234.229.133` a partir da máquina do operador
- Consultas no Grafana pelo túnel
- `docker compose ... ps` e `docker stats --no-stream`

### Notas

Ação operacional externa. O agente prepara os comandos e o usuário autoriza cada passo no host.

Ativação feita em 2026-12-13 na 2.12.0 ([evidências](./evidencias/T007.md)): Loki, logs do backend, `httpcheck`, alertas (`Firing` → `Normal`) e Portainer ativos; portas e memória (71% livre) conferidas. Login no Portainer feito pelo usuário e registrado.

O primeiro deploy automático real (2.12.1, 21:33 UTC) recriou só `backend` e `frontend`; Portainer, Loki, Grafana, Collector, Prometheus, Tempo, node-exporter, proxy e banco foram preservados, e `.deployed-version` ficou em 2.12.1. Em seguida, o `infra/observability` da 2.12.1 (limites de memória do #581) foi aplicado no host: Grafana abriu a porta 3000 em 57 s.

As capturas pela interface (regras de alerta, Loki por `trace_id`, trace no Tempo e contêineres do Portainer) foram feitas em 2026-12-14 e estão em [evidencias/T007/](./evidencias/T007/).

Pendência registrada em [evidencias/T007.md](./evidencias/T007.md):
- A folga do Collector medida por `docker stats` ficou abaixo de 30% por causa do cache de página do binário (detalhes na evidência); acompanhar na #576.

## T008 — Executar a carga controlada no ambiente publicado

- Status: concluída
- Issue: #560
- Dependências: T007
- Paralela: não
- Requisitos: RF-005, RNF-005, CA-007
- Caminhos sob responsabilidade: `infra/testing/load/**`, `.github/scripts/tests/test_load_scenarios.py`, `.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T008.md`

### Escopo

- `config.js`:
  - `P95_MS` opcional;
  - `summaryTrendStats` com `p(99)` e campo `p99_ms` no resumo;
  - `MAX_REMOTE_VUS = 5` quando o destino não é local (`!local`);
- `scenarios.js`: `summaryTrendStats` e `thresholds` em `options`, com os valores exportados por `config.js`.
- Seção "Ambiente publicado" no README de carga.
- Na janela autorizada:
  - criar uma conta sintética de Mentorado;
  - por cenário (`health` e `products`), três execuções independentes de 60 s com 1, 3 e 5 VUs;
  - registrar p95, p99 e erro;
  - analisar no Grafana (métricas, traces e logs);
  - remover a conta.
- Registrar em `evidencias/T008.md` a recomendação de limiares com os dados obtidos. O arquivo de alertas é da T003 e não muda nesta tarefa.

### Critérios de conclusão

A evidência tem todos os campos do CA-007, a análise de gargalos e a confirmação da remoção da conta.

### Plano TDD

- RED: em `test_load_scenarios.py`:
  - `P95_MS=500` gera o threshold `http_req_duration` e a ausência da variável não gera;
  - o resumo tem `p99_ms`;
  - `ALLOW_REMOTE=yes` com `VUS=6` é rejeitado.

  Falham hoje.
- GREEN: limiar opcional, p99, teto remoto e roteiro.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_load_scenarios.py" -v`
- `k6 run -e BASE_URL=https://labon.nmvr.me -e ALLOW_REMOTE=yes -e SCENARIO=health -e VUS=1 -e DURATION_SECONDS=60 infra/testing/load/scenarios.js`

### Notas

Executado em 2026-12-14 ([evidências](./evidencias/T008.md)): `health` com 1, 3 e 5 VUs por 60 s na 2.12.1, p95 de 70,6 a 83,7 ms, p99 de 71,4 a 116,8 ms e 0% de erro, sem reinícios, OOM nem alerta. Código do p99, `P95_MS` e teto remoto entregue no PR.

`products` executado pelo mantenedor em 2026-12-14 na 2.13.1 (1, 3 e 5 VUs, 60 s): p95 de 82,8 a 92,1 ms, p99 de 96,4 a 164,7 ms, 0% de erro, conta sintética removida. Análise de gargalos coletada de forma retroativa (Prometheus, Tempo e Loki): CPU até 11%, memória disponível acima de 65%, p95 de servidor de 17 a 22 ms, sem erro e sem gargalo até 5 VUs. Limitações (consultas `labon_http_*` do script sem dados, sem cAdvisor) na [evidência](./evidencias/T008.md).

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|
| 2026-12-12 | T001 | concluída | [evidencias/T001.md](./evidencias/T001.md) | Onda 1. |
| 2026-12-12 | T002 | concluída | [evidencias/T002.md](./evidencias/T002.md) | Onda 1. Repasse do `Host` no `httpcheck` confirmado na prática. |
| 2026-12-12 | T004 | concluída | [evidencias/T004.md](./evidencias/T004.md) | Onda 1. |
| 2026-12-12 | T003 | concluída | [evidencias/T003.md](./evidencias/T003.md) | Onda 2. Regras carregadas num Grafana 13.3.2 descartável. |
| 2026-12-12 | T006 | concluída | [evidencias/T006.md](./evidencias/T006.md) | Onda 2. |
| 2026-12-13 | T005 | concluída | [evidencias/T005.md](./evidencias/T005.md) | Onda 3 (PR #569). Laboratório verde na CI; `AllowedHosts` do laboratório inclui `127.0.0.1` para o healthcheck e o k6. |
| 2026-12-13 | T007 | concluída | [evidencias/T007.md](./evidencias/T007.md) | Ativação na 2.12.0; primeiro deploy automático real (2.12.1) preservou os serviços; limites do #581 aplicados no host. Capturas pela interface ficam com o mantenedor (exigem login). |
| 2026-12-14 | T008 | em andamento | [evidencias/T008.md](./evidencias/T008.md) | `health` medido (0% de erro); `products` pendente com o mantenedor. |
