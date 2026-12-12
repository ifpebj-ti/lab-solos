# Especificação técnica: Gestão de contêineres, logs, alertas e carga no ambiente publicado

- Status: aprovado
- PRD: [prd.md](./prd.md)
- Atualizado em: 2026-12-10
- Validação de design: desnecessária (ferramentas, host, coleta, alertas e escopo da carga definidos na descoberta)

## Resumo técnico

- Estender o overlay `infra/observability/compose.yml` com Loki e um pipeline `logs` no Collector, alimentado pela exportação OTLP de logs do backend.
- Provisionar o datasource Loki e as regras de alerta do Grafana por arquivo.
- Criar um overlay separado `infra/management/compose.yml` com o Portainer CE, sem porta publicada no host. O acesso a ele e ao Grafana é por túnel aberto pelo OCI CLI.
- Rodar e documentar uma execução k6 controlada contra `https://labon.nmvr.me`.
- Tudo é validado por testes de contrato em Python e pelo laboratório de observabilidade da CI, antes da ativação manual no host `labon-recovery-20261014`.

## Estado atual

- **Host publicado:** `labon-recovery-20261014`, IP 167.234.229.133, 2 CPU, cerca de 4 GB de RAM, com a pilha 2.9.1+ e o overlay de observabilidade ativo desde 03/12. Fontes: `.codex/docs/specs/observabilidade-e-carga/evidencias/T005.md` e `validacao-unidade-dois/evidencias/operacao.md`.
- **Deploy:** `infra/oci/scripts/deploy-release.sh` sobe só `db frontend backend proxy`, sem `--remove-orphans`. Por isso, serviços do overlay sobrevivem aos deploys, mas não são ativados por eles.
- **Collector** (`infra/observability/otel-collector.yml`): pipelines `metrics` (Prometheus) e `traces` (Tempo), mais o processador `attributes/sanitize`. Não há pipeline `logs`.
- **Backend** (`Program.cs`, linhas 35 a 48):
  - `AddOpenTelemetry().WithTracing(...).WithMetrics(...)`, sem `WithLogging`;
  - Serilog é referenciado no `.csproj`, mas não está configurado;
  - os logs usam `LoggerMessage.Define` (EventId 1101: "API request correlation {CorrelationId} status {Status}").
- **Grafana 13.3.2:**
  - `provisioning/alerting/README.md` é um esboço e `test_observability_stack.py` afirma que o diretório existe "sem regras";
  - a publicação em `127.0.0.1:3000` não funciona porque a rede `observability` é `internal: true`, então o acesso usado é um túnel SSH até o IP interno do contêiner.
- **Rotação de logs:** só nos 4 serviços de `docker-compose-prod.yml`. `test_automatic_deployment.py` fixa esse conjunto exato.
- **k6** (`infra/testing/load/`):
  - `ALLOW_REMOTE=yes` obrigatório, até 10 VUs, até 120 s, aborto com erro de 5% ou mais;
  - não há limiar de latência;
  - `products` exige `TOKEN`.
- **Security list da VNet do Terraform:** 22 (restrita a `admin_cidr`), 80 e 443. O host de recuperação está fora do Terraform.
- **OCI CLI** na máquina do operador: versão 3.94.0, perfis `DEFAULT` e `LABON_GOAL`, região `sa-saopaulo-1`; os comandos de Bastion estão disponíveis.

## Arquitetura proposta

```text
backend --OTLP traces/metrics/logs--> otel-collector --metrics--> Prometheus --+
                                            |--traces---> Tempo ------------+--> Grafana (datasources + alertas)
                                            '--logs-----> Loki -------------+
Portainer CE --(docker.sock, leitura e escrita)--> Docker do host
Operador --OCI CLI (Bastion port-forwarding ou SSH)--> 127.0.0.1 / IP interno --> Grafana:3000, Portainer:9443
```

### Logs

