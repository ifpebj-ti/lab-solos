# Tarefas: Privacidade e tratamento de dados pessoais conforme a LGPD

- Status: concluída
- PRD: [prd.md](./prd.md)
- Especificação técnica: [techspec.md](./techspec.md)
- Atualizado em: 2026-12-13

Leia o PRD e a especificação técnica antes de cada tarefa. Use somente dados fictícios.

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001 | Define o texto-base usado por todas as outras. |
| 2 | T003, T005 | Página no frontend e procedimento têm arquivos distintos. |
| 3 | T002 | A aprovação pelo responsável do projeto LabOn precisa dos prazos da T005 e pode alterar o `aviso.md`. |
| 4 | T004, T006 | Links no app e wiki tocam repositórios e arquivos distintos; ambos dependem da aprovação. |

Regra de integração: T003 e T004 entram em `develop` no mesmo PR, aberto só depois da T002 concluída (aprovação pelo responsável do projeto LabOn; techspec, "Bloqueio por aprovação"). A T003 pode ser desenvolvida e validada antes, em branch, mas não é integrada sozinha, porque a allowlist do nginx tornaria a página acessível por endereço direto.

Posse compartilhada e sequencial:

- `.github/scripts/tests/test_privacy_notice_contract.py` é criado na T003 (seções e versão) e estendido na T004 (aprovação).
- `frontend/src/pages/privacy/**` é criado na T003 e ressincronizado na T004 com a versão aprovada do `aviso.md`, caso a T002 tenha publicado nova versão.
- `docs/privacidade/aviso.md` é criado na T001 e ajustado na T002.

Em todos os casos as tarefas dependem uma da outra, então não há edição simultânea.

Coordenação entre planos: `.codex/docs/specs/reformulacao-design/cobertura.json` pertence à spec [reformulacao-design](../reformulacao-design/); a T003 só acrescenta uma superfície nova, sem alterar as existentes. Partir sempre de `origin/develop` atualizado.

## Validação comum

Em `frontend/`: `npm ci`, `npm run test -- --run`, `npm run lint`, `npm run build`. Na raiz: `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v` e `python scripts/check_design_coverage.py --spec .codex/docs/specs/reformulacao-design --final`. E2E: `docker compose -f docker-compose-e2e.yml up -d --build --wait` e `npm run test:e2e -- --project=ui e2e/privacy-notice.spec.ts`.

## T001 — Consolidar o aviso de privacidade revisado

- Status: concluída
- Issue: #555
- Dependências: nenhuma
- Paralela: não
- Requisitos: RF-001, CA-001
- Caminhos sob responsabilidade: `docs/privacidade/aviso.md`, `docs/privacidade/aviso-rascunho.md`, `.codex/docs/specs/privacidade-e-lgpd/evidencias/T001.md`

### Escopo

Produzir `docs/privacidade/aviso.md` a partir da minuta e do inventário (`../validacao-unidade-dois/evidencias/privacidade.md`):

- IFPE como controlador e canal da Controladoria (`controladoria@reitoria.ifpe.edu.br` e Fala.BR, assunto "Dados Pessoais – LGPD");
- finalidades, categorias, retenção atual do código como critério inicial e direitos;
- operadores, cada um com a evidência de que trata dados pessoais de titulares em nome do controlador (Art. 5º, VII), registrada na tabela da evidência. Candidatos: hospedagem OCI e serviço de e-mail. Fornecedores sem tratamento de dados de titulares (por exemplo, GitHub/GHCR como registro de imagens) aparecem como fornecedores de infraestrutura, não como operadores;
- metadados de versão (`1.0.0`) e status "aguardando aprovação".

A minuta passa a apontar para o arquivo novo e mantém o aviso "não publicar" até T002.

### Critérios de conclusão

Todas as categorias do inventário aparecem no aviso. Nenhum `[PENDENTE]` permanece, exceto o bloco de aprovação.

### Plano TDD

- RED: `evidencias/T001.md` traz o checklist do CA-001: categorias do inventário, controlador, canal oficial, operadores com evidência, direitos e retenção. Contra a minuta atual, controlador, canal, operadores e aprovação estão pendentes, e `grep -c "\[PENDENTE\]" docs/privacidade/aviso-rascunho.md` é maior que zero.
- GREEN: redigir o aviso até todo item do checklist ter seção e o único `[PENDENTE]` restante ser o bloco de aprovação.
- REFACTOR: linguagem simples, frases curtas, títulos acessíveis.

### Validação

- `grep -c "\[PENDENTE\]" docs/privacidade/aviso.md` igual a 1 (bloco de aprovação)
- Revisão do `revisor-spec` contra o checklist da evidência e o CA-001.

### Notas

Documental: o checklist é a verificação objetiva no lugar do teste automatizado.

