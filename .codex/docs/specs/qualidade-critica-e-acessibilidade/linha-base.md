# Linha de base: cobertura crítica

- Consulta: 2026-11-30; CI [Container CI, execução 46493200050](https://github.com/ifpebj-ti/lab-solos/actions/runs/46493200050), tentativa 1, commit `264a9354ec4dd97e450778ac02f1f1c107cdebe2`, concluída com sucesso.
- Fonte: artefato `coverage-html` desta execução, `frontend/coverage-summary.json` e `backend/Summary.json`.
- Meta: branches cobertos / branches totais por módulo; soma-se cada arquivo distinto uma só vez, comparando inteiros com 90%. Fluxos compartilham arquivos e não podem ser somados para obter o total. Os arquivos são a fronteira de componentes críticos e não prova funcional isolada.
- Limites: recorte explícito abrange entradas e regras centrais em ambos módulos. Arquivos gerados, migrações, DTOs, estilos, layout e persistência genérica fora da tomada de decisão não entram; dependências ainda podem afetar os fluxos e precisam de revisão em futuras mudanças. Testes relacionados não implicam cobertura total do componente; os motivos explicitam evidência indireta.

## Frontend por arquivo

| Arquivo | Branches cobertos/total |
|---|---:|
| `frontend/src/pages/Login.tsx` | 12/12 |
| `frontend/src/pages/CreateAccount.tsx` | 32/42 |
| `frontend/src/pages/RegistrationRequests.tsx` | 27/33 |
| `frontend/src/integration/Auth.ts` | 13/22 |
| `frontend/src/integration/Users.ts` | 18/22 |
| `frontend/src/pages/mentor/LoanCreation.tsx` | 35/40 |
| `frontend/src/pages/admin/LoansRequest.tsx` | 29/39 |
| `frontend/src/pages/admin/ReturnLoan.tsx` | 62/73 |
| `frontend/src/integration/Loans.ts` | 4/4 |
| `frontend/src/integration/Product.ts` | 9/11 |
| `frontend/src/pages/insert/Register.tsx` | 1/2 |
| `frontend/src/pages/products/ProductHistory.tsx` | 30/36 |
| `frontend/src/pages/FollowUp.tsx` | 30/37 |
| `frontend/src/pages/loan/LoanHistory.tsx` | 75/96 |
| `frontend/src/integration/Class.ts` | 7/12 |
| `frontend/src/pages/ViewClass.tsx` | 39/40 |
| `frontend/src/pages/RegisteredUsers.tsx` | 27/44 |
| `frontend/src/pages/Profile.tsx` | 15/18 |
| `frontend/src/pages/ChangePassword.tsx` | 20/23 |
| `frontend/src/pages/ForgotPassword.tsx` | 9/12 |
| `frontend/src/pages/ResetPassword.tsx` | 24/28 |

Total dos arquivos distintos encontrados: **518/646** (80.19%). A ausência de arquivo ou denominador zero exige investigação individual; a soma acima não substitui o verificador validado na tarefa T002.

## Backend

O artefato `Summary.json` reporta classes, não uma associação inequívoca por arquivo no formato contratual previsto para o verificador; não há contagens verificadas por arquivo neste levantamento. O recorte e o alcance da meta do backend **estão pendentes**, sem inferência a partir do agregado ou de nomes de classes. A T002 deverá consumir cobertura detalhada que preserve a relação com arquivos e identidade da mesma execução.

## Gate agregado existente, separado do recorte

Frontend: 2833/3525 branches. Backend: 2893/3610 branches, incluindo todos os assemblies do sumário. O gate existente é 70% por módulo; estes valores não são a medição do recorte crítico nem demonstram 90% nele.
