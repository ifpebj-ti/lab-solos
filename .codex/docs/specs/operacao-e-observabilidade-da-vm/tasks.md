# Tarefas: Gestão de contêineres, logs, alertas e carga no ambiente publicado

- Status: planejado
- PRD: [prd.md](./prd.md)
- Especificação técnica: [techspec.md](./techspec.md)
- Atualizado em: 2026-12-10

Leia o PRD e a especificação técnica antes de cada tarefa. Use somente dados sintéticos. Nenhuma chave, senha ou IP de operador entra no repositório.

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002, T004 | Backend, overlay de observabilidade e overlay de gestão têm arquivos distintos. |
| 2 | T003, T005, T006 | Alertas, laboratório da CI e validação de CI/deploy têm posses distintas; dependem da onda 1. |
| 3 | T007 | Ativação operacional no host publicado, sequencial e em janela combinada. |
| 4 | T008 | Carga no ambiente publicado depois da observabilidade completa. |

Coordenação entre planos: `.github/workflows/container-ci.yml` e `.github/scripts/tests/test_container_ci_workflow.py` também são alvo de [qualidade-e-releases-unidade-2](../qualidade-e-releases-unidade-2/tasks.md) (issue #561 T009 e issue #556 T010). Não executar T006 em paralelo com essas tarefas.

## Validação comum

Na raiz:

- `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`
- `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~Observability`
- `docker compose -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet`, com variáveis de exemplo

Laboratório: `observability-load-lab.yml` no PR.

## T001 — Exportar logs do backend por OTLP

- Status: pendente
- Issue: #559
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-003, RNF-003, CA-003
- Caminhos sob responsabilidade: `backend/LabSolos-Server-DotNet8/Program.cs`, `backend/LabSolos-Server-DotNet8/appsettings.example.json`, `backend/Tests/Integration/ObservabilityTests.cs`

### Escopo

- `builder.Logging.AddOpenTelemetry` com exportador OTLP em `<endpoint>/v1/logs`, ativo quando `Observability:Enabled` e `Observability:Logs:Enabled` (padrão `true`).
- `IncludeFormattedMessage` ativado e escopos desativados.
- O console continua ativo.

### Critérios de conclusão

- O endpoint de logs termina em `/v1/logs`.
- Com a flag em `false`, o provider não é registrado.
- Com o Collector indisponível, as requisições continuam funcionando.

### Plano TDD

- RED: novos testes em `ObservabilityTests.cs` para o endpoint `/v1/logs`, o provider registrado e a flag desligada. Falham hoje.
- GREEN: registro do logging OpenTelemetry e a flag.
- REFACTOR: unificar a montagem dos três endpoints.

### Validação

- `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~ObservabilityTests`
- `dotnet build backend/backend.sln --no-restore -c Release`

## T002 — Adicionar o Loki, o pipeline de logs e a rotação no overlay

- Status: pendente
- Issue: #559
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-003, RNF-002, RNF-003, RNF-004, CA-003, CA-005
- Caminhos sob responsabilidade: `infra/observability/compose.yml`, `infra/observability/otel-collector.yml`, `infra/observability/loki.yml`, `infra/observability/tempo.yml`, `infra/observability/grafana/provisioning/datasources/**`, `infra/observability/README.md`, `.github/scripts/tests/test_observability_stack.py`

### Escopo

- Serviço `loki`:
  - imagem fixada por versão e digest;
  - limites de 256 MiB e 0,5 CPU;
  - volume próprio;
  - retenção de 168 h com compactor;
  - sem `ports`.
- Collector:
  - pipeline `logs` com `transform/redact-logs` (e-mail, Bearer, JWT e IPs no `body`);
  - exportador `otlphttp/loki`.
- Grafana:
  - datasource `labon-loki` com `derivedFields` para o Tempo;
  - `tracesToLogsV2` no Tempo.
- Âncora `x-logging` em todos os serviços do overlay.
- README: ativação e reversão.

### Critérios de conclusão

Os testes de contrato cobrem o pipeline, a sanitização, a retenção, a ausência de portas, os limites e a rotação.

### Plano TDD

- RED: em `test_observability_stack.py`, novos casos para o pipeline `logs`, o Loki fixado por digest sem `ports`, retenção ≤ 168 h, datasource com `derivedFields`, `logging` limitado em todos os serviços e o processador `transform/redact-logs` com os padrões. Falham hoje.
- GREEN: configuração.
- REFACTOR: âncora única de recursos e logging.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_observability_stack.py" -v`
- `docker run --rm -v "$PWD/infra/observability:/cfg" otel/opentelemetry-collector-contrib:0.166.0 validate --config /cfg/otel-collector.yml`

## T003 — Provisionar as regras de alerta do Grafana

- Status: pendente
- Issue: #559
- Dependências: T002
- Paralela: sim
- Requisitos: RF-004, CA-004
- Caminhos sob responsabilidade: `infra/observability/grafana/provisioning/alerting/**`, `.github/scripts/tests/test_observability_alerts.py`, `.github/scripts/tests/test_observability_stack.py`

### Escopo

`labon-alerts.yml` com as quatro regras da techspec (API indisponível, 5xx > 5%, p95 > 1,5 s, memória do host > 85%), pasta "LabOn", sem contact point externo. O `README.md` do diretório descreve as regras. A asserção "sem regras" de `test_observability_stack.py` é substituída.

### Critérios de conclusão

As regras carregam no laboratório da CI sem erro. Os UIDs e as consultas estão fixados por teste.

### Plano TDD

- RED: `test_observability_alerts.py` exige as quatro regras com UID, consulta, limiar e `for` esperados. Falha com o diretório vazio.
- GREEN: arquivo de provisionamento.
- REFACTOR: grupos por avaliação de intervalo.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_observability_alerts.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_observability_stack.py" -v`

## T004 — Criar o overlay de gestão com o Portainer CE

- Status: pendente
- Issue: #558
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RF-002, RNF-001, RNF-002, CA-001, CA-002
- Caminhos sob responsabilidade: `infra/management/**`, `.github/scripts/tests/test_management_stack.py`, `SECURITY.md`

### Escopo

- `infra/management/compose.yml`:
  - Portainer CE LTS fixado por digest;
  - rede `management` interna, `expose 9443` e sem `ports`;
  - `mem_limit 192m`, `cpus 0.25`;
  - `--admin-password-file` e `--no-analytics`;
  - volume `portainer_data` e rotação de logs.
- `infra/management/.env.example` com caminhos de segredo.
- `infra/management/README.md` com o roteiro de túnel pelo OCI CLI (Bastion port-forwarding ou SSH direto), ativação e reversão.
- `SECURITY.md`: risco aceito do `docker.sock`.

### Critérios de conclusão

O contrato garante a ausência de portas, a imagem fixada, os limites, a senha em arquivo e a rotação. O roteiro não contém chave, IP de operador nem OCID real.

### Plano TDD

- RED: `test_management_stack.py` com os casos acima. Falha porque o diretório não existe.
- GREEN: compose, exemplo de ambiente e README.
- REFACTOR: reaproveitar a mesma âncora de logging do overlay de observabilidade.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_management_stack.py" -v`
- `docker compose -f docker-compose-prod.yml -f infra/management/compose.yml config --quiet`

## T005 — Estender o laboratório da CI com consulta ao Loki

- Status: pendente
- Issue: #559
- Dependências: T001, T002
- Paralela: sim
- Requisitos: RF-003, RNF-003, CA-003
- Caminhos sob responsabilidade: `.github/scripts/run_observability_load_lab.py`, `.github/scripts/tests/test_observability_load_lab.py`, `docker-compose-observability-lab.yml`, `.github/workflows/observability-load-lab.yml`

### Escopo

- O laboratório sobe o Loki.
- Após a requisição sintética, consulta `query_range` pelo `trace_id` e exige ao menos uma linha.
- Verifica que nenhuma linha contém o e-mail ou o token sintéticos.
- O resumo sanitizado inclui a contagem de logs.
- Limites de recursos do Loki no overlay do laboratório.

### Critérios de conclusão

O workflow do laboratório passa no PR com a consulta ao Loki. Ele falha se o log não chegar ou se trouxer dado sensível.

### Plano TDD

- RED: em `test_observability_load_lab.py`, casos para a consulta ao Loki (resposta vazia falha; resposta com e-mail sintético falha).
- GREEN: implementação no runner.
- REFACTOR: cliente HTTP comum entre Prometheus, Tempo e Loki no runner.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_observability_load_lab.py" -v`
- Run do `observability-load-lab.yml` no PR

## T006 — Validar composes e Collector na CI e garantir que o deploy preserva os overlays

- Status: pendente
- Issue: #559
- Dependências: T002, T004
- Paralela: sim
- Requisitos: RNF-001, RNF-006, CA-002, CA-006
- Caminhos sob responsabilidade: `.github/workflows/container-ci.yml`, `.github/scripts/tests/test_container_ci_workflow.py`, `.github/scripts/tests/test_automatic_deployment.py`

### Escopo

- Passos no `workflow-quality`:
  - `docker compose ... config --quiet` com os três arquivos;
  - `otelcol validate`.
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

- Status: pendente
- Issue: #558
- Dependências: T003, T004, T005, T006
- Paralela: não
- Requisitos: RF-001, RF-002, RF-003, RF-004, RNF-001, RNF-002, RNF-006, CA-001, CA-002, CA-003, CA-004, CA-006
- Caminhos sob responsabilidade: `.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T007.md`, `infra/oci/README.md`

### Escopo

Em janela combinada com o usuário e com autorização explícita, depois da release que contém T001 a T006:

1. Medir a memória livre.
2. Abrir o túnel pelo OCI CLI.
3. Ativar o Loki, o Collector atualizado, o Grafana e o Portainer.
4. Registrar o login no Portainer, a lista de contêineres e a consulta ao Loki por `trace_id`.
5. Testar o alerta de indisponibilidade com o backend parado por até 2 minutos.
6. Fazer a varredura externa de portas.
7. Observar um deploy automático preservando os serviços.
8. Medir a memória depois.

O `infra/oci/README.md` registra a divergência entre o Terraform e o host publicado.

### Critérios de conclusão

- Todos os CAs operacionais estão registrados com data, versão e capturas sanitizadas.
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

## T008 — Executar a carga controlada no ambiente publicado

- Status: pendente
- Issue: #560
- Dependências: T007
- Paralela: não
- Requisitos: RF-005, RNF-005, CA-007
- Caminhos sob responsabilidade: `infra/testing/load/**`, `.github/scripts/tests/test_load_scenarios.py`, `.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T008.md`

### Escopo

- `P95_MS` opcional em `scenarios.js`.
- Seção "Ambiente publicado" no README de carga.
- Na janela autorizada:
  - criar uma conta sintética de Mentorado;
  - rodar a rampa de 1, 3 e 5 VUs em `health` e `products` (≤ 120 s por execução);
  - registrar p95, p99 e erro;
  - analisar no Grafana (métricas, traces e logs);
  - remover a conta.
- Revisar os limiares dos alertas com os dados obtidos.

### Critérios de conclusão

A evidência tem todos os campos do CA-007, a análise de gargalos e a confirmação da remoção da conta.

### Plano TDD

- RED: em `test_load_scenarios.py`, `P95_MS=500` deve gerar o threshold `http_req_duration` e a ausência da variável não deve gerá-lo. Falha hoje.
- GREEN: limiar opcional e roteiro.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_load_scenarios.py" -v`
- `k6 run -e BASE_URL=https://labon.nmvr.me -e ALLOW_REMOTE=yes -e SCENARIO=health -e VUS=1 -e DURATION=60s infra/testing/load/scenarios.js`

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|