- **Backend:** `builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = false; o.AddOtlpExporter(... "/v1/logs" ...) })`, só quando `Observability:Enabled`. `BuildOtlpSignalEndpoint(endpoint, "logs")` monta o endpoint, e o console continua ativo.
- **Collector:**
  - pipeline `logs: receivers [otlp] → processors [memory_limiter, attributes/sanitize, transform/redact-logs, batch] → exporters [otlphttp/loki]`;
  - `transform/redact-logs` substitui padrões de e-mail, `Bearer <token>`, JWT e IPv4/IPv6 no `body` por `[redigido]`;
  - `otlphttp/loki` aponta para o endpoint OTLP nativo do Loki (`http://loki:3100/otlp`).
- **Loki:**
  - imagem `grafana/loki` fixada por versão e digest, no modo monolítico com armazenamento local;
  - `limits_config.retention_period: 168h` e compactor com retenção habilitada;
  - limites de 256 MiB e 0,5 CPU, volume `loki_data`;
  - redes `observability` (interna) e backend, como os demais.
- **Grafana:**
  - datasource `labon-loki` com `derivedFields` ligando `trace_id` ao datasource `labon-tempo`;
  - no Tempo, `tracesToLogsV2` apontando para `labon-loki`.

### Alertas

`infra/observability/grafana/provisioning/alerting/labon-alerts.yml` (esquema de provisionamento de alerting do Grafana, `apiVersion: 1`), pasta "LabOn". O `README.md` do diretório deixa de ser esboço. Não há contact point externo: o estado só aparece no painel e na lista de alertas.

| Regra | Consulta (Prometheus) | Condição | Pendência |
|---|---|---|---|
| API indisponível | `up{job="labon-otel-collector"}` combinado com `sum(rate(labon_http_requests_total[5m]))` | sem requisições ou alvo fora | 2 min |
| Taxa de 5xx | `sum(rate(labon_http_requests_total{status=~"5.."}[5m])) / sum(rate(labon_http_requests_total[5m]))` | > 5% | 5 min |
| Latência p95 | `histogram_quantile(0.95, sum by (le) (rate(labon_http_duration_seconds_bucket[5m])))` | > 1,5 s | 10 min |
| Memória do host | `1 - node_memory_MemAvailable_bytes / node_memory_MemTotal_bytes` | > 85% | 10 min |

Os limiares são suposições iniciais, revisadas com os dados da carga (T008). A regra de disponibilidade usa as métricas de requisições porque não há blackbox exporter, e adicioná-lo ficaria fora do orçamento de memória.

### Portainer

- Arquivo `infra/management/compose.yml` (overlay próprio, para não misturar com a observabilidade), com o serviço `portainer`:
  - `portainer/portainer-ce` LTS fixado por versão e digest;
  - `mem_limit: 192m`, `cpus: 0.25`, `no-new-privileges` e volume `portainer_data`;
  - `/var/run/docker.sock` montado, o que é necessário para a gestão e está registrado como risco aceito;
  - sem `ports`, apenas `expose: 9443`, na rede `management` (`internal: true`).
- A senha inicial de admin vem de um arquivo de segredo (`--admin-password-file`) em `/opt/labon/secrets/portainer-admin-password`, com permissão 0600.
- Acesso por túnel até o IP interno do contêiner, o mesmo padrão já usado para o Grafana.
- O roteiro em `infra/management/README.md` traz os comandos de `oci bastion session create-port-forwarding` (ou SSH direto com a chave do operador), sem nenhuma chave no repositório.

### Rotação de logs

- Âncora `x-logging` (`json-file`, `10m` × 3) aplicada a `otel-collector`, `prometheus`, `tempo`, `node-exporter`, `grafana`, `loki` e `portainer`.
- `test_automatic_deployment.py` continua fixando apenas os 4 serviços de produção. Os testes de overlay cobrem os demais.

### Carga

- `scenarios.js` ganha um limiar opcional de latência (`P95_MS`, padrão desligado), para manter os testes atuais.
- Roteiro `infra/testing/load/README.md`, seção "Ambiente publicado":
  - pré-condições (janela, aviso à equipe, conta sintética de Mentorado criada pelo Administrador);
  - rampa 1, 3 e 5 VUs por 60 s em cada cenário, totalizando no máximo 120 s por execução;
  - coleta de p95, p99 e erro, e correlação no Grafana;
  - remoção da conta.
