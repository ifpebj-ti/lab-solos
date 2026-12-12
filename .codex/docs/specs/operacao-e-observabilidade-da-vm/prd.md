# PRD: Gestão de contêineres, logs, alertas e carga no ambiente publicado

- Status: aprovado
- Issue: #559
- Responsável: Nathan
- Atualizado em: 2026-12-12
- Validação de descoberta: confirmada

## Contexto e problema

O `labon.nmvr.me` (167.234.229.133) é servido pela VM `labon-recovery-20261014`, que roda a pilha de produção e o overlay de observabilidade (`infra/observability/compose.yml`: OpenTelemetry Collector, Prometheus, Tempo, Grafana e node-exporter). A VM `labon-prod`, gerida pelo Terraform, não atende o domínio.

Faltam três itens da avaliação de infraestrutura:

- **Gestão de contêineres (#558):** não há painel de gerenciamento; a operação é feita por SSH e Docker Compose.
- **Logs e alertas (#559):**
  - O Collector tem pipelines apenas de métricas e traces.
  - O backend não exporta logs por OTLP, e os logs ficam só no `json-file` do Docker.
  - O diretório de alertas do Grafana é um esboço, e os serviços de observabilidade não têm rotação de logs.
- **Carga no ambiente publicado (#560):** os cenários k6 rodaram só no runner da CI e numa pilha isolada, nunca contra o ambiente publicado.

## Objetivo e métricas de sucesso

- Painel de gerenciamento em operação no host publicado, sem novas portas públicas.
- Logs do backend consultáveis no Grafana e correlacionados por `trace_id`.
- Regras de alerta mínimas provisionadas por arquivo e testadas.
- Um teste de carga controlado contra `labon.nmvr.me`, com p95, p99 e taxa de erro registrados e análise de gargalos.

## Usuários e jornadas

- **Operador (equipe):** abre um túnel pelo OCI CLI, acessa o Portainer e o Grafana, consulta contêineres, logs e alertas.
- **Avaliador:** confere as evidências (capturas datadas, configuração versionada, resultados de carga) sem acesso privilegiado.

## Escopo

### Incluído

- Portainer CE com versão fixada no host `labon-recovery-20261014`, acessível só por túnel.
- Loki no overlay de observabilidade.
- Pipeline de logs no Collector, com sanitização.
- Exportação OTLP de logs no backend.
- Datasource Loki no Grafana, com correlação trace ↔ log.
- Regras de alerta do Grafana provisionadas por arquivo, sem notificação externa: API indisponível, taxa de 5xx, latência p95 e memória do host.
- Rotação de logs nos serviços do overlay.
- Roteiro de acesso por túnel aberto pelo OCI CLI, documentado.
- Teste k6 controlado no ambiente publicado (cenários `health` e `products`) com conta sintética, rampa de até 5 VUs e até 120 s, mais a análise.

### Fora de escopo

- Corrigir a VM `labon-prod` ou a divergência entre o Terraform e o host publicado (registrada como risco).
- Notificação de alertas por e-mail, Discord ou outros canais.
- Coleta de logs do Caddy e do PostgreSQL por agente com acesso ao `docker.sock`.
- Testes de estresse, de capacidade máxima ou destrutivos.
- Expor Portainer ou Grafana publicamente.

## Requisitos funcionais

### RF-001 — Plataforma de gerenciamento de contêineres

O Portainer CE roda no host publicado, lista os contêineres do LabOn e exige login de administrador.

### RF-002 — Acesso administrativo por túnel

Portainer e Grafana são acessados apenas por túnel: sessão SSH aberta a partir da máquina do operador (Bastion gerenciado pelo OCI CLI ou SSH direto) com encaminhamento local até o IP interno do contêiner. O roteiro está documentado.

### RF-003 — Agregação de logs do backend

Os logs do backend são exportados por OTLP ao Collector, que os sanitiza e envia ao Loki. O Grafana permite consultá-los e filtrá-los por `trace_id`.

### RF-004 — Alertas provisionados

Regras de alerta versionadas cobrem: health da API indisponível (verificado periodicamente, mesmo sem tráfego), taxa de respostas 5xx acima do limite, latência p95 acima do limite e memória do host acima do limite (apoio ao RNF-002). O estado delas aparece no Grafana.

### RF-005 — Teste de carga no ambiente publicado

Os cenários `health` e `products` rodam contra `https://labon.nmvr.me` em janela combinada, com conta sintética. O resultado registra data, versão, VUs, duração, p95, p99 e taxa de erro, e a análise compara com a pilha isolada.

## Requisitos não funcionais

### RNF-001 — Nenhuma porta pública nova

A lista de segurança da VM e os serviços publicados continuam expondo apenas 22 (restrita), 80 e 443.

### RNF-002 — Orçamento de recursos

Os serviços novos (Portainer e Loki) somam no máximo 512 MiB de limite de memória, e o host mantém pelo menos 15% de memória livre em operação normal.

### RNF-003 — Logs sem dados sensíveis

Os logs agregados não contêm senhas, tokens, corpo de requisição, e-mail nem IP do cliente.

### RNF-004 — Retenção limitada

O Loki retém logs por no máximo 7 dias, como o Prometheus e o Tempo. Todos os serviços do overlay têm rotação de logs do Docker.

### RNF-005 — Carga segura

O teste de carga aborta automaticamente acima de 5% de erro, não passa de 5 VUs nem de 120 s por execução (limites aplicados pelo próprio script quando o alvo é remoto), e a conta sintética é removida ao final.

### RNF-006 — Deploy preserva o overlay

Deploys e rollbacks automáticos não removem nem recriam Portainer, Loki ou seus volumes. Isso mantém o comportamento já garantido para o overlay de observabilidade (#519).

## Critérios de aceitação

### CA-001 — Portainer em operação (RF-001, RNF-002)

- Dado o host publicado após a implantação
- Quando o operador acessa o Portainer pelo túnel e faz login
- Então vê os contêineres `proxy`, `frontend`, `backend`, `db` e os do overlay, e o Portainer roda com limite de memória definido
- Falha observável: Portainer inacessível pelo túnel, sem login ou sem os contêineres do LabOn

### CA-002 — Sem exposição pública (RF-002, RNF-001)

- Dado um cliente externo sem túnel
- Quando tenta acessar o Portainer e o Grafana pelo IP público ou pelo domínio
- Então a conexão é recusada ou dá 404, e a varredura das portas do host mostra apenas 22, 80 e 443
- Falha observável: qualquer painel respondendo fora do túnel

### CA-003 — Logs correlacionados (RF-003, RNF-003)

- Dada uma requisição sintética com `trace_id` conhecido
- Quando o operador filtra o Loki por esse `trace_id` no Grafana
- Então vê a linha de log da requisição e navega até o trace no Tempo; amostras de logs não têm e-mail, token, IP nem corpo de requisição
- Falha observável: log ausente, sem `trace_id` ou com dado sensível

### CA-004 — Alertas disparam (RF-004)

- Dadas as regras provisionadas
- Quando o health da API fica indisponível num teste controlado (backend parado por até 5 minutos em janela combinada no host publicado)
- Então o alerta correspondente muda para `Firing` no Grafana e volta a `Normal` após a recuperação
- Falha observável: alerta não provisionado ou sem mudança de estado

### CA-005 — Retenção e rotação (RNF-004)

- Dada a configuração versionada
- Quando os testes de contrato da observabilidade rodam
- Então o Loki tem retenção ≤ 7 dias e todos os serviços do overlay têm rotação `json-file` limitada
- Falha observável: serviço sem `logging` limitado ou retenção maior

### CA-006 — Deploy preserva serviços (RNF-006)

- Dado um deploy automático de nova versão no host
- Quando o `deploy-release.sh` conclui
- Então Portainer e Loki continuam em execução, com os mesmos volumes
- Falha observável: serviço removido ou recriado sem volume

### CA-007 — Carga controlada registrada (RF-005, RNF-005)

- Dada a janela combinada e a conta sintética
- Quando os cenários rodam com `ALLOW_REMOTE=yes` contra `https://labon.nmvr.me`
- Então a evidência registra data, versão, VUs, duração, p95, p99 e taxa de erro de cada cenário, a análise de gargalos com métricas e traces do Grafana, e a remoção da conta sintética
- Falha observável: execução sem registro, acima dos limites ou com a conta sintética ainda ativa

## Estratégia de validação

- Testes de contrato em Python (`.github/scripts/tests/test_observability_stack.py` e novos): imagens fixadas, ausência de portas públicas, retenção, rotação, pipeline de logs e regras de alerta.
- Teste de integração do backend para a exportação de logs sanitizados.
- Laboratório de observabilidade da CI estendido com consulta ao Loki.
- Evidências operacionais no host (capturas datadas e saídas de comando sanitizadas).
- Execução k6 registrada.

## Dependências e riscos

- **Divergência entre Terraform e host publicado:** o host `labon-recovery-20261014` não é gerido pelo Terraform. Mudanças ficam documentadas no README de operação. A reconciliação está fora de escopo.
- **Memória:** a VM tem cerca de 4 GB. Loki e Portainer podem pressionar a memória. Mitigação: limites por serviço e medição antes/depois.
- **Acesso:** depende do OCI CLI configurado na máquina do operador (perfis `DEFAULT` e `LABON_GOAL`, região `sa-saopaulo-1`) e das chaves SSH do operador.
- O carregamento automático de serviços novos não está no `deploy-release.sh`. Os serviços são ativados manualmente, como o overlay atual.
- O teste de carga pode afetar usuários reais. Mitigação: janela combinada, limites e aborto automático.

## Suposições

- O OCI Bastion gerenciado (sessão SSH) pode ser usado na subnet do host publicado. Se não puder, o túnel é SSH direto com a chave do operador. Em ambos os casos o encaminhamento é feito com `ssh -L`, porque Grafana e Portainer não publicam portas no host.
- O Grafana 13 suporta alert rules e política de notificação provisionadas por arquivo, com um contact point sem destino real, mostrando o estado só no painel.

## Perguntas abertas

- Janela de horário para o teste de carga e o teste de alerta (definida na execução de T007/T008).

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Agrupamento | Um PRD para #558, #559 e #560 | Confirmado | Uma frente de operação |
| Ferramenta de gestão | Portainer CE | Confirmado | Lista todos os contêineres sem reorganizar os compose |
| Acesso aos painéis | Somente túnel | Via OCI CLI da máquina do operador | Sem portas novas; roteiro documentado |
| Host-alvo | `labon-recovery-20261014` | Confirmado | Divergência com o Terraform registrada como risco |
| Coleta de logs | OTLP do backend via Collector | Confirmado | Muda o backend e o Collector; sem `docker.sock` |
| Notificação de alertas | Só no Grafana | Confirmado | Sem credenciais novas |
| Escopo da carga | `health` + `products` com conta sintética | Confirmado | Conta criada e removida na janela |

Issues relacionadas: #558, #560.
