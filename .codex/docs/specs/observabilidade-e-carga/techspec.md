# Especificação técnica: Observabilidade e teste de carga

- Status: validação operacional de #519 concluída no host público e promovida a main em 2026-12-04; #520 segue parcial pela limitação do ensaio sintético, sem carga na aplicação pública.
- PRD: `./prd.md`
- Atualizado em: 2026-12-04
- Validação de design: dispensada pelo usuário, que autorizou decisões sem perguntas.

## Resumo técnico e estado atual

O backend .NET 8 tem health check e `ApiErrorContractMiddleware` gera `X-Correlation-ID`; auditoria prefere `Activity.Current.TraceId`, enquanto o middleware gera outro GUID. O Compose de produção restringe PostgreSQL à rede privada e limita recursos/logs. A instrumentação deve unificar o identificador de resposta, logs e trace sem confiar em identificador recebido do cliente. Não existe evidência, neste levantamento, de um serviço de consulta de métricas/traces já operacional.

## Arquitetura proposta e fluxos

Instrumentar requisições ASP.NET Core com OpenTelemetry e exportação OTLP para coletor/armazenamento local; disponibilizar séries temporais para Prometheus e traces para Tempo; Grafana consulta ambos. A configuração recebe uma URL base HTTP para o Collector e o backend define explicitamente os caminhos HTTP Protobuf `/v1/metrics` e `/v1/traces` nos exportadores configurados por código. A interface é vinculada somente ao loopback da VM e consultada por túnel SSH autenticado, com conta Grafana autenticada; endpoints de coleta não são publicados externamente. Coletar CPU, memória e disco da VM com exporter sem socket Docker; métricas de contêineres e PostgreSQL só se houver coleta restrita e recursos suficientes. Registrar sinais indisponíveis sem inventar valores. Usar overlay Compose separado, recursos limitados, retenção explícita de sete dias e volumes separados; verificar espaço e capacidade antes de implantar. Se a capacidade for insuficiente, executar em ambiente isolado ou registrar bloqueio.

Coletar apenas nome de rota parametrizado, método, classe/status, duração e trace ID; nunca caminho bruto, query, cabeçalhos, corpo, IP, exceção ou atributos de banco. Restringir cardinalidade e não ativar coleta de SQL. Desativar a instrumentação por configuração e garantir que falha do coletor não interrompe a API. Traces incluem ao menos span HTTP e etapa controlada, sem payload. Testar efetivamente a filtragem do exportador e não pressupor que padrões de bibliotecas excluem atributos sensíveis.

Para carga, criar cenários k6 somente de leitura de API representativa e health, com autenticação sintética por variável de ambiente quando necessário, sem imprimir token. A configuração deve exigir URL explícita e consentimento operacional explícito para destino não local; parâmetros de VUs/duração limitados, com interrupção automática por taxa de erro e instrução de Ctrl+C. Não atingir produção com dados reais ou exceder recursos sem verificar isolamento e janela. A execução registra SHA, imagem, ambiente, comandos sem segredos, horários e configurações. Agregar resultados de cada cenário e comparar com sinais no mesmo intervalo.

## Contratos e APIs

`X-Correlation-ID` corresponde ao trace ID da Activity corrente gerada no servidor; caso não haja Activity, conservar GUID de fallback. Manter formato 32 caracteres hexadecimais e tratamento existente de erros. Não aceitar `traceparent` externo para definir identidade confiável da auditoria sem validação adequada; criar Activity interna/ID independente quando necessário. Interfaces de métricas/trace permanecem em rede privada. Grafana exige autenticação; nenhuma rota do proxy público libera os serviços.

## Dados, segurança e falhas

Sem migração de banco de negócio. Volumes próprios têm retenção de sete dias e política de exclusão; rotação dos logs da aplicação permanece. Não registrar credenciais de painel nem variáveis sensíveis. A indisponibilidade do coletor não pode bloquear a requisição: usar exportação em lote limitada e teste de falha. A capacidade adicional deve ser observada e a telemetria pode ser desabilitada sem mudar a API. O guia contém instruções para acesso por SSH, retenção, sanitização, indisponibilidade e exclusão.

## Compatibilidade, disponibilização e reversão

Revisar configurações e limites de recursos em ambiente controlado antes do deploy. Ativar inicialmente por configuração explícita e validar saúde, acesso e amostras. Reverter desativando instrumentação e overlay; preservar volumes até decisão de retenção, sem modificar dados do negócio. Não comprovar o cenário operacional apenas com testes simulados.

O timer `labon-update.timer` executa o deploy versionado da aplicação a cada cinco minutos. O script de deploy e seu rollback devem operar somente os serviços da release explicitamente listados; não podem usar `--remove-orphans` no Compose base, pois o overlay de observabilidade compartilha o projeto `labon` e seria removido como órfão. O comportamento é protegido por teste de contrato para manter os serviços e volumes fora do escopo da release.

