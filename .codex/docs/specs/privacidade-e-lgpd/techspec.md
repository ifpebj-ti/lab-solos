# Especificação técnica: Privacidade e tratamento de dados pessoais conforme a LGPD

- Status: aprovado
- PRD: [prd.md](./prd.md)
- Atualizado em: 2026-12-13
- Validação de design: desnecessária (decisões de design definidas na descoberta)

## Resumo técnico

Criar a página pública `/privacidade` no frontend com o conteúdo do aviso aprovado. Ela é liberada no roteamento do React, na lista de rotas públicas de autenticação e na allowlist do nginx, com link no cadastro e no login. A página de LGPD na wiki e o procedimento de titulares ficam em Markdown versionado (`docs/privacidade/`) e espelhados na wiki. A publicação da página e dos links depende da aprovação registrada pelo responsável do projeto LabOn (RNF-002); a Controladoria do IFPE não aprova o aviso, e o texto diz isso.

## Estado atual

- `docs/privacidade/aviso-rascunho.md`: minuta com o controlador, o canal, o compartilhamento, a retenção e a aprovação marcados como pendentes.
- `.codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md`: inventário por categoria, com os arquivos-fonte.
- `frontend/src/pages/CreateAccount.tsx`, linhas 427–443: o diálogo de termos cita "[Política de Privacidade]" sem link. As linhas 391 e 511 usam um e-mail `@discente.ifpe.edu.br` como contato.
- `frontend/src/routes.tsx`, linha 421 em diante: rotas públicas sem wrapper. Não há rota de privacidade.
- `frontend/src/auth/intendedRoute.ts`: `PUBLIC_AUTH_PATHS` só serve para recusar o retorno pós-login a rotas públicas; `/privacidade` já é recusada por não ser caminho de perfil (`!isKnownProfilePath`, linha 120). Não precisa mudar.
- `scripts/check_design_coverage.py --spec .codex/docs/specs/reformulacao-design --final` roda no job Frontend quality (`container-ci.yml:117`). Toda rota de `routes.tsx` precisa de uma superfície em `.codex/docs/specs/reformulacao-design/cobertura.json` com status aceito (`redesenhada e validada`, `compartilhada e validada` ou `exclusão aprovada`) e evidência; senão a CI falha com `ROUTE_UNCOVERED`.
- `frontend/nginx.conf`: allowlist explícita `^/(?:change-password-required|forgot-your-password|reset-password|create-account)/?$`, fixada por `.github/scripts/tests/test_browser_security_policy.py:127`.
- `frontend/playwright.config.ts`: cada projeto usa uma lista fechada de arquivos (`realTestFiles`, `uiTestFiles`, `securityTestFiles`). Um spec novo só roda se for incluído numa delas. A CI roda `--project=real --project=ui` no job de E2E e o projeto `security` no job Browser security E2E.
- `frontend/e2e/browser-security.real.spec.ts` (projeto `security`, atrás do Caddy): o laço das rotas públicas (linhas 502 a 508) confere status 200 e CSP em `/`, `/login`, `/forgot-your-password`, `/reset-password` e `/create-account`. O projeto `ui` acessa o nginx direto, sem Caddy, então não vê a CSP.
- Wiki: nenhuma página de conteúdo sobre LGPD. `Requisitos-de-Segurança.md`, RS-05, afirma criptografia de todos os dados sensíveis, o que não foi verificado.

## Arquitetura proposta

1. **Conteúdo:** `docs/privacidade/aviso.md` é a fonte versionada do aviso aprovado (versão, data, aprovação). O frontend usa um módulo TypeScript estático (`frontend/src/pages/privacy/privacyNotice.ts`) com as seções do aviso, para evitar uma dependência nova de renderização de Markdown. Um teste de contrato garante que os títulos das seções e a versão do módulo coincidam com `docs/privacidade/aviso.md`.
2. **Página:** `frontend/src/pages/Privacy.tsx` usa o layout das páginas públicas (como `ForgotPassword`): `<main>` com `h1` focável, sumário com âncoras, seções e link de volta.
3. **Rotas:**
   - `<Route path='/privacidade' element={<Privacy />} />` em `routes.tsx`;
   - `privacidade` na alternância ancorada da regex do nginx (`^/(?:...|privacidade)/?$`);
   - asserção correspondente atualizada no teste de política;
   - superfície nova (`SUP-xxx`, rota `/privacidade`, perfil Visitante, família `acesso`) em `cobertura.json`, com status `compartilhada e validada` e evidência das larguras e temas exigidos, como as outras páginas públicas (por exemplo `SUP-041`).
