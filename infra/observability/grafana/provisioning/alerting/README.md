# Alertas provisionados do Grafana

Regras em `labon-alerts.yml` (pasta "LabOn", grupo `labon-disponibilidade`, avaliação a cada 1 min,
datasource `labon-prometheus`). Os limiares são suposições iniciais; a T008 registrará uma
recomendação com os dados da carga.

| UID | Regra | Condição | `for` | `noDataState` | `execErrState` |
|---|---|---|---|---|---|
| `labon-api-indisponivel` | API indisponível (`httpcheck_status` 2xx) | < 1 | 1 min | `Alerting` | `Error` |
| `labon-taxa-5xx` | Taxa de respostas 5xx | > 0,05 | 5 min | `OK` | `Error` |
| `labon-latencia-p95` | Latência p95 | > 1,5 s | 10 min | `OK` | `Error` |
| `labon-memoria-host` | Memória do host (RNF-002) | > 0,85 | 10 min | `Alerting` | `Error` |

## Sem tráfego

As regras de 5xx e p95 permanecem em `OK` quando não há requisições (`noDataState: OK`). A
indisponibilidade é coberta pela regra de `httpcheck`, que não depende de tráfego.

## Tempo esperado de disparo da indisponibilidade

Até 30 s para o `httpcheck` detectar, 15 s de scrape, até 1 min de avaliação e 1 min de `for`:
`Firing` em até cerca de 3 min. O teste controlado do CA-004 para o backend por até 5 min.

## Notificação

`notification-policies.yml` provisiona a política raiz com o contact point `labon-sem-envio`
(webhook para `http://127.0.0.1:9/descartado`, sem destino real) e `repeat_interval: 24h`.
Cada notificação gera um erro de entrega no log do Grafana; isso é esperado. O estado das regras
aparece apenas no painel e na lista de alertas.

## Reversão

Remover `labon-alerts.yml` e reiniciar o Grafana.
