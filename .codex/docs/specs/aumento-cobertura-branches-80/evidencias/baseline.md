# Baseline oficial de cobertura

## Medição do artefato backend mais recente disponível

A Container CI run [#46478645673](https://github.com/ifpebj-ti/lab-solos/actions/runs/46478645673), PR #515 para `develop`, terminou com sucesso na tentativa 2. O artefato `backend-html-coverage/Summary.json` da tentativa 1 registra 2897/3610 branches (80,2% no HTML; 80,25% pela razão exata). O `backend-coverage.json` usado pelo gate tem os mesmos contadores e a identidade SHA `e1a380f3db55765c40779d207088e0800bd02ce4`, run e tentativa 1. `Coverage policy` aprovou com o limiar de 70%; o Browser security E2E passou na tentativa 2 após uma falha concorrente de correlação na tentativa 1. Frontend registrou 2833/3525 branches (80,37%). O HTML backend mostra 28757/30076 linhas (95,60%), informativas e fora do critério de gate/meta. Ambos os módulos atingiram 80% sem alteração do escopo da coleta.

Baseline histórica confirmada em 25/11/2026 (America/Sao_Paulo), anterior ao alinhamento do gate e às tarefas de aumento da cobertura:

- Run: [45727800901, tentativa 1](https://github.com/ifpebj-ti/lab-solos/actions/runs/45727800901)
- Evento e resultado: `push`, `completed`, `success`
- SHA: `df1d55f1f0bb88f0a88d792a40efe010d75efe1a`
- Início informado pelo GitHub: `2026-11-26T00:18:32Z` (21:18:32 em São Paulo)
- Identidade confirmada em `coverage-index.html`: mesmo SHA, `run_id` e `run_attempt`

## Cobertura por módulo

| Módulo | Fonte oficial | Branches cobertos / total | Cobertura de branches | Linhas cobertas / total | Cobertura de linhas |
| --- | --- | ---: | ---: | ---: | ---: |
| Frontend | `frontend-coverage.json` | 2708 / 3525 | 76,82% | 4234 / 4992 | 84,78% |
| Backend | `backend-html-coverage/Summary.json` | 2521 / 3610 | 69,834% (69,8% no relatório) | 28406 / 30074 | 94,454% (94,4% no relatório) |

No backend, o `Summary.json` agrega os dois assemblies exibidos no HTML: `E2ESeed` tem 36/58 branches (62,0%) e `LabSolos-Server-DotNet8` tem 2485/3552 (69,9%). O valor do módulo é a soma das contagens, sem filtrar assemblies: 2521/3610.

## Efeito no gate

O gate continua em 70% por módulo e compara a razão sem arredondá-la. Para 3610 branches, 70% exige pelo menos 2527 branches cobertos; a baseline tem 2521, seis a menos. Portanto, a baseline do backend fica abaixo do gate, embora o HTML exiba 69,8%. O frontend também está abaixo da meta de 80%, mas acima do gate de 70%.

A execução histórica listada acima concluiu com sucesso porque o JSON backend combinado daquela execução ainda usava a normalização anterior: 1540/1680 (91,67%). Essa contagem difere do HTML por filtrar e deduplicar outro escopo e deixa de ser a medida oficial. Com o alinhamento implementado nesta tarefa, o JSON backend usado pelo gate e pelos badges passa a copiar as contagens de `Summary.json`; assim, uma execução com esta mesma baseline reprovará o gate de backend até a cobertura subir. Não foi alterado o limite de 70%.

## Evidência local de T001

Os testes de contrato confirmam que o coletor copia linhas e branches do `Summary.json` mantendo SHA, `run_id` e `run_attempt`, e rejeita contagens inválidas. O teste do workflow confirma que o ReportGenerator gera `Summary.json` antes da coleta e que o artefato carrega o JSON alinhado ao HTML.

- `python -B -m unittest discover -s .github/scripts/tests -p test_collect_backend_coverage.py -v` — 9 testes passaram.
- `python -B -m unittest discover -s .github/scripts/tests -p test_container_ci_workflow.py -v` — 14 testes passaram.
- `python -B -m unittest discover -s .github/scripts/tests -p test_check_coverage.py -v` — 8 testes passaram; a razão abaixo de 70% continua reprovando sem arredondamento.

O comportamento solicitado já estava parcialmente implementado ao iniciar T001. Por isso, os testes adicionados são testes de caracterização e de validação de entrada, sem fabricar uma falha alterando código de produção. A execução histórica bem-sucedida também antecede a atualização deste workflow e não valida o novo alinhamento em CI.
