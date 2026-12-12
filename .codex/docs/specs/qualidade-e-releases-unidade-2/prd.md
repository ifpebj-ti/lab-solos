# PRD: Qualidade verificável, cobertura de 90% e higiene de releases

- Status: aprovado
- Issue: #557
- Responsável: Nathan
- Atualizado em: 2026-12-10
- Validação de descoberta: confirmada

## Contexto e problema

Quatro pendências da Unidade 2 têm o mesmo domínio: a qualidade e a rastreabilidade que o repositório comprova a quem avalia.

- **Code Quality sem nota publicada (#556).** O workflow dinâmico de Code Quality e o CodeQL passam, e há 0 alertas abertos de code scanning e de Dependabot. Mesmo assim, não há evidência da nota "Good" ou superior. A API de métricas responde 404, e o README não tem badge de qualidade nem de vulnerabilidades.
- **Cobertura geral abaixo da meta (#557).** O gate geral exige 70% de branches por módulo (`check_coverage.py`, `MINIMUM_PERCENT = 70`). A medição de 04/12 (run 47318031126) é de 81,45% no backend (3121/3832) e 82,55% no frontend (3070/3719). Os componentes críticos já têm gate de 90%. A wiki (`Plano-de-Testes.md`) fala em meta de 80% e não menciona o gate de críticos.
- **Artefatos de build versionados (#561).** 159 arquivos de `backend/Tests/bin` e `obj` continuam versionados em `develop` e `main`. A remoção da #495 foi validada só localmente e nunca entrou em commit, e não há verificação na CI.
- **Releases históricas inconsistentes (#562).** A tag `1.0.1` não tem release, `v1.0.0` é um rascunho e há imagens órfãs no GHCR. A matriz de exceções da #491 existe apenas em `.codex/docs/specs/rastreabilidade-de-releases/evidencias/T004.md`, sem visibilidade pública.

## Objetivo e métricas de sucesso

- Cobertura de branches de no mínimo 90% no frontend e no backend, com gate de 90% na CI ao fim do PRD.
- Nota de Code Quality igual ou superior a "Good", com evidência datada, e badges de qualidade e de vulnerabilidades no README.
- Zero arquivos de `bin/` ou `obj/` versionados, com uma verificação na CI que impede o retorno.
- Toda tag com release publicada ou exceção pública documentada, e nenhum rascunho de release antigo.

## Usuários e jornadas

- **Avaliador:** abre o README e a wiki e confere qualidade, cobertura e releases sem precisar de acesso privilegiado.
- **Pessoa contribuidora:** recebe na CI o bloqueio quando a cobertura cai abaixo do gate ou quando versiona um artefato de build.
- **Equipe de release:** publica versões sem herdar inconsistências históricas sem explicação.

## Escopo

### Incluído

- Testes de comportamento novos nos módulos com menos cobertura de branches, até 90% nos dois módulos.
- Gate geral elevado em etapas até 90%, com o badge e a wiki alinhados.
- Evidência da nota de Code Quality e badges de qualidade e de vulnerabilidades.
- Remoção dos artefatos `bin` e `obj` do índice, regra de ignore na raiz e verificação na CI.
- Release histórica para a tag `1.0.1`, remoção do rascunho `v1.0.0` e publicação da matriz de exceções no CHANGELOG e na wiki.

### Fora de escopo

- Apagar ou republicar imagens no GHCR (irreversível; apenas documentar).
- Excluir arquivos do cálculo de cobertura para inflar o número.
- Mudar o gate de 90% dos componentes críticos.
- Reescrever o histórico do Git.

## Requisitos funcionais

### RF-001 — Cobertura geral de 90%

A cobertura de branches medida na CI chega a pelo menos 90% em cada módulo (frontend e backend), com testes que verificam comportamento.

### RF-002 — Gate geral de 90%

O gate geral da CI exige 90% de branches por módulo. O badge muda de cor com base no mesmo limiar, e a wiki documenta meta, gate e números.

### RF-003 — Evidência da nota de Code Quality

Uma evidência versionada mostra a nota de Code Quality por categoria, com data, commit e origem, e fica referenciada no índice de evidências da Unidade 2.

### RF-004 — Badges de qualidade e vulnerabilidades

O README exibe um badge de qualidade e um de vulnerabilidades, ambos ligados a uma fonte verificável.

### RF-005 — Sem artefatos de build versionados

Nenhum arquivo em diretórios `bin/` ou `obj/` de projetos .NET está versionado, e a CI falha se algum for adicionado.

### RF-006 — Releases históricas consistentes

Toda tag tem uma release publicada ou uma exceção pública. A tag `1.0.1` tem release histórica, o rascunho `v1.0.0` deixa de existir e a matriz de exceções aparece no CHANGELOG e na wiki.

## Requisitos não funcionais

### RNF-001 — Integridade da medição

Nenhum arquivo de código de produção é excluído do cálculo de cobertura, e nenhum teste é pulado, removido ou enfraquecido para atingir a meta.

### RNF-002 — Tempo de CI

A CI não fica mais de 20% mais lenta, comparando a mediana de duração do `container-ci.yml` antes e depois.

### RNF-003 — Operações externas reversíveis

Mudanças no GitHub (releases e rascunhos) só acontecem com autorização explícita na execução e são registradas com o estado anterior, para permitir restauração.

## Critérios de aceitação

### CA-001 — Cobertura atingida (RF-001, RNF-001)

- Dada a CI de um PR para `develop` ao fim do PRD
- Quando o job Coverage policy roda
- Então frontend e backend medem cada um ≥ 90% de branches, sem nova exclusão no `vite.config.ts` ou no `collect_backend_coverage.py`
- Falha observável: algum módulo abaixo de 90%, ou diff com exclusão nova de arquivo de produção

### CA-002 — Gate bloqueia regressão (RF-002)

- Dado um relatório de cobertura com 89,99% de branches em um módulo
- Quando `check_coverage.py` roda
- Então o script sai com código 1 e indica o módulo abaixo do gate
- Falha observável: saída 0 com 89,99%

### CA-003 — Badge e wiki alinhados (RF-002)

- Dado o push em `develop` com os dois módulos ≥ 90%
- Quando os badges são publicados e a wiki é consultada
- Então o badge fica verde só a partir de 90%, e o Plano de Testes informa gate e meta de 90% e o gate de críticos
- Falha observável: badge verde abaixo de 90%, ou wiki citando 70%/80%

### CA-004 — Evidência de Code Quality (RF-003)

- Dado o painel de Code Quality do repositório
- Quando a evidência é registrada em `docs/entregas/unidade-2/`
- Então ela mostra nota ≥ "Good" por categoria, data e commit, e é citada em `validacao.md`
- Falha observável: evidência sem data ou commit, ou nota abaixo de "Good" sem issue de correção aberta

### CA-005 — Badges no README (RF-004)

- Dado o README em `develop`
- Quando o avaliador clica nos badges de qualidade e de vulnerabilidades
- Então cada um abre a fonte correspondente (painel de qualidade e alertas de segurança)
- Falha observável: badge ausente, quebrado ou estático sem fonte

### CA-006 — Artefatos removidos (RF-005)

- Dado `develop` após a entrega
- Quando se executa `git ls-files | grep -E '(^|/)(bin|obj)/'`
- Então não sai nenhuma linha, e build e testes do backend passam em checkout limpo
- Falha observável: qualquer arquivo listado

### CA-007 — CI impede retorno (RF-005)

- Dado um PR que versiona um arquivo em `backend/Tests/bin/`
- Quando a CI roda
- Então a verificação de artefatos falha e cita o caminho
- Falha observável: CI verde com o artefato versionado

### CA-008 — Releases reconciliadas (RF-006, RNF-003)

- Dada a lista de tags e releases do repositório
- Quando a reconciliação termina
- Então toda tag tem release publicada ou aparece na matriz de exceções pública, não há release em rascunho e o estado anterior está registrado em evidência
- Falha observável: tag sem release e fora da matriz, ou rascunho `v1.0.0` ainda presente

### CA-009 — Duração da CI preservada (RNF-002)

- Dada a mediana de duração do `container-ci.yml` nos 10 últimos runs de PR antes do PRD
- Quando ela é comparada com os 10 primeiros runs após a entrega
- Então o aumento é de no máximo 20%
- Falha observável: mediana mais de 20% maior sem justificativa aprovada

## Estratégia de validação

- Testes unitários dos scripts Python de gate e verificação (`.github/scripts/tests`).
- Testes novos de comportamento em xUnit e Vitest para subir a cobertura.
- Execução da CI em PR com os relatórios de cobertura.
- Verificação manual registrada do painel de Code Quality.
- Comandos `gh release list` e `gh api .../tags` antes e depois da reconciliação.

## Dependências e riscos

- **Risco alto de esforço:** são cerca de 330 branches a cobrir no backend e 280 no frontend. Mitigação: um ranking por arquivo a partir do relatório HTML orienta tarefas por módulo, e o gate sobe em etapas (80% → 85% → 90%).
- A nota de Code Quality só é visível na interface do GitHub. A captura é manual, feita por alguém com acesso ao painel.
- Gate de 90% pode travar PRs de outras frentes durante a transição. Por isso, o gate final só sobe depois que a medição em `develop` já passou de 90%.
- A tarefa de releases depende de autorização explícita para mutações no GitHub.

## Suposições

- O painel de Code Quality do GitHub mostra uma nota por categoria acessível aos mantenedores.
- Shields.io consegue gerar um badge de vulnerabilidades a partir de uma fonte pública, ou é gerado um badge estático no ramo `coverage` com o valor atualizado pela CI.

## Perguntas abertas

Nenhuma bloqueante.

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Agrupamento | Um PRD para #556, #557, #561 e #562 | Confirmado | Uma frente de qualidade e higiene |
| Meta e gate de cobertura | Gate 80% já, meta 90% | Gate de 90% ao fim do PRD | Gate sobe em etapas e chega a 90%; mais testes necessários |
| Legado de releases | Corrigir o que é reversível | Confirmado | Release 1.0.1, remoção do rascunho, exceções públicas; GHCR só documentado |
| Issue principal | #557 (maior esforço) | Registrado | Demais issues em Dependências; tarefas citam a issue específica |

Issues relacionadas: #556, #561, #562.