Para que uma recriação do backend também preserve a exportação OTLP, o script deve manter o Compose de produção como base e, quando existir o arquivo privado `infra/observability/.env`, acrescentar o Compose `infra/observability/compose.yml` e esse arquivo de ambiente a todas as operações de configuração, pull, up, health check e rollback. A ordem deve ser base antes do overlay, tanto para os arquivos Compose quanto para os arquivos de ambiente. Se o arquivo privado existir sem o Compose correspondente, interromper o deploy antes de qualquer mutação; se não existir, continuar com a configuração base. Permitir sobrescrever os caminhos por variáveis específicas do deploy sem imprimir ou incorporar valores secretos em logs.

Para produzir evidência repetível sem depender da VM pública, a CI terá um job separado que constrói o `docker-compose-e2e.yml` com usuários e dados sintéticos, anexa o overlay de observabilidade a redes Docker internas descartáveis e executa os dois cenários k6 com limites mínimos. O runner não publica portas dos serviços: valida os IPs de backend, Grafana, Prometheus e Tempo dentro de sub-redes marcadas como internas e encaminha conexões apenas de listeners locais em `127.0.0.1`. O job consulta Grafana, Prometheus e Tempo somente em loopback, verifica o trace e sua correlação com logs sem guardar saída bruta, registra agregados junto ao SHA e intervalo e remove todo o projeto Compose ao final. Essa execução mede o runner Linux efêmero; não comprova capacidade da VM de produção nem autoriza tráfego em destino público.

## Estratégia TDD e pirâmide de testes

RED: teste de integração exige trace ID igual ao cabeçalho/log e atributos seguros, além de continuidade com coletor indisponível. Testes de configuração devem rejeitar exposição externa e retenção ausente. Teste de contrato do cenário verifica limites e ausência de segredos. GREEN: instrumentação/overlay/cenários mínimos; REFACTOR: centralizar configuração e reduzir atributos mantendo testes verdes. Validação operacional separada confirma métricas, trace, correlação, restrição de rede e carga real; não afirmar que teste de unidade comprova implantação.

## Esteira de qualidade

| Área | Comando local | CI | Lacuna/ação |
|---|---|---|---|
| Backend | `dotnet test backend/Tests/Tests.csproj` | `container-ci.yml` em PR para develop executa testes do projeto | Acrescentar testes ao projeto existente; solução inclui Tests. |
| Contratos de infraestrutura | `python -m unittest discover -s .github/scripts/tests -p 'test_*.py'` | Confirmar inclusão de novos testes no job de scripts e adicionar gate dedicado se ausente | Execução k6 real não deve ocorrer automaticamente em produção. |
| Frontend | `npm --prefix frontend run test -- --run` | Testes Vitest, lint e build em PR | Fora do escopo; infraestrutura existe. |
| Carga e observabilidade integradas | `k6 run infra/testing/load/scenarios.js` com variáveis documentadas | `Observability load lab` executa `health` e `products` a 5 VUs por 30 s contra stack E2E sintética na rede privada do runner; o ensaio OCI de recuperação permanece em 1 VU/15 s por cenário por compartilhar host com os serviços públicos; nenhum alvo público recebe requisições | O artefato contém apenas SHA, intervalo, volume, p95, erros, sinais agregados, estado de acesso, trace ID sintético e correlação observada; o perfil CI não representa desempenho da VM de produção. |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001, CA-001 | métricas API e recursos, painel | integração e contrato overlay | séries antes/durante carga |
| RF-002, CA-002 | Activity, exportador, Tempo, logs | correlação e atributos | trace e log sanitizados |
| RF-003, RNF-001, CA-003, CA-006 | túnel SSH, Grafana, filtros, guia | acesso e exclusão de campos | inspeção de acesso e amostras |
| RF-004, RNF-002, CA-004, CA-006 | cenários k6, limites e falha de coletor | contratos e integração | comando, limites e interrupção |
| RF-005, CA-005 | relatório e sinais | validação de completude | medição real por cenário |
| RNF-003, CA-007 | deploy automático, configuração OTLP e rollback Compose | contrato do script de deploy para overlay, env, serviços e volumes | backend mantém exportação OTLP e overlay/volumes continuam consultáveis após atualização ou rollback |

## Alternativas e decisões

| Decisão | Alternativas | Escolha | Consequência |
|---|---|---|---|
| Consulta | serviço externo, painel público ou stack privada | stack local restrito por SSH e autenticação | custos e capacidade da VM devem ser verificados. |
| Carga | simulação, ambiente real compartilhado ou ambiente isolado | ambiente controlado com dados sintéticos | não extrapolar resultados ao tráfego real. |

## Riscos e perguntas abertas

Imagens e versões devem ser fixadas e compatíveis; dados de telemetria podem revelar informações se bibliotecas introduzirem atributos por padrão. A inspeção de conteúdo é gate. Capacidade, isolamento, acesso e versão efetivamente implantada são fatos a verificar durante execução; se falharem, registrar bloqueio e não fabricar evidência.
