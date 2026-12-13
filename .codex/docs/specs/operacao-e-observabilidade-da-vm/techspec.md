# Especificação técnica: Gestão de contêineres, logs, alertas e carga no ambiente publicado

- Status: aprovado
- PRD: [prd.md](./prd.md)
- Atualizado em: 2026-12-12
- Validação de design: desnecessária (ferramentas, host, coleta, alertas e escopo da carga definidos na descoberta)

## Resumo técnico

- Estender o overlay `infra/observability/compose.yml` com Loki e um pipeline `logs` no Collector, alimentado pela exportação OTLP de logs do backend.
- Medir a disponibilidade da API pelo receptor `httpcheck` do Collector, sem depender de tráfego.
- Provisionar o datasource Loki, as regras de alerta e a política de notificação do Grafana por arquivo.
- Criar um overlay separado `infra/management/compose.yml` com o Portainer CE, sem porta publicada no host. O acesso a ele e ao Grafana é por sessão SSH (Bastion gerenciado pelo OCI CLI ou SSH direto) com encaminhamento `ssh -L` até o IP interno do contêiner.
- Rodar e documentar uma execução k6 controlada contra `https://labon.nmvr.me`.
- Tudo é validado por testes de contrato em Python e pelo laboratório de observabilidade da CI, antes da ativação manual no host `labon-recovery-20261014`.

## Estado atual

- **Host publicado:** `labon-recovery-20261014`, IP 167.234.229.133, 2 CPU, cerca de 4 GB de RAM, com a pilha 2.9.1+ e o overlay de observabilidade ativo desde 03/12. Fontes: `.codex/docs/specs/observabilidade-e-carga/evidencias/T005.md` e `validacao-unidade-dois/evidencias/operacao.md`.
- **Host permitido:** em produção, `ALLOWED_HOSTS=labon.nmvr.me` (`infra/oci/scripts/bootstrap-app.sh:43`, `docker-compose-prod.yml:81`). O filtro de host do ASP.NET Core responde 400 a qualquer outro `Host`, inclusive `backend:8080`; o deploy contorna isso enviando `Host: labon.nmvr.me` no health (`deploy-release.sh:65-68`). O laboratório e o E2E usam `AllowedHosts: "*"` (`docker-compose-e2e.yml:99`), então não reproduzem o problema.
- **Histograma de duração:** `labon.http.duration` (unidade `s`, `ObservabilityMiddleware.cs:16`) não tem `AddView` nem buckets próprios. O SDK usa os buckets padrão (`0, 5, 10, 25, ...`), pensados para milissegundos: toda requisição abaixo de 5 s cai em `le="5"`, e o p95 calculado fica perto de 4,75 s, inútil para alerta e para o painel atual.
- **Deploy:** `infra/oci/scripts/deploy-release.sh` sobe só `db frontend backend proxy`, sem `--remove-orphans`. Quando `/opt/labon/infra/observability/.env` existe (`deploy-release.sh:8`), o script mescla o overlay de observabilidade (linhas 47 a 53), então o backend recebe a configuração de observabilidade a cada deploy automático. Os serviços do overlay sobrevivem aos deploys, mas não são criados nem atualizados por eles.
- **Collector** (`infra/observability/otel-collector.yml`, imagem `otel/opentelemetry-collector-contrib:0.166.0`):
  - pipelines `metrics` (exportador `prometheus`, `metric_expiration: 5m`) e `traces` (Tempo), mais o processador `attributes/sanitize`;
  - não há pipeline `logs`;
  - é o único serviço do overlay na rede `observability_backend`, onde alcança o backend.