4. **Links:**
   - no `Login.tsx`, rodapé com `<Link to='/privacidade'>` na mesma aba (não há formulário a preservar);
   - no `CreateAccount.tsx`, link no texto do diálogo de termos e junto ao checkbox, abrindo em nova aba (`target="_blank" rel="noopener noreferrer"`) para preservar o formulário, com "(abre em nova aba)" no nome acessível;
   - os contatos `@discente` são trocados pelo canal oficial do aviso.
5. **Wiki:** página `Privacidade-e-LGPD.md` gerada a partir de `docs/privacidade/aviso.md` e `docs/privacidade/procedimento-titulares.md`, com links adicionados em `Home.md`, `Requisitos-de-Segurança.md` e `Guia-de-Boas-Práticas-de-Desenvolvimento-Seguro.md`. O RS-05 é corrigido para refletir o que é de fato protegido (hash de senha, payloads de recuperação cifrados, hash de identificadores de sessão).
6. **Bloqueio por aprovação:** a página, a entrada no nginx e os links só entram em `develop` depois que `docs/privacidade/aprovacao.md` registrar o aprovador (responsável pelo projeto LabOn), a data, a versão e os prazos adotados. Como a allowlist do nginx tornaria a página acessível por endereço direto, a T003 também não é integrada sozinha: T003 e T004 vão no mesmo PR, aberto só depois da T002.

## Fluxos e componentes

```text
Login/Cadastro --(Link /privacidade)--> Privacy.tsx --(conteúdo)--> privacyNotice.ts <=(contrato)=> docs/privacidade/aviso.md
Requisição direta /privacidade --> Caddy --> nginx (allowlist) --> index.html --> React Router --> Privacy.tsx
```

## Contratos e APIs

Sem mudanças de API. Contrato de rota: `GET /privacidade` e `GET /privacidade/` retornam 200 com `index.html`; outras variações (`/privacidade/x`) continuam 404.

## Dados e migrações

Nenhuma.

## Segurança, privacidade e permissões

- A rota é pública e só leitura, com o mesmo CSP e os mesmos cabeçalhos do frontend (`infra/proxy/security-headers.caddy`, `nginx.conf`).
- Nenhum dado pessoal real no conteúdo nem nos testes.
- Todo link aberto em nova aba (inclusive o externo para o Fala.BR) usa `rel="noopener noreferrer"`.

## Falhas, observabilidade e operação

- Página estática: sem chamadas de rede, sem novo ponto de falha.
- O procedimento de titulares define o registro de solicitações fora do sistema (planilha ou protocolo da Controladoria) com acesso restrito. Detalhe em `docs/privacidade/procedimento-titulares.md`.

## Compatibilidade, disponibilização e reversão

Disponibilização normal por release, só depois da aprovação. Reversão:

- **Código:** remover os links do login e do cadastro, a rota, a entrada do nginx e a superfície em `cobertura.json`, junto com os testes correspondentes. Nenhuma dependência de dados.
- **Wiki:** reverter o commit da página `Privacidade-e-LGPD.md` e dos links (repositório `lab-solos.wiki`, separado).
- **Aprovação revogada ou nova versão não aprovada:** voltar o módulo `privacyNotice.ts` e `docs/privacidade/aviso.md` à última versão aprovada registrada em `aprovacao.md`. Se não houver versão aprovada, aplicar a reversão do código e da wiki.

## Estratégia TDD e pirâmide de testes

### RED

- `Privacy.test.tsx`: renderiza o título, a versão, a data, o controlador e o canal, e o `h1` recebe foco ao montar; falha porque a página não existe.
- `routes.test.tsx`: `/privacidade` sem sessão renderiza a página, e não a `Page404` nem um redirecionamento.
- `check_design_coverage.py --final`: falha com `ROUTE_UNCOVERED` para `/privacidade` até a superfície existir em `cobertura.json`.
- `Login.test.tsx` e `CreateAccount.test.tsx`: link com nome acessível "Aviso de privacidade" (no cadastro, "Aviso de privacidade (abre em nova aba)") e `href="/privacidade"`; não existe texto "[Política de Privacidade]".
- `test_browser_security_policy.py`: a regex do nginx inclui `privacidade`.
- `test_privacy_notice_contract.py` (novo, em `.github/scripts/tests`): na T003, seções e versão de `privacyNotice.ts` iguais às de `docs/privacidade/aviso.md`; na T002/T004, `aprovacao.md` com aprovador, cargo, data, versão igual à do aviso e prazos, e a ressalva de que a Controladoria do IFPE não se manifestou presente no `aviso.md`, no módulo e na aprovação.
- E2E `privacy-notice.spec.ts` (incluído em `uiTestFiles`): acesso direto anônimo dá 200, Tab no link do login abre o aviso na mesma aba e Tab no link do cadastro abre em nova aba, ambos com foco no `h1`, e o Axe não aponta violações sérias ou críticas em 1280 px e 390 px. O RED inclui provar que o spec aparece em `npm run test:e2e -- --list --project=ui`.
- `browser-security.real.spec.ts`: `/privacidade` e `/privacidade/` entram no laço de rotas públicas (200 com CSP), e `/privacidade/x` responde 404.

