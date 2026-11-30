# Tarefas: Preparação e retomada de releases

- Status: parcial — T001–T004 concluídas; T005 bloqueada por falta de integração e publicação apropriadas.
- PRD: `./prd.md`
- Especificação técnica: `./techspec.md`
- Atualizado em: 2026-11-30
- Issue: [#523](https://github.com/ifpebj-ti/lab-solos/issues/523)

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002 | Diagnóstico documental e preparador Python possuem arquivos exclusivos; sem dependência de contrato alterado. |
| 2 | T003 | Depende do diagnóstico; possui sozinho o workflow e seus testes. |
| 3 | T004 | Consolida comportamento efetivo após T002 e T003. |
| 4 | T005 | Validação cruzada e eventual execução externa após as demais tarefas. |

## T001 — Diagnosticar as falhas da release 2.8.1

- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-004, CA-006
- Caminhos sob responsabilidade: `.codex/docs/specs/retomada-de-release/evidencias/T001.md`

### Escopo

Consultar logs das duas tentativas da execução 46497768142, revisão do workflow executada, status dos jobs e recursos somente em leitura. Identificar chamada exata associada ao 404 se a evidência permitir; caso contrário delimitar hipóteses, evidências faltantes e testes necessários. Explicar a origem do artefato na retomada parcial.

### Critérios de conclusão

Registro identifica fontes, tempos, tentativa, causa sustentada por evidência ou limite explícito, e comandos reproduzíveis sem segredos.

### Plano TDD

- RED: verificar inicialmente se o diagnóstico por tentativa e passo existe e está rastreado; documentar lacunas.
- GREEN: produzir diagnóstico objetivo com links e dados sanitizados.
- REFACTOR: organizar hipóteses separadas de fatos.

### Validação

- `gh run view 46497768142 --attempt 1 --log-failed`
- `gh run view 46497768142 --attempt 2 --log-failed`

## T002 — Preparar seção de changelog revisável

- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RNF-001, RNF-002, CA-001, CA-002, CA-007
- Caminhos sob responsabilidade: `.github/scripts/prepare_release_changelog.py`, `.github/scripts/tests/test_prepare_release_changelog.py`

### Escopo

Ler PRD e techspec; implementar preparador determinístico local e testes, preservando referências e histórico, sem publicar ou alterar CHANGELOG do repositório como efeito de testes. Garantir operação segura e revisável, com recusa sem sobrescrita parcial para entradas inválidas ou conflito.

### Critérios de conclusão

Casos válidos, entradas vazias ou ausentes, versão/data inválidas, duplicação e repetição têm testes comportamentais; os novos testes são descobertos pelo comando existente da CI.

### Plano TDD

- RED: escrever testes que exercitem preservação de links, erros sem mutação e repetição, demonstrando falhas antes de produção.
- GREEN: implementar mudança mínima.
- REFACTOR: simplificar parser e operações de arquivo mantendo testes verdes.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_prepare_release_changelog.py" -v`
- `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`

## T003 — Corrigir recuperação e falha de finalização

- Status: concluída
- Dependências: T001
- Paralela: não
- Requisitos: RF-002, RF-003, RNF-001, RNF-002, CA-003, CA-004, CA-005, CA-007
- Caminhos sob responsabilidade: `.github/workflows/container-release.yml`, `.github/scripts/tests/test_container_release_workflow.py`, `.github/scripts/release_publication_sequence.py`, `.github/scripts/tests/test_release_publication_sequence.py`

### Escopo

Ler diagnóstico T001, PRD e techspec. Acrescentar contratos de reexecução parcial e completa, origem da intenção/prova e cenários inseguros. Corrigir o consumidor para selecionar artefatos realmente produzidos, preservando validação de identidade, proteção contra tags conflitantes e ausência de publicação não verificável. Corrigir o HTTP 404 apenas quando houver causa demonstrada; caso não seja demonstrável, registrar limitação sem contornar verificações. Não executar publicação real nesta tarefa.

### Critérios de conclusão

Testes comprovam produtor em tentativa anterior, prova recuperada, identidade divergente, artefato ausente e publicação repetida sem regravação. O contrato não depende simplesmente de `github.run_attempt` do job consumidor.

### Plano TDD

- RED: testes demonstram falha do contrato de reexecução parcial e, quando reproduzível, falha de 404 identificada.
- GREEN: alteração mínima para tratar as causas comprovadas mantendo falha segura.
- REFACTOR: reduzir repetição sem alterar verificações de canal.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_container_release_workflow.py" -v`
- `python -m unittest discover -s .github/scripts/tests -p "test_release_publication_sequence.py" -v`
- `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`
- `actionlint .github/workflows/container-ci.yml .github/workflows/container-release.yml` (quando disponível; CI executa o mesmo gate).

## T004 — Documentar operação e recuperação

- Status: concluída
- Dependências: T002, T003
- Paralela: não
- Requisitos: RF-004, RNF-002, CA-006, CA-007
- Caminhos sob responsabilidade: `.codex/docs/specs/retomada-de-release/operacao.md`

### Escopo

Descrever comando real de preparação, como revisar e integrar o conteúdo antes da publicação, diagnóstico da primeira execução e retomada total ou parcial, inspeção das provas, conflitos e falhas fechadas. Referenciar T001 e as verificações implementadas.

### Critérios de conclusão

Comandos reproduzíveis, permissões, limitações, evidências e procedimento sem segredos; distinguir testes simulados de publicação real.

### Plano TDD

- RED: inventariar lacunas operacionais anteriores a partir do PRD e do comportamento implementado.
- GREEN: escrever instruções e verificar comandos contra a implementação.
- REFACTOR: organizar cenários de primeira execução e retomada.

### Validação

- `python .github/scripts/prepare_release_changelog.py --help`
- `python -m unittest discover -s .github/scripts/tests -p "test_prepare_release_changelog.py" -v`

## T005 — Validar integração e registrar evidências

- Status: bloqueada
- Dependências: T001, T002, T003, T004
- Paralela: não
- Requisitos: RF-002, RF-003, RF-004, RNF-001, RNF-002, CA-003, CA-004, CA-005, CA-006, CA-007
- Caminhos sob responsabilidade: `.codex/docs/specs/retomada-de-release/evidencias/T005.md`

### Escopo

Executar verificações cruzadas e, se houver ambiente autorizado e versão apropriada, demonstrar publicação e retomada após falha controlada. Registrar IDs, SHA, digests e evidências sanitizadas; nunca regravar tags nem alegar execução real a partir de teste simulado. Ausência de ambiente, revisão necessária ou pré-condição torna somente o aceite externo bloqueado, com motivo explícito.

### Critérios de conclusão

Testes integrados verdes e evidência real verificável de primeira publicação e retomada; se qualquer uma faltar, marcar tarefa bloqueada e descrever exatamente o que falta.

### Plano TDD

- RED: verificar ausência inicial de prova de publicação e retomada dessa implementação.
- GREEN: obter evidências reais quando as pré-condições estiverem satisfeitas e rodar testes integrados.
- REFACTOR: consolidar os resultados e separar simulação de execução real.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`
- `actionlint .github/workflows/container-ci.yml .github/workflows/container-release.yml` (ou resultado correspondente da CI).
- Consultar execução real e recuperação pelos links gerados quando disponíveis.

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|
| 2026-11-30 | Planejamento | Concluído | PRD, techspec e tarefas rastreados às issues | Usuário dispensou perguntas; publicação real e evidência externa permanecem por validar. |

| 2026-11-30 | T002 | Concluída | RED ausência do script; 4 testes focados verdes | Suíte ampla: 13 falhas, 38 erros e 2 ignorados no Windows; dependências ausentes. |

| 2026-11-30 | T001 | Concluída | Logs, jobs e artefatos consultados | Retomada procura tentativa errada; 404 sem causa comprovada. |

| 2026-11-30 | T003 | Concluída | RED tentativa errada; 23 testes de sequência e 30 do workflow verdes | 404 sem causa comprovada; actionlint indisponível. |

| 2026-11-30 | T004 | Concluída | --help e 4 testes passaram; operação revisada | Publicação real depende de revisão e integração. |

| 2026-11-30 | T005 | Bloqueada | 4 + 23 + 30 testes focados verdes; artefatos históricos validados | Nova publicação e retomada controlada exigem integração/release apropriada. |