- **Backend** (`Program.cs`, linhas 34 a 48):
  - `AddOpenTelemetry().WithTracing(...).WithMetrics(...)`, sem `WithLogging` e sem `ConfigureResource`, então o `service.name` é o padrão `unknown_service:<processo>`;
  - `BuildOtlpSignalEndpoint` aceita só `metrics` e `traces`; o teste `OtlpSignalEndpointRejectsUnknownSignals` (`ObservabilityTests.cs:31`) usa `"logs"` como exemplo de sinal desconhecido;
  - métricas `labon.http.requests` e `labon.http.duration` com os atributos `http.request.method`, `http.route` e `http.response.status_code` (`ObservabilityMiddleware.cs:46`), expostas no Prometheus como `labon_http_requests_total` e `labon_http_duration_seconds_bucket` com o rótulo `http_response_status_code`;
  - Serilog é referenciado no `.csproj`, mas não está configurado;
  - os logs usam `LoggerMessage.Define` (EventId 1101: "API request correlation {CorrelationId} status {Status}").
- **Health:** `GET /health` na porta interna 8080 do backend (`Program.cs:448`).
- **Grafana 13.3.2:**
  - `provisioning/alerting/README.md` é um esboço e `test_observability_stack.py:90` afirma que o diretório existe "sem regras";
  - a publicação em `127.0.0.1:3000` não funciona porque a rede `observability` é `internal: true`, então o acesso usado é um túnel SSH até o IP interno do contêiner.
- **Rotação de logs:** só nos 4 serviços de `docker-compose-prod.yml`. `test_automatic_deployment.py` fixa esse conjunto exato.
- **k6** (`infra/testing/load/config.js`):
  - variáveis `BASE_URL`, `ALLOW_REMOTE` (obrigatória `yes` para host remoto), `SCENARIO`, `VUS` (1 a `MAX_VUS = 10`), `DURATION_SECONDS` (15 a 120, padrão 30) e `TOKEN` (obrigatório em `products`);
  - executor `constant-vus`, aborto com erro de 5% ou mais;
  - o resumo (`summarize()`) só traz p95 e taxa de erro; não há p99 nem limiar de latência.
- **Security list da VNet do Terraform:** 22 (restrita a `admin_cidr`), 80 e 443. O host de recuperação está fora do Terraform.
- **OCI CLI** na máquina do operador: versão 3.94.0, perfis `DEFAULT` e `LABON_GOAL`, região `sa-saopaulo-1`; os comandos de Bastion estão disponíveis.

## Arquitetura proposta

```text
backend --OTLP traces/metrics/logs--> otel-collector --metrics--> Prometheus --+
otel-collector --httpcheck GET /health--> backend:8080                        |
                                            |--traces---> Tempo ------------+--> Grafana (datasources + alertas)
                                            '--logs-----> Loki -------------+
Portainer CE --(docker.sock, leitura e escrita)--> Docker do host
Operador --sessão SSH (Bastion gerenciado ou direto) + ssh -L--> IP interno --> Grafana:3000, Portainer:9443
```

### Logs

- **Backend:**
  - `ConfigureResource(r => r.AddService("labon-backend"))` no `AddOpenTelemetry()`, valendo para traces, métricas e logs (exige `using OpenTelemetry.Resources;`; efeito colateral: o rótulo `exported_job` das métricas passa de `unknown_service:...` para `labon-backend`);
  - `AddView("labon.http.duration", new ExplicitBucketHistogramConfiguration { Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 0.75, 1, 1.5, 2.5, 5, 10] })`, com buckets em segundos que incluem o limiar de 1,5 s do alerta;
  - `builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = false; o.AddOtlpExporter(... "/v1/logs" ...) })`, só quando `Observability:Enabled` e `Observability:Logs:Enabled` (padrão `true`);
  - `BuildOtlpSignalEndpoint` passa a aceitar `logs`; o console continua ativo.
- **Collector:**
  - pipeline `logs: receivers [otlp] → processors [memory_limiter, attributes/sanitize, transform/redact-logs, batch] → exporters [otlphttp/loki]`;
  - `transform/redact-logs` (contexto `log`) aplica `replace_pattern` no `body` para e-mail, `Bearer <token>`, JWT e IPv4/IPv6, trocando por `[redigido]`;
  - `otlphttp/loki` com `endpoint: http://loki:3100/otlp`; o exportador acrescenta `/v1/logs`.