## T002 — Registrar a aprovação do aviso pelo responsável do projeto

- Status: concluída
- Issue: #555
- Dependências: T001, T005
- Paralela: não
- Requisitos: RNF-002, CA-007
- Caminhos sob responsabilidade: `docs/privacidade/aprovacao.md`, `docs/privacidade/aviso.md`, `docs/privacidade/procedimento-titulares.md`

### Escopo

Decisão de produto de 2026-12-13: não haverá aprovação da Controladoria do IFPE. O aprovador é o responsável pelo projeto LabOn (mantenedor do repositório). Registrar nome, cargo, data, versão aprovada e prazos adotados. O aviso e a página dizem que o texto é mantido pela equipe do projeto e que ainda não teve manifestação da Controladoria do IFPE; o canal oficial do IFPE para titulares continua indicado. Como o texto mudou, o aviso sobe para a versão 1.1.0. Revisar a URL do Fala.BR e os prazos do procedimento contra a LGPD (Art. 18 e 19).

### Critérios de conclusão

`aprovacao.md` tem aprovador, cargo, data, versão igual à de `aviso.md` e os prazos adotados. O aviso traz a ressalva sobre a Controladoria.

### Plano TDD

- RED: `test -f docs/privacidade/aprovacao.md` falha (o registro não existe) e o contrato de aprovação não encontra o arquivo.
- GREEN: registro preenchido e aviso 1.1.0.
- REFACTOR: não se aplica.

### Validação

- `grep -E "^- (Aprovador|Cargo|Data|Versão aprovada|Prazos confirmados):" docs/privacidade/aprovacao.md` lista os cinco campos preenchidos.
- `python -m unittest discover -s .github/scripts/tests -p "test_privacy_notice_contract.py" -v` confirma a versão igual à de `docs/privacidade/aviso.md`.

### Notas

Evidência em [evidencias/T002.md](./evidencias/T002.md). A aprovação não substitui a manifestação da Controladoria nem atesta conformidade jurídica.

## T003 — Criar a página pública /privacidade

- Status: concluída
- Issue: #555
- Dependências: T001
- Paralela: sim
- Requisitos: RF-002, RNF-001, RNF-004, CA-002, CA-004
- Caminhos sob responsabilidade: `frontend/src/pages/Privacy.tsx`, `frontend/src/pages/Privacy.test.tsx`, `frontend/src/pages/privacy/**`, `frontend/src/routes.tsx`, `frontend/src/routes.test.tsx`, `frontend/nginx.conf`, `.github/scripts/tests/test_browser_security_policy.py`, `.github/scripts/tests/test_privacy_notice_contract.py`, `.codex/docs/specs/reformulacao-design/cobertura.json`, `.codex/docs/specs/privacidade-e-lgpd/evidencias/T003/**`

### Escopo

- Página, módulo `privacy/privacyNotice.ts` e rota pública.
- `privacidade` na alternância ancorada da regex do nginx.
- Teste de contrato entre o módulo e `docs/privacidade/aviso.md` (seções e versão).
- Superfície nova em `cobertura.json` (rota `/privacidade`, perfil Visitante, família `acesso`), com status `compartilhada e validada` e capturas nas larguras e temas exigidos em `evidencias/T003/`.
- `intendedRoute.ts` não muda: `/privacidade` já é recusada como destino pós-login por não ser caminho de perfil.

### Critérios de conclusão

`/privacidade` renderiza sem sessão, com foco no `h1`, e com recarga direta. A política do nginx continua devolvendo 404 para caminhos não listados.

### Plano TDD

- RED:
  - `Privacy.test.tsx` (título, versão, controlador, canal e foco no `h1` ao montar);
  - `routes.test.tsx` (`/privacidade` sem sessão não renderiza a `Page404`);
  - `test_browser_security_policy.py` (regex com `privacidade`);
  - `check_design_coverage.py --final` falha com `ROUTE_UNCOVERED` assim que a rota existe sem superfície;
  - `test_privacy_notice_contract.py` (divergência entre módulo e `aviso.md`).
- GREEN: página, rota, conjunto público, nginx e módulo.
- REFACTOR: componente de seção reutilizável na página.

### Validação

- `npm run test -- --run src/pages/Privacy.test.tsx src/routes.test.tsx`
- `python scripts/check_design_coverage.py --spec .codex/docs/specs/reformulacao-design --final`
- `python -m unittest discover -s .github/scripts/tests -p "test_browser_security_policy.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_privacy_notice_contract.py" -v`
- `npm run lint` e `npm run build`

### Notas

Não integrar sozinha: entra no mesmo PR da T004, depois da T002 (ver "Regra de integração"). Em `cobertura.json`, `tarefa`, `onda` e `marco_aceite` da SUP-067 apontam para tarefas da spec `reformulacao-design` (T015, onda 14, e T017), como o validador exige; não se referem à T003 desta spec.

