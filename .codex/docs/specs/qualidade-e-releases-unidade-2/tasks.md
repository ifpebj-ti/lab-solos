# Tarefas: Qualidade verificável, cobertura de 90% e higiene de releases

- Status: planejado
- PRD: [prd.md](./prd.md)
- Especificação técnica: [techspec.md](./techspec.md)
- Atualizado em: 2026-12-10

Leia o PRD e a especificação técnica antes de cada tarefa. Para cobertura, use o ranking da seção "Estado atual" da techspec como ponto de partida e registre as contagens antes e depois.

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002, T009, T011 | Política de cobertura (scripts), testes de segurança do backend, artefatos de build e releases não compartilham arquivos. |
| 2 | T003, T004, T006, T010, T014 | Controllers, serviços/repositórios, UI do frontend e badges de qualidade têm posses distintas; T010 roda depois de T001 e T009. T014 (adicionada em 2026-12-11) só toca os arquivos de produção com dupla codificação e testes próprios; no máximo 4 agentes ativos ao mesmo tempo. |
| 3 | T005, T007, T008 | Inicialização e DTOs do backend, páginas e componentes do frontend têm posses distintas. |
| 4 | T012, T015 | Sobe o gate para 90% depois de todas as tarefas de cobertura. T015 (adicionada em 2026-12-11, após a T008) só toca `ProductEditModal.tsx` e um teste próprio, sem sobreposição com a posse da T012. |
| 5 | T013, T016 | Mede a duração da CI após o gate final. T016 (adicionada em 2026-12-12, após a T015) só toca dependências do frontend, um E2E e o teste do modal, sem sobreposição com a T013. |

Coordenação entre planos:

- `.github/workflows/container-ci.yml` e `.github/scripts/tests/test_container_ci_workflow.py` também são alvo de [operacao-e-observabilidade-da-vm](../operacao-e-observabilidade-da-vm/tasks.md) (issue #559 T006). Não executar T009 ou T010 ao mesmo tempo que aquela tarefa.
- `frontend/src/auth/intendedRoute.test.ts` também é alvo de [privacidade-e-lgpd](../privacidade-e-lgpd/tasks.md) (issue #555 T003).

## Validação comum

Na raiz:

- `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`
- `dotnet restore backend/backend.sln --locked-mode`
- `dotnet build backend/backend.sln --no-restore -c Release`
- `dotnet test backend/Tests/Tests.csproj -c Release --collect:"XPlat Code Coverage"` (Docker ativo para os testes PostgreSQL)

Em `frontend/`:

- `npm ci`
- `npm run test -- --run --coverage`
- `npm run lint`
- `npm run build`

Cobertura por arquivo: `reportgenerator` (ferramenta local, `dotnet tool restore`) sobre o XML do Cobertura no backend e `coverage/coverage-summary.json` no frontend.

## T001 — Centralizar a política de cobertura e subir o gate para 80%

- Status: concluída
- Issue: #557
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-002, CA-002
- Caminhos sob responsabilidade: `.github/quality/coverage-policy.json`, `.github/scripts/coverage_policy.py`, `.github/scripts/check_coverage.py`, `.github/scripts/check_critical_coverage.py`, `.github/scripts/publish_coverage_badges.py`, `.github/scripts/tests/test_check_coverage.py`, `.github/scripts/tests/test_check_critical_coverage.py`, `.github/scripts/tests/test_coverage_badges.py`, `.github/scripts/tests/test_coverage_badge.py`, `.github/scripts/tests/fixtures/coverage/**`

### Escopo

Criar o arquivo de política com `branchesMinimumPercent: 80` e `criticalBranchesMinimumPercent: 90`. Os três scripts passam a ler a política em vez dos valores fixos 70 e 90.

### Critérios de conclusão

- Com a política em 90%, um relatório de 89,99% falha com código 1.
- Política inválida falha com código 2.
- A cor do badge segue a política.
- O gate de críticos continua em 90%.

### Plano TDD

- RED: testes novos para 89,99% contra 90%, política ausente ou inválida e cor do badge com limiar de 80%. Falham com os valores fixos.
- GREEN: `coverage_policy.py` e a leitura nos três scripts.
- REFACTOR: remover `MINIMUM_PERCENT` e o 70 fixo.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_check_coverage.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_coverage_badges.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_coverage_badge.py" -v`

## T002 — Cobrir os ramos dos serviços de segurança do backend

- Status: concluída
- Issue: #557
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `backend/Tests/Security/**`

### Escopo

Testes de comportamento para os ramos descobertos de:

| Classe | Cobertos/total |
|---|---|
| `CredentialService` | 127/170 |
| `AuthenticationProtectionStartupValidator` | 43/72 |
| `PostgresAuthenticationThrottle` | 151/174 |
| `UserProfileUpdateService` | 132/153 |
| `OperationAdmissionPolicy` | 20/41 |
| `RecoveryEncryptionKeyRing` | 33/50 |
| `EmailChangeNoticeService` | 66/78 |
| `SessaoService` | 28/40 |
| `PasswordChangeRateLimitService` | 32/43 |

Meta da tarefa: +170 branches.

### Critérios de conclusão

- Ganho registrado por classe, antes e depois.
- Nenhum arquivo de produção alterado sem RED legítimo.
- Nenhuma exclusão nova de cobertura.

### Plano TDD

- RED: contagem de branches descobertos por classe no relatório antes da tarefa (verificação objetiva). Se aparecer um defeito real, o teste falha primeiro.
- GREEN: testes de caracterização dos ramos de erro, limite e configuração inválida.
- REFACTOR: builders de cenário compartilhados dentro de `backend/Tests/Security/`.

### Validação

- `dotnet test backend/Tests/Tests.csproj --filter "FullyQualifiedName~Tests.Security" --collect:"XPlat Code Coverage"`

### Notas

Arquivos de infraestrutura de teste (`backend/Tests/Infrastructure/**`) são só leitura nesta tarefa.

Ganho de +159 ramos (meta +170): os 30 restantes nas classes da tarefa exigem mudança de produção ou valores de enum inválidos; o déficit de 11 segue para T004/T005. Defeito real em `CredentialService.cs:793` virou a T014.

## T003 — Cobrir os ramos dos controllers do backend

- Status: concluída
- Issue: #557
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `backend/Tests/Controllers/**`

### Escopo

Ramos de validação, autorização e erro de:

| Controller | Cobertos/total |
|---|---|
| `UsuariosController` | 135/170 |
| `ProdutosController` | 166/198 |
| `AuthController` | 137/147 |
| `EmprestimosController` | 84/94 |
| Demais controllers | — |

Meta da tarefa: +90 branches.

### Critérios de conclusão

Ganho registrado por controller. Os testes exercitam respostas HTTP observáveis (status e contrato de erro).

### Plano TDD

- RED: contagem antes da tarefa. Defeitos reais viram RED legítimo.
- GREEN: testes de caracterização.
- REFACTOR: helpers de requisição comuns em `backend/Tests/Controllers/`.

### Validação

- `dotnet test backend/Tests/Tests.csproj --filter "FullyQualifiedName~Tests.Controllers" --collect:"XPlat Code Coverage"`

## T004 — Cobrir serviços de domínio, repositórios, middlewares e workers

- Status: concluída
- Issue: #557
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `backend/Tests/Services/**`, `backend/Tests/Repositories/**`, `backend/Tests/Middlewares/**`, `backend/Tests/BackgroundServices/**`

### Escopo

Ramos descobertos de:

| Classe | Cobertos/total |
|---|---|
| `NotificacaoService` | 105/128 |
| `PasswordRecoveryJobRepository` | 91/112 |
| `UsuarioRepository` | 0/16 |
| `UnitOfWork` | 12/26 |
| `ProdutoRepository` | 9/22 |
| `AuditoriaMiddleware` | 56/74 |
| `ObservabilityMiddleware` | 15/30 |
| `PasswordRecoveryDeliveryWorker` | 70/94 |

Também entram os demais serviços de domínio. Meta da tarefa: +110 branches.

### Critérios de conclusão

Ganho registrado por classe. Repositórios testados contra PostgreSQL (Testcontainers) quando o comportamento depender do banco.

### Plano TDD

- RED: contagem antes da tarefa.
- GREEN: testes de caracterização.
- REFACTOR: fixtures compartilhadas dentro das pastas da tarefa.

### Validação

- `dotnet test backend/Tests/Tests.csproj --filter "FullyQualifiedName~Tests.Services|FullyQualifiedName~Tests.Repositories|FullyQualifiedName~Tests.Middlewares|FullyQualifiedName~Tests.BackgroundServices" --collect:"XPlat Code Coverage"`

### Notas

Se a projeção com T002 e T003 não fechar 328 branches, registrar o déficit para T005.

## T005 — Cobrir inicialização, DTOs e semeadura E2E do backend

- Status: concluída
- Issue: #557
- Dependências: T002, T003, T004
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `backend/Tests/Startup/**`, `backend/Tests/Contracts/**`, `backend/Tests/Infrastructure/E2ESeedCoverageTests.cs`

### Escopo

- `Program` (73/102): validações de configuração.
- `E2eSeedRunner` (0/18).
- DTOs com validação (`AddProdutoDTO` 31/42).
- O déficit restante registrado por T004.

Fechar o backend em ≥ 90% (≥ 3449/3832, ou o equivalente se o total mudar).

### Critérios de conclusão

O relatório de backend mostra ≥ 90% de branches.

### Plano TDD

- RED: contagem antes da tarefa e déficit para 90%.
- GREEN: testes de caracterização.
- REFACTOR: organizar `Startup/` por área de configuração.

### Validação

- `dotnet test backend/Tests/Tests.csproj -c Release --collect:"XPlat Code Coverage"` e cálculo do total pelo ReportGenerator

## T006 — Cobrir componentes de UI, hooks e o gráfico da verificação

- Status: concluída
- Issue: #557
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `frontend/src/components/ui/*.test.tsx`, `frontend/src/components/hooks/*.test.ts`, `frontend/src/components/hooks/*.test.tsx`, `frontend/src/components/screens/VerificationPage.chart.test.tsx`

### Escopo

Ramos de:

| Arquivo | Cobertos/total |
|---|---|
| `components/ui/chart.tsx` | 0/102 |
| `components/ui/sidebar.tsx` | 36/74 |
| Demais `components/ui` | — |
| `components/hooks/use-toast.ts` | 1/20 |

Para `chart.tsx`, cobrir o uso real feito pela `VerificationPage`. Se partes não usadas da biblioteca forem código morto, propor a remoção ao orquestrador em vez de excluir do cálculo. Meta da tarefa: +150 branches.

### Critérios de conclusão

Ganho registrado por arquivo, sem nova exclusão no `vite.config.ts`.

### Plano TDD

- RED: contagem antes da tarefa.
- GREEN: testes com Testing Library focados no comportamento visível (tooltip, legenda, estados vazios, abrir e fechar a sidebar, fila de toasts).
- REFACTOR: utilitários de renderização compartilhados no mesmo diretório.

### Validação

- `npm run test -- --run --coverage src/components/ui src/components/hooks src/components/screens/VerificationPage.chart.test.tsx`

### Notas

Remover código morto de `chart.tsx` exige uma tarefa nova com posse de `frontend/src/components/ui/chart.tsx`.

## T007 — Cobrir as páginas por perfil do frontend

- Status: concluída
- Issue: #557
- Dependências: T006
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `frontend/src/pages/admin/*.test.tsx`, `frontend/src/pages/mentee/*.test.tsx`, `frontend/src/pages/mentor/*.test.tsx`, `frontend/src/pages/loan/*.test.tsx`

### Escopo

Ramos de:

| Página | Cobertos/total |
|---|---|
| `Auditoria` | 100/120 |
| `ClassLoan` | 45/57 |
| `ReturnLoan` | 62/73 |
| `AllLoans` | 25/32 |
| `HistoryMentoring` | 43/56 |
| `LoanHistory` (mentee) | 39/50 |
| `Profile` (mentee) | 9/20 |
| `Profile` (mentor) | 8/18 |
| `MentoringHistory` | 49/57 |
| `pages/loan/LoanHistory` | 89/96 |

Meta da tarefa: +110 branches.

### Critérios de conclusão

Ganho registrado por página.

### Plano TDD

- RED: contagem antes da tarefa.
- GREEN: testes de estados de carregamento, vazio, erro e permissão.
- REFACTOR: mocks de serviço reaproveitados de `src/mocks`.

### Validação

- `npm run test -- --run --coverage src/pages/admin src/pages/mentee src/pages/mentor src/pages/loan`

## T008 — Cobrir formulários, modais, telas e utilitários do frontend

- Status: concluída
- Issue: #557
- Dependências: T006
- Paralela: sim
- Requisitos: RF-001, RNF-001, CA-001
- Caminhos sob responsabilidade: `frontend/src/components/global/**/*.test.tsx`, `frontend/src/components/modals/*.test.tsx`, `frontend/src/components/screens/VerificationPage.branches.test.tsx`, `frontend/src/components/auth/*.test.tsx`, `frontend/src/features/material-spreadsheets/*.test.ts`, `frontend/src/auth/intendedRoute.test.ts`, `frontend/src/errors/*.test.ts`

### Escopo

Ramos de:

| Arquivo | Cobertos/total |
|---|---|
| `ProductEditModal` | 90/117 |
| `VerificationPage` | 126/151 |
| `FormQuimicos` | 68/84 |
| `UserStatusManager` | 3/15 |
| `material-spreadsheets/index.ts` | 117/130 |
| `intendedRoute.ts` | 52/64 |
| `normalizeError.ts` | 145/153 |
| `ProfileContactForm` | 64/71 |
| `FormVidraria` | 26/32 |

Fechar o frontend em ≥ 90% (≥ 3348/3719, ou o equivalente se o total mudar).

### Critérios de conclusão

O relatório do frontend mostra ≥ 90% de branches.

### Plano TDD

- RED: contagem antes da tarefa e déficit para 90%.
- GREEN: testes de caracterização com interações reais (`userEvent`).
- REFACTOR: fábricas de dados sintéticos compartilhadas.

### Validação

- `npm run test -- --run --coverage`

### Notas

Não rodar junto com issue #555 T003 (`intendedRoute.test.ts`).

## T009 — Remover artefatos de build versionados e impedir o retorno

- Status: concluída
- Issue: #561
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-005, CA-006, CA-007
- Caminhos sob responsabilidade: `backend/Tests/bin/**`, `backend/Tests/obj/**`, `.gitignore`, `.github/scripts/check_tracked_build_artifacts.py`, `.github/scripts/tests/test_check_tracked_build_artifacts.py`, `.github/workflows/container-ci.yml`, `.github/scripts/tests/test_container_ci_workflow.py`

### Escopo

- `git rm -r --cached backend/Tests/bin backend/Tests/obj`.
- `bin/` e `obj/` de `backend/**` no `.gitignore` da raiz.
- Script de verificação e passo no job `workflow-quality`.

### Critérios de conclusão

- `git ls-files | grep -E '(^|/)(bin|obj)/'` sai vazio.
- O build do backend passa em um checkout limpo.
- O teste do script cobre os casos com e sem artefato.

### Plano TDD

- RED:
  - `test_check_tracked_build_artifacts.py` com repositório temporário contendo `backend/Tests/bin/a.dll` versionado espera código 1, e o script ainda não existe;
  - `test_container_ci_workflow.py` exige o passo.
- GREEN: script, passo na CI e remoção do índice.
- REFACTOR: mensagens claras com a lista de caminhos.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_check_tracked_build_artifacts.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_container_ci_workflow.py" -v`
- `python -B .github/scripts/check_tracked_build_artifacts.py`
- `git clone --no-local . <tmp>` seguido de `dotnet build <tmp>/backend/backend.sln -c Release`

### Notas

Reabrir a #495 não é necessário. A #561 a substitui e a referencia.

## T010 — Publicar a evidência do Code Quality e os badges de qualidade e vulnerabilidades

- Status: concluída
- Issue: #556
- Dependências: T001, T009
- Paralela: sim
- Requisitos: RF-003, RF-004, CA-004, CA-005
- Caminhos sob responsabilidade: `.github/quality/code-quality-rating.json`, `.github/scripts/publish_quality_badges.py`, `.github/scripts/tests/test_vulnerability_badge.py`, `.github/scripts/tests/test_quality_rating.py`, `.github/workflows/container-ci.yml`, `.github/scripts/tests/test_container_ci_workflow.py`, `README.md`, `docs/entregas/unidade-2/code-quality/**`, `docs/entregas/unidade-2/validacao.md`

### Escopo

- Capturar o painel de Code Quality: um mantenedor faz a captura e o agente prepara o roteiro.
- Registrar nota, data e commit no JSON.
- O script gera `quality.svg` e `vulnerabilities.svg`, e o job `publish-coverage-badges` os publica no ramo `coverage` com `security-events: read`.
- Badges no README e a referência em `validacao.md`.

### Critérios de conclusão

- Badges visíveis, cada um com link para a sua fonte.
- Evidência datada mostrando nota ≥ "Good", ou issue de correção aberta, com autorização.

### Plano TDD

- RED:
  - `test_quality_rating.py`: JSON sem data ou commit é inválido;
  - `test_vulnerability_badge.py`: contagens geram cor e mensagem, e falha da API gera "indisponível";
  - `test_container_ci_workflow.py`: o job publica os novos SVGs com a permissão mínima.
- GREEN: script, JSON e workflow.
- REFACTOR: compartilhar a geração de SVG com `publish_coverage_badges.py` só se não tocar a posse de T001. Caso contrário, registrar a duplicação nas Notas.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_vulnerability_badge.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_quality_rating.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_container_ci_workflow.py" -v`
- `actionlint .github/workflows/container-ci.yml`

## T011 — Reconciliar tags e releases históricas e publicar as exceções

- Status: concluída
- Issue: #562
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-006, RNF-003, CA-008
- Caminhos sob responsabilidade: `CHANGELOG.md`, `.github/scripts/check_release_changelog.py`, `.github/scripts/tests/test_check_release_changelog.py`, `.codex/docs/specs/qualidade-e-releases-unidade-2/evidencias/T011.md`, `../lab-solos.wiki/Releases-e-Exceções-Históricas.md`

### Escopo

1. Registrar o estado atual (`gh release list --json`, tags) na evidência.
2. Seção "Exceções históricas" no CHANGELOG, com o validador aceitando a seção.
3. Com autorização explícita do usuário:
   - `gh release create 1.0.1 --verify-tag` com notas históricas;
   - `gh release delete v1.0.0` (o rascunho), preservando a tag.
4. Página na wiki com a matriz da #491.

### Critérios de conclusão

Toda tag tem release ou consta na matriz pública. Nenhum rascunho permanece. O estado anterior está registrado.

### Plano TDD

- RED: `test_check_release_changelog.py` com a seção "Exceções históricas" falha no validador atual.
- GREEN: o validador aceita a seção sem afrouxar as regras das releases.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_check_release_changelog.py" -v`
- `gh release list -R ifpebj-ti/lab-solos --limit 100` comparado com `gh api repos/ifpebj-ti/lab-solos/tags --paginate`

## T012 — Subir o gate geral para 90% e alinhar a documentação

- Status: concluída
- Issue: #557
- Dependências: T001, T005, T007, T008, T010
- Paralela: não
- Requisitos: RF-002, CA-002, CA-003
- Caminhos sob responsabilidade: `.github/quality/coverage-policy.json`, `README.md`, `../lab-solos.wiki/Plano-de-Testes.md`, `.github/scripts/tests/test_coverage_badge.py` (transferido da T001, concluída, para alinhar a asserção do README ao gate de 90%)

### Escopo

- Confirmar em `develop` que os dois módulos estão em ≥ 90%.
- Mudar a política para 90.
- Atualizar o Plano de Testes da wiki (meta, gate e gate de críticos com o inventário) e o texto de cobertura do README.

### Critérios de conclusão

- Run da CI com gate de 90% verde.
- Badge verde só a partir de 90%.
- Wiki atualizada com o run de referência.

### Plano TDD

- RED: `check_coverage.py --policy` com 90% contra os relatórios de antes das tarefas de cobertura falha.
- GREEN: com os relatórios atuais, passa.
- REFACTOR: não se aplica.

### Validação

- `python -B .github/scripts/check_coverage.py --frontend <relatório> --backend <relatório> ...`
- Run do `container-ci.yml` no PR

## T013 — Medir o impacto na duração da CI

- Status: concluída
- Issue: #557
- Dependências: T012
- Paralela: não
- Requisitos: RNF-002, CA-009
- Caminhos sob responsabilidade: `.codex/docs/specs/qualidade-e-releases-unidade-2/evidencias/T013.md`

### Escopo

Comparar a mediana da duração dos 10 últimos runs do `container-ci.yml` em PR antes do PRD com os 10 primeiros depois (`gh run list --workflow container-ci.yml --json`).

### Critérios de conclusão

Aumento ≤ 20%, ou a justificativa registrada com a decisão do usuário.

### Plano TDD

- RED: não se aplica (medição). A verificação objetiva é o cálculo das medianas.
- GREEN: registro.
- REFACTOR: não se aplica.

### Validação

- `gh run list -R ifpebj-ti/lab-solos --workflow container-ci.yml --event pull_request --limit 40 --json databaseId,createdAt,updatedAt,conclusion`

## T014 — Corrigir textos de produção com dupla codificação

- Status: concluída
- Issue: #557
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RNF-001
- Caminhos sob responsabilidade: `backend/LabSolos-Server-DotNet8/Services/Security/CredentialService.cs`, `backend/LabSolos-Server-DotNet8/Controllers/EmailController.cs`, `backend/Tests/Encoding/**`, `frontend/src/pages/RegisteredUsers.tsx`, `frontend/src/pages/RegisteredUsers.encoding.test.tsx`

### Escopo

Defeito real encontrado na T002 e aprovado pelo usuário em 2026-12-11 como tarefa extra. Textos exibidos ao usuário estão em UTF-8 codificado duas vezes (ex.: `"UsuÃ¡rio"` em `CredentialService.cs:793`, nome reserva do e-mail de redefinição de senha; mensagens de `EmailController.cs`; `"NÃ£o encontrado"` e `"UsuÃ¡rios Cadastrados"` em `RegisteredUsers.tsx`). Corrigir os literais e impedir o retorno nos arquivos de produção.

### Critérios de conclusão

- Nenhuma sequência de dupla codificação (`Ã` seguido de byte de continuação Latin-1) nos arquivos de produção do backend e em `RegisteredUsers.tsx`.
- Teste de comportamento: usuário sem nome recebe "Usuário" como nome reserva; a página de usuários cadastrados mostra "Usuários Cadastrados".
- Teste de regressão que varre as fontes de produção do backend e falha ao encontrar dupla codificação.

### Plano TDD

- RED: testes esperando o texto correto falham com o texto atual (`"UsuÃ¡rio"`).
- GREEN: corrigir os literais.
- REFACTOR: nenhum além de nomes.

### Validação

- `dotnet test backend/Tests/Tests.csproj -c Release --filter "FullyQualifiedName~Tests.Encoding"`
- `npm run test -- --run src/pages/RegisteredUsers.encoding.test.tsx`, `npm run lint`

### Notas

Nomes de testes (`it(...)`) com dupla codificação em arquivos de teste do frontend ficam fora desta tarefa: estão na posse de T006, T007 e T008 ou em testes sem tarefa; registrar como pendência.

## T015 — Preservar o status do produto fora das opções no modal de edição

- Status: concluída
- Issue: #557
- Dependências: T008
- Paralela: sim
- Requisitos: RF-001, RNF-001
- Caminhos sob responsabilidade: `frontend/src/components/modals/ProductEditModal.tsx`, `frontend/src/components/modals/ProductEditModal.status.test.tsx`

### Escopo

Defeito real encontrado na T008 e aprovado pelo usuário em 2026-12-11 como tarefa extra. Quando o status do produto não está entre as opções do Select (`Solicitado`, `Indefinido` do enum `StatusProduto` ou valor numérico), o Radix Select dentro do `<form>` chama `onValueChange('')` e o modal envia `{ op: 'replace', path: '/status', value: '' }` no PATCH, apagando o status; sem nenhuma edição, o aviso "Nenhuma alteração detectada" não aparece. Decisão do usuário: manter o status atual quando ele não está na lista (não expor `Solicitado`/`Indefinido` como opções).

### Critérios de conclusão

- Editar só o nome de um produto `Solicitado` ou `Indefinido` envia apenas a operação do nome, sem `/status`.
- Abrir e salvar sem alterações um produto com status fora da lista mostra "Nenhuma alteração detectada" e não chama a API.
- Escolher explicitamente uma das opções continua enviando `replace /status` com o valor escolhido.
- As opções exibidas continuam as 7 atuais.

### Plano TDD

- RED: os testes de reprodução registrados em `evidencias/T008.md` falham com o código atual (operação extra `/status ""`).
- GREEN: ignorar `onValueChange('')` (ou valor fora das opções) quando o status atual não está na lista, preservando o valor original no estado do formulário e no cálculo do patch.
- REFACTOR: nomes e extração mínima, sem mudar a interface do componente.

### Validação

- `npm run test -- --run src/components/modals`, `npx --no-install tsc -p tsconfig.app.json --noEmit`, `npm run lint`

## T016 — Deduplicar o escopo de foco do Radix e cobrir a escolha de status por E2E

- Status: concluída
- Issue: #557
- Dependências: T015
- Paralela: sim
- Requisitos: RF-001, RNF-001
- Caminhos sob responsabilidade: `frontend/package.json`, `frontend/package-lock.json`, `frontend/playwright.config.ts`, `frontend/e2e/critical/product-status-edit.spec.ts`, `frontend/src/components/modals/ProductEditModal.status.test.tsx`

### Escopo

Risco comprovado na revisão da T015 e aprovado pelo usuário em 2026-12-12 como tarefa extra. Há duas cópias de `@radix-ui/react-focus-scope` (1.1.7 pelo Dialog, 1.1.16 pelo Select); abrir o Select de status dentro do modal de edição de produto estoura a pilha no jsdom e provavelmente impede a escolha no navegador (não confirmado). Deixar uma única versão instalada, confirmar o comportamento no navegador real com E2E e trocar o teste unitário do critério 3 da T015 para o clique no item.

### Critérios de conclusão

- `npm ls @radix-ui/react-focus-scope` mostra uma única versão instalada.
- E2E no navegador real: abrir o modal de edição de um produto, escolher outro status pela lista e salvar persiste o novo status, sem erro de página.
- O teste de escolha explícita em `ProductEditModal.status.test.tsx` usa o caminho do usuário (abrir a lista e clicar no item) e passa.
- Nenhuma regressão: testes, lint, tipos e build do frontend; cobertura de branches continua ≥ 90%.

### Plano TDD

- RED: com as dependências atuais, o teste unitário pelo clique no item e o E2E são executados e o resultado é registrado (se o E2E passar antes da correção, registrar que o defeito não se manifesta no navegador).
- GREEN: menor mudança de dependências (atualização ou `overrides`) que deixe uma única cópia.
- REFACTOR: nenhum além de organização do teste.

### Validação

- `npm ls @radix-ui/react-focus-scope`, `npm ci`, `npm run test -- --run`, `npm run lint`, `npm run build`
- `npx playwright test --project=real e2e/critical/product-status-edit.spec.ts` com a pilha `docker-compose-e2e.yml`

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|
| 2026-12-10 | T001 | concluída | 38/38 testes de política e badges; RED `--policy` desconhecido; [evidências](evidencias/T001.md) | Revisor: APROVADO. README e `test_coverage_badge.py` ainda citam 70% (corrigir em T012). |
| 2026-12-10 | T009 | concluída | 6 + 16 testes; 159 arquivos removidos do índice; build em checkout do índice; [evidências](evidencias/T009.md) | Revisor: APROVADO. Remoções só no índice até o commit; `actionlint` não rodou localmente. |
| 2026-12-11 | T011 | concluída | 13/13 testes do validador; release `1.0.1` criada, rascunho `v1.0.0` removido (tag preservada), wiki publicada (`2439729`); [evidências](evidencias/T011.md) | Revisor: APROVADO. Validador já aceitava a seção (caracterização); seção no fim do CHANGELOG por causa de `prepare_release_changelog.py`. Links para `develop` e para a evidência só resolvem após o merge. |
| 2026-12-11 | T002 | concluída | 327/327 `Tests.Security` com Docker (reexecução do orquestrador); suíte completa 1452/1452; backend 3121→3280/3832 (85,6%); [evidências](evidencias/T002.md) | Revisor: APROVADO condicionado à reexecução com Docker, já feita. +159 de +170; defeito de dupla codificação levado para T014. |
| 2026-12-11 | T010 | concluída | 11 + 7 + 17 testes; Code Quality Good em Maintainability e Reliability (`main` `b5712a2`, captura de 2026-12-11); [evidências](evidencias/T010.md) | Revisor: APROVADO (parte automatizável); achados MÉDIO/BAIXOS corrigidos na rodada 2 e conferidos pelo orquestrador. O painel analisa `main`; badges aparecem só após o primeiro push em `develop`. |
| 2026-12-11 | T006 | concluída | 58 testes direcionados (2 execuções), lint ok; frontend 3070→3203/3719 (86,1%); [evidências](evidencias/T006.md) | Revisor: APROVADO. +133 de +150: 47 ramos de `chart.tsx` sem uso real (remoção exige tarefa nova); defeito baixo em `chart.tsx:239` (zero sem formatação). Timeout próprio de 15 s nos casos do gráfico após a revisão. |
| 2026-12-11 | T014 | concluída | 27/27 `Tests.Encoding` (build padrão e `--artifacts-path` externo), 3/3 `RegisteredUsers.encoding`, lint ok; RED 13 falhas com os literais antigos; [evidências](evidencias/T014.md) | Revisor: APROVADO; achado MÉDIO (localização do projeto) corrigido com `[CallerFilePath]`. Pendência: nomes de testes com dupla codificação em 10 arquivos de teste do frontend (parte corrigida na T008). |
| 2026-12-11 | T004 | concluída | Classes da tarefa 1055/1298 → 1249/1298 (+194 ramos); suíte completa 1871/1871, backend 3585/3832 (93,5%) com T003/T014; filtro da tarefa 572/572 duas vezes; [evidências](evidencias/T004.md) | Revisor: APROVADO COM RESSALVAS; achados MÉDIO (relógio do host × banco; defeito suspeito em `ProdutoRepository.cs:194`, código morto) tratados. Déficit para a T005: 0 ramos. |
| 2026-12-11 | T003 | concluída | Controllers 624/729 → 721/729 (+97 ramos); filtro `Tests.Controllers` 369/369 duas vezes; suíte completa 1874/1874; backend 3588/3832 (93,6%) com T004/T014; [evidências](evidencias/T003.md) | Revisor: APROVADO (achados BAIXO de força de asserção, sem ação). Depende de arquivos de suporte da T002 (`Tests.Security`); entram juntas. 8 ramos inalcançáveis justificados. |
| 2026-12-11 | T008 | concluída | Ganho da T008 +150 ramos (3203 → 3353/3719, 90,16% só com a T008); consolidado 3460/3719 (93,03%); suíte completa 206 arquivos/1460 testes; `tsc` e `lint` ok; [evidências](evidencias/T008.md) | Revisor: APROVADO COM RESSALVAS; ressalvas tratadas (mutação comprova o teste de falha tardia). Defeito real em `ProductEditModal.tsx` (envia `/status ""` para status fora das opções) aguardando decisão do usuário para tarefa própria. |
| 2026-12-11 | T007 | concluída | Páginas `admin`/`mentee`/`mentor`/`loan` 709/845 → 816/845 (+107 ramos, meta +110 com déficit justificado); validação das pastas 54 arquivos/214 testes; suíte completa 1460 testes; frontend 3460/3719 (93,03%); [evidências](evidencias/T007.md) | Revisor: APROVADO COM RESSALVAS; ressalvas tratadas (mocks no contrato, asserções de corrida comprovadas por mutação). Defeito confirmado em `pages/mentor/Disabled.tsx` (lista habilitados; coluna de data errada) depende de decisão de produto. Instabilidade sob carga em `Auditoria.test.tsx` (fora da posse). |
| 2026-12-11 | T005 | concluída | `Program` 73→95/102, `E2eSeedRunner` 0→16/18, `FiltroAuditoriaDTO` 13→18/18, `AddProdutoDTO` 38→42/42, `SeedOptions` 36→40/40 (+51 ramos); filtro da tarefa 119/119 duas vezes; suíte completa 1950/1950; backend 3639/3832 (94,9%); [evidências](evidencias/T005.md) | Revisor: APROVADO COM RESSALVAS (achados menores: semeadura testada por reflexão — costura em produção sugerida para tarefa própria; fábrica de ModelState chamada direto; CSRF de PATCH só sem prova). Instabilidade preexistente sob carga em `SharedAuthenticationThrottleTests`. |
| 2026-12-11 | T012 | em andamento | Parte local concluída: política em 90%; RED com relatórios antigos (frontend 82,55%, backend 81,45%, `exit=1`); GREEN com atuais (frontend 93,04%, backend 94,96%, `exit=0`); críticos 92,59%/97,19%; testes de cobertura e badges 39/39; README e wiki local alinhados; [evidências](evidencias/T012.md) | Pendente: commit/PR e run do `container-ci.yml` com gate de 90%; commit/push da wiki e run de referência (pergunta aberta), ambos dependem de autorização do usuário. `test_coverage_badge.py` transferido da T001. |
| 2026-12-11 | T015 | concluída | RED 9/12 falhas com o código original (`/status ""`, PATCH sem alterações, opção vazia extra), confirmado por mutação; GREEN modals 30/30 (2 execuções), suíte 1472 testes, `tsc` e `lint` ok; frontend 3464/3721 (93,09%); [evidências](evidencias/T015.md) | Revisor: APROVADO COM RESSALVAS. Risco fora da posse: duas cópias de `@radix-ui/react-focus-scope` (Dialog 1.1.7 × Select 1.1.16) causam estouro de pilha ao abrir o Select no modal (comprovado no jsdom; provável no navegador, não confirmado) — tarefa própria sugerida. Gatilho de status fora da lista fica em branco (decisão de produto). |
| 2026-12-12 | T016 | concluída | `focus-scope` de 3 cópias para 1 (1.1.16); RED unitário com estouro de pilha e E2E por teclado falhando (clique já passava); GREEN E2E novo 2/2 (revisor 6/6), 1472 testes, lint/tsc/build ok, E2E `critical/` 16 e `ui` 238; cobertura 93,09%; [evidências](evidencias/T016.md) | Revisor: APROVADO COM RESSALVAS. Pendência ALTA preexistente (não é regressão): com a lista de status aberta, `Escape` ou clique no fundo fecha o modal, descarta a edição e deixa a página sem responder a cliques (`body` com `pointer-events: none`) até recarregar; causa provável `dismissable-layer` duplicado; aguarda decisão do usuário. |
| 2026-12-12 | T012 | em andamento | Commits no ramo `chore/qualidade-e-releases-unidade-2` e [PR #564](https://github.com/ifpebj-ti/lab-solos/pull/564) para `develop`; wiki `Plano-de-Testes` publicada (`8749479`) com a pergunta aberta apontando para o PR | Falta: run do `container-ci.yml` com gate de 90% verde no PR e, após o merge, o run de referência em `develop` para substituir a medição local na wiki. |
| 2026-12-12 | T012 | concluída | Container CI [#49011529728](https://github.com/ifpebj-ti/lab-solos/actions/runs/49011529728) (execução 358) em `develop` no merge do #564 (`ed8413d`): Coverage policy e Quality gate verdes com gate de 90%; backend 94,96% (3639/3832), frontend 93,09% (3464/3721); críticos 97,19%/92,59%; badges publicados; wiki `Plano-de-Testes` com o run de referência; [evidências](evidencias/T012.md) | Libera a T013, que espera os 10 primeiros runs de PR após o gate. |
| 2026-12-13 | T013 | concluída | Mediana da duração do `container-ci.yml` em PR: antes 12.65 min (10 últimos runs antes do #564), depois 13.475 min (10 primeiros após o merge `ed8413d`); variação +6.5% (limite 20%); 1 run cancelado descartado; [evidências](evidencias/T013.md) | RNF-002 e CA-009 atendidos. |