- **Loki 3.x:**
  - imagem `grafana/loki` fixada por versão e digest, modo monolítico com armazenamento local (`filesystem`);
  - `schema_config` com `store: tsdb` e `schema: v13`, `limits_config.allow_structured_metadata: true` (exigidos pela ingestão OTLP);
  - `limits_config.retention_period: 168h`, `compactor.retention_enabled: true` e `compactor.delete_request_store: filesystem`;
  - limites de 256 MiB e 0,5 CPU, volume `loki_data`, sem `ports`;
  - **somente na rede `observability`** (interna). Não entra em `observability_backend`, que é a rede do banco.
- **Correlação por `trace_id`:** na ingestão OTLP nativa, `trace_id` e `span_id` viram *structured metadata*, não fazem parte do corpo.
  - LogQL de referência: `{service_name="labon-backend"} | trace_id="<id>"`.
  - Datasource `labon-loki`: `derivedFields` com `matcherType: label`, `matcherRegex: trace_id` e `datasourceUid` do Tempo.
  - Datasource do Tempo: `tracesToLogsV2` apontando para `labon-loki`, com `filterByTraceID: true` e `tags: [{key: service.name, value: service_name}]`, para gerar o seletor `{service_name="labon-backend"}`.

### Disponibilidade da API

O Collector ganha o receptor `httpcheck` (presente no contrib 0.166.0):

- alvo `http://backend:8080/health`, método `GET`, `collection_interval: 30s`, com `headers: {Host: labon.nmvr.me}` para passar pelo filtro de `AllowedHosts` de produção. Suposição: o `confighttp` do Collector repassa o cabeçalho `Host` para `req.Host`; a T002 confirma e, se não repassar, a alternativa é acrescentar `backend` a `ALLOWED_HOSTS` (lista separada por `;`);
- o Collector alcança `backend:8080` pela rede externa `observability_backend` (`private_network` em produção, `e2e_private` no laboratório);
- pipeline próprio `metrics/httpcheck: receivers [httpcheck] → processors [attributes/httpcheck] → exporters [prometheus]`, em que `attributes/httpcheck` remove o atributo `http.status_code`. Sem isso, cada código gera uma série própria: na queda surge `{http_status_code="0"}=0`, enquanto a série antiga `{http_status_code="200"}=1` continua exposta por até 5 min (`metric_expiration` do exportador e lookback do Prometheus), e `max(...)` mascara a queda;
- chega ao Prometheus como uma única série `httpcheck_status{http_status_class="2xx"}` (1 quando responde 2xx, 0 caso contrário);
- não depende de tráfego de usuários e não adiciona contêiner.

### Alertas

`infra/observability/grafana/provisioning/alerting/labon-alerts.yml` (esquema de provisionamento do Grafana, `apiVersion: 1`), pasta "LabOn", grupo avaliado a cada 1 min. O `README.md` do diretório deixa de ser esboço.

| UID | Regra | Consulta (Prometheus) | Condição | `for` | `noDataState` | `execErrState` |
|---|---|---|---|---|---|---|
| `labon-api-indisponivel` | API indisponível | `max(httpcheck_status{http_status_class="2xx"})` | < 1 | 1 min | `Alerting` | `Error` |
| `labon-taxa-5xx` | Taxa de 5xx | `sum(rate(labon_http_requests_total{http_response_status_code=~"5.."}[5m])) / sum(rate(labon_http_requests_total[5m]))` | > 0,05 | 5 min | `OK` | `Error` |
| `labon-latencia-p95` | Latência p95 | `histogram_quantile(0.95, sum by (le) (rate(labon_http_duration_seconds_bucket[5m])))` | > 1,5 | 10 min | `OK` | `Error` |
| `labon-memoria-host` | Memória do host | `1 - node_memory_MemAvailable_bytes / node_memory_MemTotal_bytes` | > 0,85 | 10 min | `Alerting` | `Error` |

