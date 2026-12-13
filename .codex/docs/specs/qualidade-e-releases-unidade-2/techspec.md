# Especificação técnica: Qualidade verificável, cobertura de 90% e higiene de releases

- Status: aprovado
- PRD: [prd.md](./prd.md)
- Atualizado em: 2026-12-10
- Validação de design: desnecessária (meta, gate e tratamento das releases definidos na descoberta)

## Resumo técnico

Quatro frentes independentes, que só se tocam na CI:

1. **Cobertura:** o limiar geral sai do código e vai para `.github/quality/coverage-policy.json`, lido pelo gate e pelo badge. Ele sobe para 80% de imediato (já atendido), depois os testes cobrem as lacunas ranqueadas e o limiar final vai para 90%.
2. **Code Quality:** evidência manual datada e badges de qualidade e vulnerabilidades gerados pela CI no ramo `coverage`, pelo mesmo mecanismo dos badges de cobertura.
3. **Artefatos de build:** `git rm --cached` dos 159 arquivos, regra `bin/` e `obj/` no `.gitignore` da raiz e script de CI que falha com artefato versionado.
4. **Releases:** release histórica para `1.0.1`, remoção do rascunho `v1.0.0` e matriz de exceções publicada no CHANGELOG e na wiki.

## Estado atual

### Cobertura (run 47318031126, develop 8b161a3)

| Módulo | Branches | % | Faltam para 90% |
|---|---|---|---|
| Backend | 3121/3832 | 81,45% | 328 |
| Frontend | 3070/3719 | 82,55% | 278 |

Branches descobertos no backend, por namespace: Services 352 (Security responde por cerca de 200), Controllers 105, Repositories 75, Middlewares 43, BackgroundServices 32, Program 29, E2ESeed 22, DTOs 19.

Classes com mais branches descobertos no backend:

| Classe | Cobertos/total |
|---|---|
| CredentialService | 127/170 |
| UsuariosController | 135/170 |
| ProdutosController | 166/198 |
| Program | 73/102 |
| AuthenticationProtectionStartupValidator | 43/72 |
| PasswordRecoveryDeliveryWorker | 70/94 |
| PostgresAuthenticationThrottle | 151/174 |
| NotificacaoService | 105/128 |
| UserProfileUpdateService | 132/153 |
| PasswordRecoveryJobRepository | 91/112 |
| OperationAdmissionPolicy | 20/41 |
| AuditoriaMiddleware | 56/74 |
| E2eSeedRunner | 0/18 |
| RecoveryEncryptionKeyRing | 33/50 |
| UsuarioRepository | 0/16 |
| ObservabilityMiddleware | 15/30 |
| UnitOfWork | 12/26 |
| ProdutoRepository | 9/22 |

Branches descobertos no frontend, por diretório: `components/ui` 162, `components/global` 86, `pages/admin` 61, `pages/mentee` 35, `components/screens` 34, `pages/mentor` 32, `components/modals` 27, `components/icons` 25, `components/hooks` 19.

Arquivos com mais branches descobertos no frontend:

| Arquivo | Cobertos/total | Observação |
|---|---|---|
| `components/ui/chart.tsx` | 0/102 | Usado só por `VerificationPage` |
| `components/ui/sidebar.tsx` | 36/74 | |
| `ProductEditModal.tsx` | 90/117 | |
| `VerificationPage.tsx` | 126/151 | |
| `pages/admin/Auditoria.tsx` | 100/120 | |
| `components/hooks/use-toast.ts` | 1/20 | |
| `FormQuimicos.tsx` | 68/84 | |
| `features/material-spreadsheets/index.ts` | 117/130 | |
| `auth/intendedRoute.ts` | 52/64 | |
| `UserStatusManager.tsx` | 3/15 | |

Onde o limiar está hoje:

- 70% fixo em `.github/scripts/check_coverage.py` (`MINIMUM_PERCENT = 70`) e em `.github/scripts/publish_coverage_badges.py:164`.
- Os testes `test_check_coverage.py`, `test_coverage_badges.py` e `test_coverage_badge.py` fixam esse valor.
- A wiki `Plano-de-Testes.md`, linhas 78 a 80, diz "meta 80%, gate 70%" e não menciona o gate de críticos (`check_critical_coverage.py`, 90%).

### Code Quality

- O `codeql-quality.yml` usa `security-and-quality` e os rulesets `code-quality-develop` e `code-quality-main` estão ativos.
- 0 alertas abertos de code scanning e de Dependabot.
- O README não tem badge de qualidade nem de vulnerabilidades.

### Artefatos

- 159 arquivos versionados em `backend/Tests/bin` e `backend/Tests/obj`.
- `backend/.gitignore` já ignora `bin/` e `obj/`, mas a raiz não.
- A remoção da #495 nunca entrou em commit (`governanca-e-evidencias-da-entrega/evidencias/T003.md`).

### Releases

