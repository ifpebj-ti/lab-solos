# Observabilidade local do LabOn

Este overlay prepara Prometheus para métricas, Tempo para traces, Loki para logs, Grafana para consulta e node-exporter para sinais de CPU, memória, disco e carga do host. O OpenTelemetry Collector recebe OTLP somente pela rede privada já usada pelo backend e aplica uma lista explícita de remoção de atributos antes de exportar. As imagens são fixadas por versão e digest.

## Rede e acesso

`compose.yml` é um arquivo de extensão de `docker-compose-prod.yml`. Execute os comandos a partir de `/opt/labon` e sempre liste o Compose de produção primeiro. A definição parcial de `backend` ativa a instrumentação e define a URL base `http://otel-collector:4318`; o backend configura explicitamente os caminhos HTTP Protobuf `/v1/traces` e `/v1/metrics` para os respectivos sinais. As demais opções e redes do backend continuam vindo do arquivo de produção. O collector conecta-se à rede Docker privada `labon_private_network` por padrão. Se o projeto Compose foi criado com outro nome, configure `LABON_PRIVATE_NETWORK` no arquivo privado de ambiente.

Antes de ativar, confirme o domínio público em uso, compare seus registros DNS com o IP público da VNIC e verifique que o projeto `labon` está ativo nessa instância. O nome da instância ou do compartimento, isoladamente, não identifica qual host atende o tráfego público. Se os sinais não coincidirem, interrompa a implantação até identificar o destino correto.

O Compose restringe Grafana a 127.0.0.1:3000; Prometheus, Tempo, node-exporter e as portas OTLP/Prometheus do collector não são publicadas no host. Na VM OCI validada em 2026-12-03, a publicação em loopback estava definida na configuração, mas não havia listener de host em runtime; Grafana ficou somente na rede Docker interna e foi acessado por túnel SSH ao IP interno atual do container. Nunca exponha esses serviços em interface pública.

O node-exporter roda sem privilégios, com capabilities removidas, filesystem de contêiner somente leitura e mounts de `/proc`, `/sys` e `/` do host em leitura. Não monta o socket do Docker. O perfil define limites de memória total de aproximadamente 1,3 GiB (1312 MiB, com 192 MiB para o Collector e 384 MiB para o Grafana) e CPU total de 1,85 núcleo. Isso é um teto de configuração, não uma medição de consumo ou prova de que a VM tem capacidade disponível. Confirme memória e disco antes de ativar o overlay.

## Preparar segredo e configuração

1. Armazene uma senha administrativa forte no gerenciador aprovado pela equipe. Não coloque o valor em argumentos, histórico do shell, repositório, issue ou relatório.
2. Na VM, crie um arquivo legível pelo UID 472 usado pelo Grafana e restrito aos operadores:

   ```bash
   sudo install -d -o root -g 472 -m 0750 /opt/labon/secrets
   sudoedit /opt/labon/secrets/grafana-admin-password
   sudo chown root:472 /opt/labon/secrets/grafana-admin-password
   sudo chmod 0440 /opt/labon/secrets/grafana-admin-password
   ```

3. Copie `infra/observability/.env.example` para `infra/observability/.env`, confirme o caminho do arquivo e o nome real da rede privada, e restrinja a leitura:

   ```bash
   install -m 0600 infra/observability/.env.example infra/observability/.env
   ```

   O arquivo contém apenas caminhos e nomes de rede; não adicione a senha nele. O Compose lê o secret diretamente do arquivo indicado por `GRAFANA_ADMIN_PASSWORD_FILE`.

Se a senha administrativa precisar ser redefinida, faça primeiro uma cópia protegida do volume de dados do Grafana com o serviço parado. Depois passe o arquivo de senha à CLI por stdin; não use `--password <valor>` nem coloque o valor no histórico ou nos argumentos do processo:

```bash
set -euo pipefail
BACKUP="/opt/labon/backups/grafana-data-pre-admin-reset-$(date -u +%Y%m%dT%H%M%SZ).tar.gz"
GRAFANA_STOPPED=0
restart_grafana() {
  if [ "$GRAFANA_STOPPED" = 1 ]; then sudo docker start labon-grafana-1 >/dev/null; fi
}
trap restart_grafana EXIT
sudo install -d -o root -g root -m 0700 /opt/labon/backups
test ! -e "$BACKUP"
sudo docker stop labon-grafana-1 >/dev/null
GRAFANA_STOPPED=1
sudo tar --numeric-owner -czf "$BACKUP" -C /var/lib/docker/volumes/labon_grafana_data/_data .
sudo chmod 0600 "$BACKUP"
sudo tar -tzf "$BACKUP" | grep -E '(^|/)grafana\.db$' >/dev/null
sudo docker start labon-grafana-1 >/dev/null
GRAFANA_STOPPED=0
sudo sh -c 'cat /opt/labon/secrets/grafana-admin-password | docker exec -i labon-grafana-1 grafana cli admin reset-admin-password --password-from-stdin'
```