### GREEN

Página, módulo de conteúdo, rotas, nginx, links e documentos, nessa ordem e com o mínimo necessário para cada teste.

### REFACTOR

Extrair o rodapé público, se o mesmo bloco de links se repetir em Login, cadastro e Privacy.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Frontend unitário | `npm run test -- --run src/pages/Privacy.test.tsx` | `container-ci.yml` Frontend quality | — |
| Lint e build | `npm run lint`, `npm run build` | Frontend quality | — |
| Cobertura de design | `python scripts/check_design_coverage.py --spec .codex/docs/specs/reformulacao-design --final` | Frontend quality | Superfície nova em `cobertura.json` (T003) |
| Contratos Python | `python -m unittest discover -s .github/scripts/tests -p "test_*privacy*.py" -v` e `test_browser_security_policy.py` | Workflow contracts | Novo teste entra na descoberta automática |
| E2E e Axe | `npm run test:e2e -- --project=ui e2e/privacy-notice.spec.ts` | E2E Playwright (`--project=real --project=ui`) | Incluir o spec em `uiTestFiles` |
| Cabeçalhos | `npm run test:e2e -- --project=security e2e/browser-security.real.spec.ts` com a pilha de segurança | Browser security E2E | — |
| Wiki | Revisão manual e `git -C ../lab-solos.wiki diff` | — | Wiki fora da CI; evidência em `evidencias/` |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001 | `docs/privacidade/aviso.md`, `aprovacao.md` | `test_privacy_notice_contract.py` | Registro de aprovação |
| RF-002 | `Privacy.tsx`, `routes.tsx`, `nginx.conf`, `cobertura.json` | `Privacy.test.tsx`, `routes.test.tsx`, `test_browser_security_policy.py`, `check_design_coverage.py`, E2E | E2E anônimo |
| RF-003 | `Login.tsx`, `CreateAccount.tsx` | `Login.test.tsx`, `CreateAccount.test.tsx`, E2E por teclado | — |
| RF-004 | Wiki `Privacidade-e-LGPD.md`, Home, RS-05 | Revisão documental | `evidencias/T006.md` |
| RF-005 | `docs/privacidade/procedimento-titulares.md` | Ensaio com caso fictício | `evidencias/T005.md` |
| RNF-001 | `Privacy.tsx` | Axe no E2E | Relatório do Playwright |
| RNF-002 | `aprovacao.md` e dependência entre T004 e T002 | `test_privacy_notice_contract.py` | — |
| RNF-003 | Documentos e fixtures | Revisão no `revisor-spec` | — |
| RNF-004 | `nginx.conf`, Caddy | `test_browser_security_policy.py`, `browser-security.real.spec.ts` | — |
| CA-001 | Aviso | Contrato e revisão contra o inventário | — |
| CA-002 | Rota, nginx e cabeçalhos | E2E anônimo, `browser-security.real.spec.ts` e teste de política | — |
| CA-003 | Links | Testes de componente e E2E de teclado | — |
| CA-004 | Página | Axe | — |
| CA-005 | Wiki | Revisão | — |
| CA-006 | Procedimento e prazos por tipo de pedido | Ensaio | `evidencias/T005.md` |
| CA-007 | `aprovacao.md` | Contrato bloqueia sem aprovação | — |

## Alternativas e decisões

| Decisão | Alternativas | Recomendação | Escolha confirmada | Consequências |
|---|---|---|---|---|
| Local do aviso | Rota no app, só wiki | Rota no app | Rota no app | Mudança no nginx e nos testes de política |
| Formato do conteúdo | Markdown renderizado (dependência nova), módulo TS estático | Módulo TS com teste de contrato | Módulo TS | Sem dependência nova; o contrato evita divergência |
| Controlador | IFPE, equipe, pendente | IFPE + Controladoria | IFPE + Controladoria | Publicação depende da aprovação do responsável do projeto; o aviso informa que a Controladoria não se manifestou |

## Riscos e mitigação

- **Aprovação ausente:** sem `aprovacao.md` válido, o contrato falha e T004 e T006 não avançam.
- **Texto parecer institucional:** o aviso e a página trazem a ressalva de que são mantidos pela equipe do projeto e de que a Controladoria do IFPE não se manifestou; o contrato verifica a ressalva no `aviso.md` e no módulo.
- **Divergência entre aviso e app:** o teste de contrato quebra a CI.
- **Allowlist do nginx ampla demais:** `privacidade` entra na alternância ancorada existente e o teste de política a fixa.

## Perguntas abertas

- Nenhuma. O aprovador é o responsável pelo projeto LabOn (registrado em T002).