- 31 tags e 30 releases. `1.0.1` não tem release e `v1.0.0` é um rascunho ("Jul 7").
- A matriz de exceções está em `rastreabilidade-de-releases/evidencias/T004.md`.
- O CHANGELOG não menciona as exceções.
- O token local do `gh` não tem `read:packages`.

## Arquitetura proposta

### Política de cobertura centralizada

`.github/quality/coverage-policy.json`:

```json
{ "schemaVersion": 1, "branchesMinimumPercent": 80, "criticalBranchesMinimumPercent": 90 }
```

- `check_coverage.py` ganha `--policy` (padrão: o arquivo acima). Ele valida que o valor é inteiro entre 70 e 100 e o usa no lugar de `MINIMUM_PERCENT`.
- `publish_coverage_badges.py` lê o mesmo arquivo para decidir a cor.
- `check_critical_coverage.py` passa a ler `criticalBranchesMinimumPercent`, mantendo 90.
- Subir o gate fica sendo uma mudança de uma linha, visível na revisão.

### Testes de cobertura

Tarefas por área. Os testes ficam nas pastas existentes de `backend/Tests/` e ao lado dos componentes do frontend. Prioridade para os comportamentos dos arquivos ranqueados:

- ramos de erro, autorização e validação;
- estados vazios;
- falhas de dependência.

Se um arquivo de produção for código morto, ele pode ser removido em tarefa própria com evidência de que não é usado. Excluir arquivo do cálculo é proibido (RNF-001).

### Badges de qualidade e vulnerabilidades

- O job `publish-coverage-badges` passa a gerar também `quality.svg` e `vulnerabilities.svg` no ramo `coverage`.
- `vulnerabilities.svg` usa as contagens de alertas abertos via `gh api repos/{repo}/dependabot/alerts?state=open` e `code-scanning/alerts?state=open`, com o `GITHUB_TOKEN` e as permissões `security-events: read`, a mais restrita possível.
- `quality.svg` mostra a nota registrada em `.github/quality/code-quality-rating.json` (nota, data, commit, fonte), atualizada manualmente a partir do painel.
- No README, cada badge aponta para a fonte: `/security/code-scanning` ou o painel de qualidade, e `/security/dependabot`.

### Artefatos

- Script `.github/scripts/check_tracked_build_artifacts.py`: roda `git ls-files -z` e falha quando há algum caminho com segmento `bin` ou `obj` sob `backend/`, ou o padrão `/(bin|obj)/` em projetos .NET.
- Job adicionado ao `workflow-quality` do `container-ci.yml`.
- `.gitignore` da raiz ganha `**/bin/` e `**/obj/`, restritos a `backend/`.

### Releases

- Registrar o estado anterior com `gh release list --json` e `gh api .../tags`.
- `gh release create 1.0.1 --title "1.0.1 (histórica)" --notes-file <notas>` aponta para a tag existente, com nota de que a imagem não está no GHCR.
- Depois de autorização explícita, `gh release delete v1.0.0` remove o rascunho. A tag `v1.0.0` é preservada, e a reversão consiste em recriar o rascunho a partir do registro.
- A seção "Exceções históricas" do CHANGELOG, depois de `## Não publicado` e fora do formato validado, é aceita por `check_release_changelog.py`. A wiki ganha uma página com a mesma matriz.

## Fluxos e componentes

```text
dotnet test / vitest --coverage --> collect_*_coverage.py --> check_coverage.py (policy.json) --> Quality gate
                                                         --> publish_coverage_badges.py (policy.json) --> ramo coverage (coverage-*, quality, vulnerabilities)
git ls-files --> check_tracked_build_artifacts.py --> workflow-quality
```

## Contratos e APIs

- Esquema de `coverage-policy.json` e `code-quality-rating.json`, validados pelos scripts. JSON inválido gera código de saída 2.
- Código de saída de `check_tracked_build_artifacts.py`: 0 quando limpo, 1 com artefatos (lista os caminhos), 2 com erro de execução.

## Dados e migrações

Nenhuma no banco.

## Segurança, privacidade e permissões

- O workflow de badges ganha `security-events: read` apenas no job de publicação, que roda só em push para `develop`.
- O token nunca é exposto nos logs, e o script imprime só as contagens.
- Mutações de release exigem autorização explícita do usuário e registro de estado anterior (RNF-003).

## Falhas, observabilidade e operação

- API de alertas indisponível: o badge mostra "indisponível", como o badge de cobertura já faz, e não derruba a publicação.
- Gate de 90% falhando em PRs de outras frentes: só sobe depois de `develop` medir ≥ 90% (T012).

## Compatibilidade, disponibilização e reversão

- Reversão do gate: mudar o valor no `coverage-policy.json`.
- Reversão dos artefatos: desnecessária, porque eles são regenerados no build.
- Reversão das releases: recriar o rascunho a partir do JSON registrado.

## Estratégia TDD e pirâmide de testes

### RED

- `test_check_coverage.py`:
  - política com 90% e relatório de 89,99% → saída 1;
  - política ausente ou inválida → saída 2;
  - política com 80% → saída 0 para 81,45%.