- **Sem tráfego:** as regras de 5xx e p95 ficam em `OK` quando não há requisições (`noDataState: OK`). A indisponibilidade é coberta pela regra de `httpcheck`, que não depende de tráfego.
- **Tempo de disparo da indisponibilidade:** com uma única série por classe (sem o atributo `http.status_code`), o valor 0 substitui o 1 na coleta seguinte. A conta fica em até 30 s para o `httpcheck` detectar, 15 s de scrape, até 1 min de avaliação e 1 min de `for`: `Firing` em até cerca de 3 min. Por isso o teste controlado do CA-004 para o backend por até 5 min. O laboratório da CI (T005) confere que a série vai a 0 em até 90 s depois de o backend parar.
- **Memória do host:** regra extra, justificada pelo RNF-002 e pela medição de memória da T007.
- **Notificação:** `notification-policies.yml` provisiona a política raiz com um contact point `labon-sem-envio` do tipo `webhook` apontando para `http://127.0.0.1:9/descartado`, sem destino real, e `repeat_interval: 24h`. Cada notificação gera um erro de entrega no log do Grafana; isso é esperado e fica documentado no README. Isso evita o contact point padrão `grafana-default-email`, que tentaria enviar e-mail sem SMTP. O estado das regras aparece só no painel e na lista de alertas.
- Os limiares são suposições iniciais. A T008 registra uma recomendação com os dados da carga; mudar o arquivo de alertas fica para uma tarefa futura.

### Portainer

- Arquivo `infra/management/compose.yml` (overlay próprio, para não misturar com a observabilidade), com o serviço `portainer`:
  - `portainer/portainer-ce` LTS fixado por versão e digest;
  - `mem_limit: 192m`, `cpus: 0.25`, `no-new-privileges` e volume `portainer_data`;
  - `/var/run/docker.sock` montado, o que é necessário para a gestão e está registrado como risco aceito;
  - sem `ports`, apenas `expose: 9443`, na rede `management` (`internal: true`);
  - âncora `x-logging` própria, duplicada do overlay de observabilidade (âncoras YAML não atravessam arquivos do Compose).
- A senha inicial de admin vem de um arquivo de segredo (`--admin-password-file`) em `/opt/labon/secrets/portainer-admin-password`, com permissão 0600. A telemetria fica desligada com `--no-analytics`. **Suposição:** as duas flags existem no Portainer CE LTS escolhido; confirmar no `--help` da imagem fixada antes do GREEN da T004.

### Acesso por túnel

O Bastion do OCI no modo *port forwarding* só alcança IP e porta da VNIC da VM. Como Grafana e Portainer não publicam portas no host, o destino precisa ser o IP interno do contêiner, que só é alcançável de dentro da VM. Por isso o roteiro usa sessão SSH e encaminhamento local:

1. Abrir a sessão SSH: `oci bastion session create-managed-ssh` (Bastion gerenciado) ou SSH direto com a chave do operador, conforme a subnet permitir.
2. Descobrir o IP interno: `docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' <contêiner>`.
3. Encaminhar: `ssh -L 3000:<ip-grafana>:3000 -L 9443:<ip-portainer>:9443 <host>`.

O roteiro fica em `infra/management/README.md` e `infra/observability/README.md`, sem chave, OCID real ou IP de operador.

### Rotação de logs

- Âncora `x-logging` (`json-file`, `10m` × 3) aplicada a `otel-collector`, `prometheus`, `tempo`, `node-exporter`, `grafana`, `loki` e `portainer`.
- O serviço `backend` do overlay é só um override parcial do serviço de produção e fica fora dessa verificação, como já acontece na checagem de digest.
- `test_automatic_deployment.py` continua fixando apenas os 4 serviços de produção. Os testes de overlay cobrem os demais.

### Carga