## T004 — Ligar o aviso no login e no cadastro

- Status: concluída
- Issue: #555
- Dependências: T002, T003
- Paralela: sim
- Requisitos: RF-003, RNF-001, RNF-002, RNF-004, CA-002, CA-003, CA-004, CA-007
- Caminhos sob responsabilidade: `frontend/src/pages/Login.tsx`, `frontend/src/pages/Login.test.tsx`, `frontend/src/pages/CreateAccount.tsx`, `frontend/src/pages/CreateAccount.test.tsx`, `frontend/src/pages/privacy/**`, `frontend/e2e/privacy-notice.spec.ts`, `frontend/e2e/browser-security.real.spec.ts`, `frontend/playwright.config.ts`, `.github/scripts/tests/test_privacy_notice_contract.py`

### Escopo

- Login: link "Aviso de privacidade" no rodapé, na mesma aba.
- Cadastro: link no diálogo de termos e junto ao checkbox, em nova aba, com nome acessível "Aviso de privacidade (abre em nova aba)" e `rel="noopener noreferrer"`.
- Remover o texto "[Política de Privacidade]" e trocar os contatos `@discente` pelo canal oficial.
- Ressincronizar `privacy/privacyNotice.ts` com a versão aprovada do `aviso.md`, se a T002 publicou nova versão.
- E2E anônimo com Axe em `privacy-notice.spec.ts`, incluído em `uiTestFiles` do `playwright.config.ts`, cobrindo o link do login (mesma aba) e o do cadastro (nova aba).
- `browser-security.real.spec.ts`: `/privacidade` e `/privacidade/` no laço de rotas públicas (200 com CSP) e `/privacidade/x` com 404.
- Verificação de aprovação no contrato.

### Critérios de conclusão

Tab até o link e Enter abre o aviso com foco no `h1`, no login e no cadastro. Axe sem violações sérias ou críticas em 1280 px e 390 px. A rota tem os mesmos cabeçalhos de segurança das demais rotas públicas. O contrato falha sem `aprovacao.md` válido.

### Plano TDD

- RED:
  - `Login.test.tsx` e `CreateAccount.test.tsx` procuram o link pelo nome acessível com `href="/privacidade"` e a ausência de "[Política de Privacidade]";
  - `npm run test:e2e -- --list --project=ui` não lista `privacy-notice.spec.ts`;
  - o E2E `privacy-notice.spec.ts` falha;
  - `browser-security.real.spec.ts` falha para `/privacidade`;
  - o contrato falha sem aprovação.
- GREEN: links, textos, inclusão em `uiTestFiles` e rotas no teste de segurança.
- REFACTOR: rodapé público compartilhado, se houver repetição.

### Validação

- `npm run test -- --run src/pages/Login.test.tsx src/pages/CreateAccount.test.tsx`
- `npm run test:e2e -- --list --project=ui` lista `privacy-notice.spec.ts`
- `npm run test:e2e -- --project=ui e2e/privacy-notice.spec.ts`
- Job Browser security E2E no PR (projeto `security`, atrás do Caddy)
- `python -m unittest discover -s .github/scripts/tests -p "test_privacy_notice_contract.py" -v`

### Notas

Evidência em [evidencias/T004.md](./evidencias/T004.md). A verificação de aprovação no contrato ficou em `PrivacyApprovalContractTests`.

## T005 — Documentar e ensaiar o procedimento de titulares

- Status: concluída
- Issue: #555
- Dependências: T001
- Paralela: sim
- Requisitos: RF-005, RNF-003, CA-006
- Caminhos sob responsabilidade: `docs/privacidade/procedimento-titulares.md`, `.codex/docs/specs/privacidade-e-lgpd/evidencias/T005.md`

### Escopo

Procedimento com:

- recebimento pelo canal da Controladoria;
- identificação proporcional, confirmando o e-mail da conta sem pedir documento quando ele não for necessário;
- encaminhamento à equipe do LabOn;
- execução (acesso, correção, exclusão ou anonimização, conforme as regras do sistema);
- prazos de resposta por tipo de pedido, como proposta para a Controladoria confirmar na T002:
  - confirmação e acesso: formato simplificado imediato, ou declaração completa em até 15 dias (LGPD, Art. 19, I e II);
  - correção, exclusão e anonimização: prazo proposto pela equipe, já que o Art. 18, §5º, remete os prazos a regulamento ainda sem prazo geral fixado;
  - observação de que, por ser órgão público, o IFPE deve observar a legislação específica (Art. 23, §3º: Habeas Data, Lei 9.784/1999 e Lei de Acesso à Informação), que pode prevalecer sobre os prazos acima;
- registro com acesso restrito e encerramento.