- O token é obtido por login com a conta sintética e passado por variável de ambiente, nunca gravado.

## Fluxos e componentes

Ativação no host, manual e documentada:

1. `docker compose -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet`.
2. `up -d loki otel-collector grafana backend`.
3. `up -d portainer`.
4. Verificação por túnel.

## Contratos e APIs

- Endpoint OTLP de logs: `<Observability:OtlpEndpoint>/v1/logs`.
- Esquema dos arquivos de provisionamento do Grafana (datasources e alerting).
- Variáveis do k6: `BASE_URL`, `ALLOW_REMOTE`, `SCENARIO`, `VUS`, `DURATION`, `TOKEN` e `P95_MS` (nova, opcional).

## Dados e migrações

Volumes novos: `loki_data` e `portainer_data`. Nenhuma mudança no banco.

## Segurança, privacidade e permissões

- Sem portas publicadas novas (RNF-001), verificado por teste de contrato e por varredura externa (`nmap -Pn -p 1-10000` a partir da máquina do operador).
- O `docker.sock` no Portainer dá controle total do host. Mitigações:
  - acesso só por túnel;
  - senha forte em arquivo;
  - versão fixada;
  - telemetria do Portainer desativada (`--no-analytics`).
- Logs: sanitização por atributos e por padrões no corpo. O teste de integração do backend garante que senha e token não aparecem nos templates de log.
- A conta sintética usa um e-mail de domínio de teste, perfil Mentorado, e é removida ao fim.

## Falhas, observabilidade e operação

- Loki fora do ar: o Collector descarta após as tentativas, e o backend não é afetado porque a exportação é assíncrona. Teste no laboratório da CI: Loki parado → health 200.
- Pressão de memória: há alerta de memória do host, e cada serviço tem `mem_limit`.
- Reversão: `docker compose ... stop portainer loki` e remoção do pipeline de logs com `Observability:Logs:Enabled=false`, uma flag nova com padrão `true` quando a observabilidade está ativa.

## Compatibilidade, disponibilização e reversão

- O backend só exporta logs com a observabilidade habilitada, então os ambientes sem overlay não mudam.
- O deploy automático preserva os serviços (CA-006), verificado com `test_automatic_deployment.py` estendido: o deploy nunca menciona `loki` ou `portainer`.

## Estratégia TDD e pirâmide de testes

### RED

- `ObservabilityTests.cs`: o endpoint de logs termina em `/v1/logs`; com a observabilidade habilitada, o `ILoggerProvider` do OpenTelemetry é registrado; com `Observability:Logs:Enabled=false`, não é.
- `test_observability_stack.py`:
  - existe pipeline `logs` com o exportador para o Loki e `transform/redact-logs`;
  - o Loki tem retenção ≤ 168 h, imagem fixada por digest, `mem_limit`, sem `ports`;
  - o datasource `labon-loki` existe com `derivedFields` para o Tempo;
  - o diretório de alerting contém as 4 regras com os UIDs esperados. Esse teste substitui a asserção "sem regras".
- `test_management_stack.py` (novo): o Portainer é fixado por digest, sem `ports`, em rede interna, com `mem_limit` e com senha por arquivo.
- `test_observability_stack.py`: todo serviço do overlay tem `logging` limitado.
- `test_automatic_deployment.py`: o deploy não cita serviços dos overlays.
- `test_load_scenarios.py`: com `P95_MS=500`, o threshold `http_req_duration` aparece; sem a variável, não aparece.
- Laboratório de observabilidade (`run_observability_load_lab.py`): consulta ao Loki (`/loki/api/v1/query_range`) pelo `trace_id` da requisição sintética, com resultado não vazio e sem e-mail.

### GREEN

Configuração mínima de cada componente, na ordem: backend, Collector/Loki/Grafana, alertas, Portainer, carga.

### REFACTOR