- `config.js`:
  - limiar opcional de latência `P95_MS` (padrão desligado), que gera o threshold `http_req_duration: ['p(95)<P95_MS']`;
  - `summaryTrendStats` com `p(99)` e campo `p99_ms` no resumo;
  - teto de 5 VUs quando o destino não é local (`!local`, já calculado em `config.js`; `MAX_REMOTE_VUS = 5`), mantendo 10 para a pilha local.
- `scenarios.js`: `summaryTrendStats` e `thresholds` ficam em `options`, usando os valores exportados por `config.js`.
- Roteiro `infra/testing/load/README.md`, seção "Ambiente publicado":
  - pré-condições (janela, aviso à equipe, conta sintética de Mentorado criada pelo Administrador);
  - por cenário, três execuções independentes de 60 s (`DURATION_SECONDS=60`) com 1, 3 e 5 VUs;
  - coleta de p95, p99 e erro, e correlação no Grafana;
  - remoção da conta.
- O token é obtido por login com a conta sintética e passado por variável de ambiente, nunca gravado.

## Fluxos e componentes

Ordem de chegada ao host:

1. **Release com T001:** o deploy automático atualiza o backend antes de o Collector ter pipeline `logs`. Para não gerar falhas de exportação nesse intervalo, o overlay define `Observability__Logs__Enabled: ${OBSERVABILITY_LOGS_ENABLED:-false}` no serviço `backend`. O deploy já passa o `--env-file` do overlay, então a variável vale a cada deploy.
2. **Ativação manual (T007):**
   1. `docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env --env-file /opt/labon/infra/management/.env -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet` (em `/opt/labon`);
   2. `up -d loki otel-collector grafana`;
   3. definir `OBSERVABILITY_LOGS_ENABLED=true` em `/opt/labon/infra/observability/.env` e `up -d backend`;
   4. `up -d portainer`;
   5. verificação por túnel.

## Contratos e APIs

- Endpoint OTLP de logs: `<Observability:OtlpEndpoint>/v1/logs`.
- `service.name` do backend: `labon-backend`.
- Esquema dos arquivos de provisionamento do Grafana (datasources, alerting e notification policies).
- Variáveis do k6: `BASE_URL`, `ALLOW_REMOTE`, `SCENARIO`, `VUS`, `DURATION_SECONDS`, `TOKEN` e `P95_MS` (nova, opcional).

## Dados e migrações

Volumes novos: `loki_data` e `portainer_data`. Nenhuma mudança no banco.

## Segurança, privacidade e permissões

- Sem portas publicadas novas (RNF-001), verificado por teste de contrato (inclui 3100 e 9443 na lista de portas proibidas) e por varredura externa (`nmap -Pn -p 1-10000` a partir da máquina do operador).
- O `docker.sock` no Portainer dá controle total do host. Mitigações:
  - acesso só por túnel;
  - senha forte em arquivo;
  - versão fixada;
  - telemetria do Portainer desativada (`--no-analytics`).
- O Loki fica fora da rede do banco.
- Logs: sanitização por atributos e por padrões no corpo. O teste de integração do backend garante que senha e token não aparecem nos templates de log.
- A conta sintética usa um e-mail de domínio de teste, perfil Mentorado, e é removida ao fim.

## Falhas, observabilidade e operação

- **Loki fora do ar:** o Collector descarta após as tentativas, e o backend não é afetado porque a exportação é assíncrona. O laboratório da CI cobre o cenário (T005): Loki parado → `/health` continua 200.
- **Pressão de memória:** alerta de memória do host e `mem_limit` por serviço.
- **Reversão:**
  - `docker compose ... stop portainer loki`;
  - `OBSERVABILITY_LOGS_ENABLED=false` em `/opt/labon/infra/observability/.env` e `up -d backend`;
  - remover o arquivo de alertas e reiniciar o Grafana, se necessário.

## Compatibilidade, disponibilização e reversão