Ensaio com dois casos fictícios: um de acesso e um de correção.

### Critérios de conclusão

Todas as etapas têm responsável e cada tipo de pedido tem prazo. O ensaio está registrado sem dados reais.

### Plano TDD

- RED: o checklist do CA-006 (recebimento, identificação, encaminhamento, prazo por tipo, encerramento, responsável por etapa) aplicado ao documento vazio falha.
- GREEN: procedimento e ensaio.
- REFACTOR: fluxograma em Mermaid, se ajudar a leitura.

### Validação

- Revisão do `revisor-spec` contra o CA-006 e o RNF-003.

## T006 — Publicar a página de LGPD na wiki

- Status: concluída
- Issue: #555
- Dependências: T002, T005
- Paralela: sim
- Requisitos: RF-004, CA-005
- Caminhos sob responsabilidade: `../lab-solos.wiki/Privacidade-e-LGPD.md`, `../lab-solos.wiki/Home.md`, `../lab-solos.wiki/Requisitos-de-Segurança.md`, `../lab-solos.wiki/Guia-de-Boas-Práticas-de-Desenvolvimento-Seguro.md`, `../lab-solos.wiki/Modelagem-de-risco.md`, `.codex/docs/specs/privacidade-e-lgpd/evidencias/T006.md`

### Escopo

Criar a página com o resumo do aviso aprovado, o link para `/privacidade` e o procedimento. Linkar a partir da Home e das páginas de segurança. Corrigir as afirmações não verificadas de criptografia de dados pessoais: o RS-05 e as mitigações de `Modelagem-de-risco.md` ("Criptografia de dados sensíveis no banco de dados" e "Criptografia de dados em trânsito e em repouso"), descrevendo as proteções reais (TLS, hash de senha, payloads de recuperação cifrados, hash de identificadores de sessão). O push da wiki só acontece com autorização explícita (dada para este ciclo pelo orquestrador).

### Critérios de conclusão

A partir da Home, um clique chega à página. O conteúdo coincide com o aviso aprovado. O RS-05 e a modelagem de risco não afirmam mais criptografia não verificada. A página informa que o aviso é aprovado pelo responsável do projeto e que a Controladoria do IFPE não se manifestou.

### Plano TDD

- RED:
  - `grep -ril lgpd ../lab-solos.wiki/*.md` retorna vazio;
  - `grep -c "Todos os dados sensíveis" ../lab-solos.wiki/Requisitos-de-Segurança.md` retorna 1;
  - `grep -c "Criptografia de dados sensíveis no banco\|em trânsito e em repouso" ../lab-solos.wiki/Modelagem-de-risco.md` retorna 2.
- GREEN: a página, os links e a correção do RS-05.
- REFACTOR: padronizar os links absolutos como no resto da Home.

### Validação

- `grep -l "Privacidade-e-LGPD" ../lab-solos.wiki/Home.md ../lab-solos.wiki/Requisitos-de-Segurança.md ../lab-solos.wiki/Guia-de-Boas-Práticas-de-Desenvolvimento-Seguro.md` lista os três arquivos.
- `grep -c "Todos os dados sensíveis" ../lab-solos.wiki/Requisitos-de-Segurança.md` retorna 0.
- `grep -c "Criptografia de dados sensíveis no banco\|em trânsito e em repouso" ../lab-solos.wiki/Modelagem-de-risco.md` retorna 0.
- Revisão do `revisor-spec`.

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|
| 2026-12-13 | T001 | concluída | [evidencias/T001.md](./evidencias/T001.md) | Aviso 1.0.0, aguardando aprovação; único `[PENDENTE]` no bloco de aprovação. |
| 2026-12-13 | T005 | concluída | [evidencias/T005.md](./evidencias/T005.md) | Prazos de correção (15 dias) e exclusão/anonimização (30 dias) propostos; adotados na T002 pelo responsável do projeto. |
| 2026-12-13 | T003 | concluída | [evidencias/T003/README.md](./evidencias/T003/README.md) | Desenvolvida em `feat/privacidade-pagina`; integra no mesmo PR da T004. Capturas refeitas para o aviso 1.1.0. |
| 2026-12-13 | T002 | concluída | [evidencias/T002.md](./evidencias/T002.md) | Aprovação pelo responsável do projeto LabOn; aviso 1.1.0 com a ressalva sobre a Controladoria do IFPE. |
| 2026-12-13 | T004 | concluída | [evidencias/T004.md](./evidencias/T004.md) | Links no login e no cadastro, E2E com Axe e rotas no teste de segurança. |
| 2026-12-13 | T006 | concluída | [evidencias/T006.md](./evidencias/T006.md) | Página `Privacidade-e-LGPD` na wiki e correção do RS-05 e da modelagem de risco. |