Confirme que o serviço voltou saudável e valide o login pelo túnel SSH. Se a cópia do volume falhar, reinicie o contêiner Grafana antes de encerrar a sessão.

## Conferir e ativar em ambiente preparado

Use uma janela aprovada, confirme o backup e a capacidade disponível. Teste primeiro em ambiente isolado com dados sintéticos. A configuração combinada pode ser validada sem iniciar contêineres:

```bash
docker compose \
  --env-file /opt/labon/.env \
  --env-file /opt/labon/infra/observability/.env \
  -f /opt/labon/docker-compose-prod.yml \
  -f /opt/labon/infra/observability/compose.yml \
  config --quiet
```

Depois de revisar a saída sem imprimir configuração não sanitizada, ative o backend instrumentado e os serviços de consulta:

```bash
docker compose \
  --env-file /opt/labon/.env \
  --env-file /opt/labon/infra/observability/.env \
  -f /opt/labon/docker-compose-prod.yml \
  -f /opt/labon/infra/observability/compose.yml \
  up -d backend otel-collector prometheus tempo node-exporter grafana
```

O backend é recriado com a exportação ligada. A validação operacional T007 confirmou a instalação e a telemetria no host que atende o DNS público; veja o [registro sanitizado T005](../../.codex/docs/specs/observabilidade-e-carga/evidencias/T005.md). Não execute a ativação em produção sem revisar backup, capacidade e janela.

Confira o estado sem imprimir variáveis de ambiente ou configuração:

```bash
docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env \
  -f /opt/labon/docker-compose-prod.yml -f /opt/labon/infra/observability/compose.yml ps
ss -ltn | grep '127.0.0.1:3000'
curl --fail --silent --show-error http://127.0.0.1:3000/api/health
curl --silent --output /dev/null --write-out '%{http_code}\n' \
  http://127.0.0.1:3000/api/admin/settings
```

Se a publicação estiver ativa, `docker port labon-grafana-1` e `ss` devem mostrar somente `127.0.0.1:3000`, nunca `0.0.0.0:3000` ou o endereço público. Nesse caso, a saúde deve responder HTTP 200 e o endpoint administrativo anônimo, HTTP 401. Esses são comandos de verificação pós-implantação; a validação local do Compose não comprova esses resultados.

Em uma VM OCI validada em 2026-12-03, o Docker manteve `HostIp=127.0.0.1` na configuração do contêiner, mas não ativou a publicação em runtime (`docker port` vazio e sem listener do host). Como o Grafana continua somente na rede Docker `internal`, use um túnel SSH diretamente ao IP privado atual do contêiner, sem publicar portas adicionais. Consulte o endereço antes de cada túnel, pois ele pode mudar após recriação:

```bash
GRAFANA_IP="$(ssh -o StrictHostKeyChecking=yes ubuntu@<endereco-da-vm> 'docker inspect --format "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}" labon-grafana-1')"
ssh -o StrictHostKeyChecking=yes -N -L "127.0.0.1:3000:${GRAFANA_IP}:3000" ubuntu@<endereco-da-vm>
```

Se a publicação em loopback estiver ativa, abra o túnel SSH autenticado padrão a partir da estação do operador:

```bash
ssh -N -L 3000:127.0.0.1:3000 ubuntu@<endereco-da-vm>
```

Então acesse `http://127.0.0.1:3000` e entre com a conta administrativa Grafana. O dashboard provisionado `LabOn — Operação` apresenta volume por rota/status, latência p95, CPU e memória do host. O datasource Tempo permite pesquisar traces por trace ID. Registre apenas identificadores sintéticos e resultados agregados; não anexe traces brutos ou dados de usuários.

Antes de ativar a stack, verifique os recursos disponíveis na VM e o espaço do
filesystem onde o Docker mantém os volumes:

```bash
free -h
df -h /var/lib/docker
```

## Logs, Loki e verificação de saúde

O Loki roda em modo monolítico, com armazenamento local `filesystem` (`store: tsdb`, `schema: v13`), volume próprio `loki_data`, limites de 256 MiB e 0,5 CPU e sem portas publicadas. Ele participa somente da rede interna `observability`; não entra na rede do banco. A retenção é de 168 horas (`limits_config.retention_period`), aplicada pelo compactor. O `allow_structured_metadata` mantém `trace_id` e `span_id` como metadados estruturados, não como rótulos.