- O backend só exporta logs com a observabilidade e a flag de logs habilitadas, então os ambientes sem overlay não mudam.
- A troca de `service.name` muda o nome do serviço nos traces do Tempo. Os dashboards atuais não filtram por serviço (verificado em `provisioning/dashboards`).
- O deploy automático preserva os serviços (CA-006), verificado com `test_automatic_deployment.py` estendido: o deploy nunca menciona `loki` ou `portainer`.

## Estratégia TDD e pirâmide de testes

### RED

- `ObservabilityTests.cs`:
  - `OtlpSignalEndpointRejectsUnknownSignals` passa a usar um sinal realmente desconhecido (por exemplo `"profiles"`), e `logs` entra nos casos válidos com destino `/v1/logs`. A mudança é declarada na T001 para não parecer enfraquecimento;
  - com observabilidade e logs habilitados, o `ILoggerProvider` do OpenTelemetry é registrado; com `Observability:Logs:Enabled=false`, não é;
  - o recurso tem `service.name = labon-backend`.
- `test_observability_stack.py`:
  - existe pipeline `logs` com `transform/redact-logs` e o exportador `otlphttp/loki`;
  - existe o receptor `httpcheck` com alvo `http://backend:8080/health` no pipeline `metrics`;
  - o Loki tem imagem fixada por digest, `mem_limit`, sem `ports`, só na rede `observability`, retenção ≤ 168 h, `schema: v13`, `store: tsdb`, `allow_structured_metadata: true` e `delete_request_store`;
  - o datasource `labon-loki` tem `derivedFields` com `matcherType: label` para o Tempo;
  - todo serviço do overlay, exceto `backend`, tem `logging` limitado;
  - nenhuma porta operacional (incluindo 3100) é publicada.
- `test_observability_alerts.py` (novo, T003): as 4 regras com UID, consulta, limiar, `for`, `noDataState` e `execErrState` da tabela, e a política de notificação sem destino real. Substitui a asserção "sem regras".
- `test_management_stack.py` (novo): o Portainer é fixado por digest, sem `ports`, em rede interna, com `mem_limit`, senha por arquivo e `logging` limitado.
- `test_automatic_deployment.py`: o deploy não cita serviços dos overlays.
- `test_load_scenarios.py`: com `P95_MS=500`, o threshold `http_req_duration` aparece, e sem a variável não aparece; o resumo tem `p99_ms`; com `ALLOW_REMOTE=yes`, `VUS=6` é rejeitado.
- Laboratório de observabilidade (`run_observability_load_lab.py`):
  - consulta `query_range` com `{service_name="labon-backend"} | trace_id="<id>"` e exige ao menos uma linha, sem o e-mail nem o token sintéticos;
  - as regras de alerta carregam no Grafana (API de provisionamento) sem erro;
  - com o Loki parado, `/health` continua 200.

### GREEN

Configuração mínima de cada componente, na ordem: backend, Collector/Loki/Grafana, alertas, Portainer, laboratório, CI, carga.

### REFACTOR

