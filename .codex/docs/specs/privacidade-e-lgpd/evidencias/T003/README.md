# T003 — Página pública /privacidade

Dados fictícios apenas. O aviso (versão 1.0.0) ainda está com status "aguardando aprovação" (T002); a página reflete esse status e não substitui a aprovação institucional.

## RED (antes da implementação)

- `npm run test -- --run src/pages/Privacy.test.tsx src/routes.test.tsx`: `Privacy.test.tsx` falhou (módulo `./Privacy` inexistente) e `routes.test.tsx` falhou em "renders the public privacy notice without a session" (a rota caía na `Page404`). 1 teste falho + 1 arquivo sem carregar.
- `test_browser_security_policy.py`: 1 falha (regex do nginx sem `privacidade`).
- `test_privacy_notice_contract.py`: 3 falhas (módulo `privacyNotice.ts` ausente).
- `check_design_coverage.py --final`, com a rota já em `routes.tsx` e sem superfície: `ERROR ROUTE_UNCOVERED: rota atual sem superfície inventariada: /privacidade` / `FAIL: 1 problema(s) encontrado(s).`

## GREEN

Página `Privacy.tsx`, módulo `privacy/privacyNotice.ts`, rota `/privacidade`, `privacidade` na alternância do nginx e superfície SUP-067 em `cobertura.json`. Resultados na seção de comandos.

## REFACTOR

Seção reutilizável `privacy/PrivacySectionView.tsx` e renderização inline (`PrivacyInline.tsx`: código, negrito e link Fala.BR com `rel="noopener noreferrer"`).

## Capturas (Playwright/Chromium contra `vite` local, sem sessão, página inteira)

Larguras 320, 375, 767, 768 e 1440; temas claro e escuro. Em todas: sem rolagem horizontal da página e foco no `h1` ao carregar. Tabelas largas rolam dentro do próprio contêiner.

| Largura | Claro | Escuro |
|---|---|---|
| 320 | privacidade-claro-320.png | privacidade-escuro-320.png |
| 375 | privacidade-claro-375.png | privacidade-escuro-375.png |
| 767 | privacidade-claro-767.png | privacidade-escuro-767.png |
| 768 | privacidade-claro-768.png | privacidade-escuro-768.png |
| 1440 | privacidade-claro-1440.png | privacidade-escuro-1440.png |

Estados aplicáveis a página estática: inicial (renderização sem sessão, foco no `h1`) e navegação por âncora do sumário.