Extrair a âncora de logging comum para um arquivo de fragmentos, se o Compose v5 permitir `include` sem quebrar a ordem dos overlays. Caso contrário, manter a âncora duplicada e coberta por teste.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Backend | `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~Observability` | Backend quality | — |
| Contratos de infra | `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v` | `workflow-quality` | — |
| Compose | `docker compose -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml config --quiet` | — | Adicionar ao `workflow-quality` (T006) |
| Collector | `docker run --rm -v ... otel/opentelemetry-collector-contrib:<versão> validate --config ...` | — | Adicionar ao `workflow-quality` (T006) |
| Laboratório | `python .github/scripts/run_observability_load_lab.py` | `observability-load-lab.yml` (PR) | Estendido com o Loki |
| Operação | Roteiros nos READMEs | — | Evidências manuais em `evidencias/` |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001 | `infra/management/compose.yml` | `test_management_stack.py` | Captura do Portainer (T007) |
| RF-002 | `infra/management/README.md`, `infra/observability/README.md` | Revisão do roteiro | Sessão por túnel registrada (T007) |
| RF-003 | `Program.cs`, `otel-collector.yml`, Loki, datasource | `ObservabilityTests.cs`, `test_observability_stack.py`, laboratório | Consulta por `trace_id` (T007) |
| RF-004 | `provisioning/alerting/labon-alerts.yml` | `test_observability_stack.py` | Alerta `Firing`/`Normal` (T007) |
| RF-005 | `scenarios.js`, `README.md` de carga | `test_load_scenarios.py` | `evidencias/T008.md` |
| RNF-001 | Composes | `test_management_stack.py`, `test_observability_stack.py`, `nmap` | T007 |
| RNF-002 | `mem_limit` | Contrato | Medição de memória antes e depois (T007) |
| RNF-003 | `transform/redact-logs`, templates de log | `test_observability_stack.py`, laboratório | Amostra de logs (T007) |
| RNF-004 | Loki e `logging` | `test_observability_stack.py` | — |
| RNF-005 | `config.js`, `scenarios.js` | `test_load_scenarios.py` | T008 |
| RNF-006 | `deploy-release.sh` | `test_automatic_deployment.py` | Deploy observado (T007) |
| CA-001 | Portainer | Contrato | T007 |
| CA-002 | Composes, security list | Contrato e varredura | T007 |
| CA-003 | Pipeline de logs | Laboratório | T007 |
| CA-004 | Alertas | Contrato e teste controlado | T007 |
| CA-005 | Retenção e rotação | Contrato | — |
| CA-006 | Deploy | Contrato e observação | T007 |
| CA-007 | Carga | Roteiro | T008 |

## Alternativas e decisões

| Decisão | Alternativas | Recomendação | Escolha confirmada | Consequências |
|---|---|---|---|---|
| Painel | Portainer, Dockge, Dockhand | Portainer CE | Portainer CE | Exige `docker.sock` |
| Acesso | Túnel SSH, subdomínio com login | Túnel | Túnel pelo OCI CLI | Sem portas novas |
| Host | recovery, recuperar prod | recovery | recovery | Divergência do Terraform registrada |
| Coleta de logs | OTLP, agente no Docker, os dois | OTLP | OTLP | Sem logs do Caddy e do PostgreSQL no Loki |
| Notificação | Grafana, e-mail, webhook | Grafana | Grafana | Sem credenciais novas |
| Overlay do Portainer | Dentro do overlay de observabilidade; overlay próprio | Overlay próprio (técnica) | Overlay próprio | Ativação e reversão independentes |

## Riscos e mitigação

- **`docker.sock` no Portainer:** risco aceito, com acesso só por túnel e senha em arquivo. Registrado em `SECURITY.md`.
- **Memória do host:** os limites somam 448 MiB novos (Loki 256 + Portainer 192). Mede-se a memória livre antes e depois, com rollback se ficar abaixo de 15%.
- **Divergência com o Terraform:** registrada no README de operação; reconciliar fica para uma issue futura.
- **Carga afetar usuários:** janela combinada, máximo de 5 VUs, aborto automático.

## Perguntas abertas

- Janela da execução operacional (T007 e T008), a combinar com o usuário na execução.