- Unificar a montagem dos três endpoints OTLP no backend.
- Cliente HTTP comum entre Prometheus, Tempo e Loki no runner do laboratório.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Backend | `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~Observability` | Backend quality | — |
| Contratos de infra | `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v` | `workflow-quality` | — |
| Compose | `docker compose --env-file .env.prod.example --env-file infra/observability/.env.example --env-file infra/management/.env.example -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet` | — | Adicionar ao `workflow-quality` (T006) |
| Collector | `docker run --rm -v ... otel/opentelemetry-collector-contrib:0.166.0 validate --config ...` | — | Adicionar ao `workflow-quality` (T006) |
| Laboratório | `python .github/scripts/run_observability_load_lab.py` | `observability-load-lab.yml` (PR) | Estendido com Loki, `httpcheck` e alertas |
| Operação | Roteiros nos READMEs | — | Evidências manuais em `evidencias/` |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001 | `infra/management/compose.yml` | `test_management_stack.py` | Captura do Portainer (T007) |
| RF-002 | `infra/management/README.md`, `infra/observability/README.md` | Revisão do roteiro | Sessão por túnel registrada (T007) |
| RF-003 | `Program.cs`, `otel-collector.yml`, Loki, datasource | `ObservabilityTests.cs`, `test_observability_stack.py`, laboratório | Consulta por `trace_id` (T007) |
| RF-004 | `httpcheck`, `labon-alerts.yml`, `notification-policies.yml` | `test_observability_alerts.py`, laboratório | Alerta `Firing`/`Normal` (T007) |
| RF-005 | `config.js`, `scenarios.js`, `README.md` de carga | `test_load_scenarios.py` | `evidencias/T008.md` |
| RNF-001 | Composes | `test_management_stack.py`, `test_observability_stack.py`, `nmap` | T007 |
| RNF-002 | `mem_limit` | Contrato | Medição de memória antes e depois (T007) |
| RNF-003 | `transform/redact-logs`, templates de log | `test_observability_stack.py`, laboratório | Amostra de logs (T007) |
| RNF-004 | Loki e `logging` | `test_observability_stack.py` | — |
| RNF-005 | `config.js`, `scenarios.js` | `test_load_scenarios.py` | T008 |
| RNF-006 | `deploy-release.sh` | `test_automatic_deployment.py` | Deploy observado (T007) |
| CA-001 | Portainer | Contrato | T007 |
| CA-002 | Composes, security list | Contrato e varredura | T007 |
| CA-003 | Pipeline de logs | Laboratório | T007 |
| CA-004 | `httpcheck` e alertas | Contrato, laboratório e teste controlado | T007 |
| CA-005 | Retenção e rotação | Contrato | — |
| CA-006 | Deploy | Contrato e observação | T007 |
| CA-007 | Carga | `test_load_scenarios.py` e roteiro | T008 |

## Alternativas e decisões

| Decisão | Alternativas | Recomendação | Escolha confirmada | Consequências |
|---|---|---|---|---|
| Painel | Portainer, Dockge, Dockhand | Portainer CE | Portainer CE | Exige `docker.sock` |
| Acesso | Túnel SSH, subdomínio com login | Túnel | Túnel pelo OCI CLI | Sem portas novas; exige sessão SSH com `ssh -L` |
| Host | recovery, recuperar prod | recovery | recovery | Divergência do Terraform registrada |
| Coleta de logs | OTLP, agente no Docker, os dois | OTLP | OTLP | Sem logs do Caddy e do PostgreSQL no Loki |
| Notificação | Grafana, e-mail, webhook | Grafana | Grafana | Sem credenciais novas |
| Overlay do Portainer | Dentro do overlay de observabilidade; overlay próprio | Overlay próprio (técnica) | Overlay próprio | Ativação e reversão independentes |
| Sinal de disponibilidade | Taxa de requisições; blackbox exporter; `httpcheck` do Collector | `httpcheck` (técnica) | `httpcheck` | Funciona sem tráfego e sem contêiner novo |

## Riscos e mitigação

- **`docker.sock` no Portainer:** risco aceito, com acesso só por túnel e senha em arquivo. Registrado em `SECURITY.md`.
- **Memória do host:** os limites somam 448 MiB novos (Loki 256 + Portainer 192), que, com os 800 MiB do overlay atual, dão cerca de 1,25 GiB numa VM de cerca de 4 GB. Mede-se a memória livre antes e depois, com rollback se ficar abaixo de 15%.
- **Divergência com o Terraform:** registrada no README de operação; reconciliar fica para uma issue futura.
- **Carga afetar usuários:** janela combinada, teto de 5 VUs aplicado pelo script, aborto automático.
- **Flags do Portainer:** se `--admin-password-file` ou `--no-analytics` não existirem na versão fixada, a T004 registra a alternativa (variável de ambiente ou configuração inicial pela API) antes do GREEN.

## Perguntas abertas

- Janela da execução operacional (T007 e T008), a combinar com o usuário na execução.