- `test_coverage_badges.py`: a cor segue o limiar da política, e não o 70 fixo.
- `test_check_tracked_build_artifacts.py`: um repositório temporário com `backend/Tests/bin/x.dll` versionado → saída 1 listando o caminho.
- `test_container_ci_workflow.py`: o job executa o novo script e o `Quality gate` depende dele.
- `test_vulnerability_badge.py`: as contagens geram mensagem e cor. Uma falha da API gera "indisponível".
- Cobertura: os comportamentos já existem, então os testes novos são **testes de caracterização**, sem RED fabricado quebrando produção. A verificação objetiva que falha primeiro é a métrica: o ramo aparece descoberto no relatório antes e coberto depois. Cada tarefa registra a contagem de branches do arquivo-alvo antes e depois. Se um teste revelar um defeito real, ele vira RED legítimo e a correção mínima entra na mesma tarefa, registrada nas Notas.

### GREEN

Implementação mínima dos scripts e workflows. Os testes de comportamento cobrem os ramos.

### REFACTOR

Extrair a leitura da política para `.github/scripts/coverage_policy.py`, compartilhada pelos três scripts.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Scripts | `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v` | `workflow-quality` | — |
| Backend | `dotnet test backend/Tests/Tests.csproj -c Release --collect:"XPlat Code Coverage"` | Backend quality | — |
| Frontend | `npm run test -- --run --coverage` | Frontend quality | — |
| Gate | `python -B .github/scripts/check_coverage.py --frontend ... --backend ...` | Coverage policy | Lê a política |
| Workflows | `actionlint` | `workflow-quality` | — |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001 | `backend/Tests/**`, `frontend/src/**/*.test.tsx` | Testes de comportamento novos | Relatório de cobertura antes/depois por tarefa |
| RF-002 | `coverage-policy.json`, `check_coverage.py`, `publish_coverage_badges.py`, wiki | `test_check_coverage.py`, `test_coverage_badges.py` | Run da CI |
| RF-003 | `docs/entregas/unidade-2/code-quality/`, `code-quality-rating.json` | Contrato do JSON | Captura datada |
| RF-004 | README, `publish_coverage_badges.py` | `test_vulnerability_badge.py`, `test_coverage_badges.py` | Badges no ramo `coverage` |
| RF-005 | `.gitignore`, `check_tracked_build_artifacts.py`, `container-ci.yml` | `test_check_tracked_build_artifacts.py`, `test_container_ci_workflow.py` | `git ls-files` vazio |
| RF-006 | Releases, CHANGELOG, wiki | `test_check_release_changelog.py` (seção de exceções) | JSON antes/depois |
| RNF-001 | `vite.config.ts`, `collect_backend_coverage.py` sem novas exclusões | Revisão do diff pelo `revisor-spec` | — |
| RNF-002 | `container-ci.yml` | Comparação de durações | `evidencias/T013.md` |
| RNF-003 | Releases | Registro de estado | `evidencias/T011.md` |
| CA-001 | Testes novos | Coverage policy | — |
| CA-002 | `check_coverage.py` | Teste de 89,99% | — |
| CA-003 | Badges e wiki | `test_coverage_badges.py` e revisão | — |
| CA-004 | Evidência de Code Quality | Revisão | — |
| CA-005 | README | Revisão dos links | — |
| CA-006 | Índice do Git | `git ls-files` | — |
| CA-007 | Script de CI | Teste do script | — |
| CA-008 | Releases | `gh release list` | — |
| CA-009 | CI | Medianas de duração | — |

## Alternativas e decisões

| Decisão | Alternativas | Recomendação | Escolha confirmada | Consequências |
|---|---|---|---|---|
| Gate | 80% com meta 90%; 90% ao fim; manter 70% | 80% com meta 90% | 90% ao fim do PRD | Etapas 80 → 90; o PRD só fecha com 90% |
| Fonte do limiar | Constante em cada script; arquivo de política | Arquivo de política | Arquivo de política (técnica) | Uma linha para subir o gate |
| Badge de vulnerabilidades | shields.io dinâmico (exige endpoint público); SVG gerado na CI | SVG na CI | SVG na CI (técnica) | Reaproveita o ramo `coverage` |
| Releases | Documentar; corrigir reversíveis; completo | Corrigir reversíveis | Corrigir reversíveis | GHCR só documentado |

## Riscos e mitigação

- **Esforço de cobertura subestimado:** a evidência antes/depois em cada tarefa mostra o progresso. Se o total de branches crescer com código novo, o alvo é recalculado em T012.
- **`chart.tsx` com 102 branches de biblioteca:** cobrir com testes de `VerificationPage` que exercitam o gráfico; se só partes da API do shadcn forem usadas, remover as variantes não usadas em tarefa própria (T008).
- **Conflito com o PRD de privacidade:** os dois tocam `Login.tsx`, `CreateAccount.tsx` e testes de páginas. Coordenar com [privacidade-e-lgpd](../privacidade-e-lgpd/tasks.md) para não rodar T008 em paralelo com issue #555 T003.

## Perguntas abertas

Nenhuma.