O pipeline `logs` do Collector recebe OTLP e aplica `memory_limiter`, `attributes/sanitize`, `transform/redact-logs` e `batch` antes de exportar para `http://loki:3100/otlp` (o exportador acrescenta `/v1/logs`). O `transform/redact-logs` troca por `[redigido]` o que parecer e-mail, token `Bearer`, JWT, IPv4 e IPv6 no corpo do log. É uma defesa em profundidade: a aplicação não deve registrar esses dados. Se o Loki estiver fora do ar, o Collector descarta o lote após as tentativas e o backend não é afetado.

O receptor `httpcheck` consulta `http://backend:8080/health` a cada 30 s, com o cabeçalho `Host: labon.nmvr.me` para passar pelo filtro AllowedHosts de produção. O processador `attributes/httpcheck` remove `http.status_code`, o que deixa uma série `httpcheck_status` por classe de status (por exemplo `http_status_class="2xx"`).

Todos os serviços do overlay (exceto o override parcial de `backend`) usam o driver `json-file` com `max-size: 10m` e `max-file: 3`.

### Ordem de ativação

O deploy automático atualiza o backend antes de o Collector ter o pipeline de logs. Por isso `Observability__Logs__Enabled` vem de `OBSERVABILITY_LOGS_ENABLED`, com padrão `false`. Execute em `/opt/labon`, nesta ordem:

1. Valide a configuração combinada:

   ```bash
   docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env \
     --env-file /opt/labon/infra/management/.env \
     -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml \
     config --quiet
   ```

2. Suba Loki, Collector e Grafana (mesmos `--env-file` e `-f` do passo 1):

   ```bash
   docker compose ... up -d loki otel-collector grafana
   ```

3. Defina `OBSERVABILITY_LOGS_ENABLED=true` em `/opt/labon/infra/observability/.env` e recrie o backend: `docker compose ... up -d backend`.
4. Suba o Portainer: `docker compose ... up -d portainer`.
5. Verifique por túnel (abaixo): datasources `LabOn Loki` e `LabOn Tempo`, e uma consulta LogQL.

### Reversão

```bash
docker compose ... stop portainer loki
# OBSERVABILITY_LOGS_ENABLED=false em /opt/labon/infra/observability/.env
docker compose ... up -d backend
```

Se houver arquivo de regras de alerta provisionado, remova-o e reinicie o Grafana (`docker compose ... restart grafana`). Os volumes são preservados; não use `down -v`.

### Acesso por túnel

Grafana e Portainer não são publicados. Abra uma sessão SSH com o bastion (`oci bastion session create-managed-ssh`) ou SSH direto, consulte os IPs internos atuais dos contêineres e abra o túnel:

```bash
docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' <contêiner>
ssh -L 3000:<ip-grafana>:3000 -L 9443:<ip-portainer>:9443 <host>
```

Consulta de referência no Explore (Loki), usando apenas identificadores sintéticos ou de teste (`trace_id` é metadado estruturado):

```logql
{service_name="labon-backend"} | trace_id="<id>"
```

No Tempo, o link de traces para logs usa `service.name` e filtra pelo ID do trace; no Loki, o campo derivado abre o trace no Tempo.

## Retenção e exclusões

Prometheus retém no máximo sete dias e 1 GiB, o que ocorrer primeiro. Tempo e Loki retêm traces e logs por 168 horas. Os quatro armazenamentos (Prometheus, Tempo, Loki e Grafana) usam volumes separados. O collector remove caminho/query de URL, IP, usuário, SQL, corpo, mensagem de exceção e cabeçalhos de autorização. A instrumentação da API também usa somente método, rota parametrizada, status, duração e correlação criada no servidor. Esses filtros devem ser preservados ao atualizar a configuração.

Retenção limitada não substitui revisão periódica do espaço em disco. A remoção dos serviços preserva os volumes; a exclusão dos volumes apaga o histórico operacional e exige decisão explícita do responsável.

## Reversão e diagnóstico

Para desligar a instrumentação da API, recrie apenas o backend usando o Compose de produção, sem o override, e em seguida pare os serviços de observabilidade:

```bash
docker compose --env-file /opt/labon/.env -f /opt/labon/docker-compose-prod.yml up -d backend
docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env \
  -f /opt/labon/docker-compose-prod.yml -f /opt/labon/infra/observability/compose.yml \
  stop otel-collector prometheus tempo node-exporter grafana
```

Para diagnóstico local, consulte logs limitados dos serviços sem acompanhar
indefinidamente nem copiar valores de ambiente:

```bash
docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env \
  -f /opt/labon/docker-compose-prod.yml -f /opt/labon/infra/observability/compose.yml \
  logs --tail 200 --timestamps grafana prometheus tempo otel-collector node-exporter
```
Isso mantém os volumes para eventual retomada. Não use `down -v`. Consulte localmente os logs de cada serviço e compartilhe somente o código de falha, horário, versão e resumo sanitizado. Ausência de amostras pode indicar collector inativo, rota não resolvida, endpoint incorreto ou scrape indisponível; confirme a saúde de cada componente sem copiar saída que contenha ambiente ou segredos.

## Validação local

Os contratos estáticos ficam em `../../.github/scripts/tests/test_observability_stack.py` e podem ser executados com:

```bash
python -m unittest discover -s .github/scripts/tests -p test_observability_stack.py -v
```

O teste de configuração deve combinar o Compose de produção e este overlay, com as variáveis de exemplo e um arquivo de senha temporário vazio. `config --quiet` valida o merge e a sintaxe do Compose; não comprova que as imagens iniciam, que a capacidade é suficiente, nem que há métricas ou traces no ambiente.

## Atualização automática e preservação do overlay

O timer `labon-update.timer` verifica releases estáveis a cada cinco minutos. O serviço `labon-update.service` executa `/opt/labon/infra/oci/scripts/update-from-github.sh`, que chama o `deploy-release.sh` configurado no host.

O deploy e o rollback não usam --remove-orphans: o overlay compartilha o projeto Compose labon, embora seus serviços não pertençam ao arquivo base. O PR #542 removeu essa opção. O PR #544 (merge commit 590b966) fez o script combinar Compose e env-files base e de observabilidade para config, pull, up, health e rollback quando o env privado existe; se o env existir sem o Compose correspondente, o script falha antes de chamar Docker. O script instalado na instância do DNS foi verificado com SHA-256 começando em 795c44f; a versão anterior está protegida em backup root:root 0600.

O overlay acrescenta Observability__Enabled=true e Observability__OtlpEndpoint ao backend. O deploy-release.sh agora inclui os caminhos base + overlay e env-files correspondentes, preservando essas variáveis também no rollback. No host, o deploy 2.9.1 passou com a configuração já convergida; para provar que o overlay chega a um novo processo, T007 recriou somente o backend 2.9.1 usando os dois Compose e --no-deps --force-recreate, sem reiniciar o banco.

```bash
sudo docker compose \
  --env-file /opt/labon/.env \
  --env-file /opt/labon/infra/observability/.env \
  -f /opt/labon/docker-compose-prod.yml \
  -f /opt/labon/infra/observability/compose.yml \
  up -d --no-deps --wait --wait-timeout 120 \
  backend otel-collector prometheus tempo node-exporter grafana
```

A validação T007 confirmou que a recriação isolada preservou OTLP, saúde, métricas, traces e volumes; o banco manteve o mesmo container e zero reinícios. Um rollback automatizado foi exercitado com uma falha sintética antes do Docker aplicar a versão candidata 2.9.0; o script usou o Compose combinado para recuperar 2.9.1 e registrou “Rollback para 2.9.1 concluído”. A versão 2.9.0 não foi aplicada. Os detalhes e limites estão no [registro T005](../../.codex/docs/specs/observabilidade-e-carga/evidencias/T005.md).

## Overlay do laboratório de CI

O workflow de laboratório combina a stack E2E sintética, este overlay e `docker-compose-observability-lab.yml` em um projeto Compose exclusivo no runner Linux. O overlay de CI remove todas as publicações de porta herdadas; os quatro serviços consultados permanecem somente nas redes Docker marcadas como internas. O runner valida as sub-redes e os IPs dos containers e cria relays temporários que escutam exclusivamente em `127.0.0.1`. A rede E2E não tem gateway de saída e o nome da rede privada do backend é calculado a partir do nome fixo e descartável do projeto.

O workflow cria uma senha Grafana aleatória em arquivo temporário, verifica a recusa de consultas anônimas e faz consultas de métricas/traces pelo loopback. Os relays só aceitam conexões locais e encaminham para endereços dentro das sub-redes internas validadas; nenhum serviço publica uma porta Docker no runner. Ao final, os relays são fechados e o workflow executa `docker compose down --volumes --remove-orphans`; os volumes contêm somente dados sintéticos deste job. O overlay de CI não altera o overlay usado na VM.

O runner coleta sinais do host Linux efêmero e valida a telemetria de uma requisição sintética. Esse resultado confirma o fluxo integrado da CI e não é medição nem indicação de capacidade da VM de produção.
