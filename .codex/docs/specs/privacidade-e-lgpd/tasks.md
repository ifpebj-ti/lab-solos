# Tarefas: Privacidade e tratamento de dados pessoais conforme a LGPD

- Status: planejado
- PRD: [prd.md](./prd.md)
- Especificação técnica: [techspec.md](./techspec.md)
- Atualizado em: 2026-12-10

Leia o PRD e a especificação técnica antes de cada tarefa. Use somente dados fictícios.

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001 | Define o texto-base usado por todas as outras. |
| 2 | T002, T003, T005 | Aprovação (documento), página no frontend e procedimento têm arquivos distintos. |
| 3 | T004, T006 | Links no app e wiki tocam repositórios e arquivos distintos; ambos dependem da aprovação. |

Coordenação entre planos: `frontend/src/auth/intendedRoute.test.ts` também é alvo de [qualidade-e-releases-unidade-2](../qualidade-e-releases-unidade-2/tasks.md) (issue #557 T008). Não executar T003 em paralelo com aquela tarefa.

## Validação comum

Em `frontend/`: `npm ci`, `npm run test -- --run`, `npm run lint`, `npm run build`. Na raiz: `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v`. E2E: `docker compose -f docker-compose-e2e.yml up -d --build --wait` e `npm run test:e2e -- --project=ui privacy-notice`.

## T001 — Consolidar o aviso de privacidade revisado

- Status: pendente
- Issue: #555
- Dependências: nenhuma
- Paralela: não
- Requisitos: RF-001, CA-001
- Caminhos sob responsabilidade: `docs/privacidade/aviso.md`, `docs/privacidade/aviso-rascunho.md`

### Escopo

Produzir `docs/privacidade/aviso.md` a partir da minuta e do inventário (`../validacao-unidade-dois/evidencias/privacidade.md`):

- IFPE como controlador e canal da Controladoria (`controladoria@reitoria.ifpe.edu.br` e Fala.BR, assunto "Dados Pessoais – LGPD");
- finalidades, categorias, retenção atual do código como critério inicial, operadores (hospedagem OCI, e-mail, GitHub/GHCR) e direitos;
- metadados de versão (`1.0.0`) e status "aguardando aprovação".

A minuta passa a apontar para o arquivo novo e mantém o aviso "não publicar" até T002.

### Critérios de conclusão

Todas as categorias do inventário aparecem no aviso. Nenhum `[PENDENTE]` permanece, exceto o bloco de aprovação.

### Plano TDD

- RED: script de checagem pontual (ou o `revisor-spec`) que liste as categorias do inventário ausentes no aviso. Ele falha com a minuta atual.
- GREEN: redigir o aviso até a lista ficar vazia.
- REFACTOR: linguagem simples, frases curtas, títulos acessíveis.

### Validação

- Revisão do `revisor-spec` contra o inventário e o CA-001.

### Notas

Documental: a verificação objetiva substitui o teste automatizado.

## T002 — Registrar a aprovação institucional do aviso

- Status: pendente
- Issue: #555
- Dependências: T001
- Paralela: sim
- Requisitos: RNF-002, CA-007
- Caminhos sob responsabilidade: `docs/privacidade/aprovacao.md`

### Escopo

Encaminhar o aviso à Controladoria do IFPE ou a quem ela designar e registrar nome, cargo, data, versão aprovada e eventuais ajustes. Sem aprovação, a tarefa fica `bloqueada` com a causa, e T004 e T006 não avançam.

### Critérios de conclusão

`aprovacao.md` tem aprovador, data e versão iguais ao aviso. Ajustes pedidos foram incorporados ao `aviso.md` com nova versão.

### Plano TDD

- RED: o contrato de T003 (`test_privacy_notice_contract.py`), na verificação de aprovação adicionada em T004, falha sem `aprovacao.md`.
- GREEN: registro preenchido.
- REFACTOR: não se aplica.

### Validação

- `python -m unittest discover -s .github/scripts/tests -p "test_privacy_notice_contract.py" -v` (depois de T004)

### Notas

Ação externa e humana; o agente só prepara o pedido e registra a resposta.

## T003 — Criar a página pública /privacidade

- Status: pendente
- Issue: #555
- Dependências: T001
- Paralela: sim
- Requisitos: RF-002, RNF-001, RNF-004, CA-002, CA-004
- Caminhos sob responsabilidade: `frontend/src/pages/Privacy.tsx`, `frontend/src/pages/Privacy.test.tsx`, `frontend/src/pages/privacy/**`, `frontend/src/routes.tsx`, `frontend/src/routes.test.tsx`, `frontend/src/auth/intendedRoute.ts`, `frontend/src/auth/intendedRoute.test.ts`, `frontend/nginx.conf`, `.github/scripts/tests/test_browser_security_policy.py`, `.github/scripts/tests/test_privacy_notice_contract.py`

### Escopo

Criar a página, o módulo `privacy/privacyNotice.ts`, a rota pública, a entrada em `PUBLIC_AUTH_PATHS`, a allowlist do nginx (`^/privacidade/?$` na regex existente) e o teste de contrato entre o módulo e `docs/privacidade/aviso.md` (seções e versão).

### Critérios de conclusão

`/privacidade` renderiza sem sessão e com recarga direta. A política do nginx continua devolvendo 404 para caminhos não listados.

### Plano TDD

- RED:
  - `Privacy.test.tsx` (título, versão, controlador, canal);
  - `routes.test.tsx` (`/privacidade` sem sessão não renderiza a `Page404`);
  - `intendedRoute.test.ts` (rota pública);
  - `test_browser_security_policy.py` (regex com `privacidade`);
  - `test_privacy_notice_contract.py` (divergência entre módulo e `aviso.md`).
- GREEN: página, rota, conjunto público, nginx e módulo.
- REFACTOR: componente de seção reutilizável na página.

### Validação

- `npm run test -- --run src/pages/Privacy.test.tsx src/routes.test.tsx src/auth/intendedRoute.test.ts`
- `python -m unittest discover -s .github/scripts/tests -p "test_browser_security_policy.py" -v && python -m unittest discover -s .github/scripts/tests -p "test_privacy_notice_contract.py" -v`
- `npm run lint` e `npm run build`

### Notas

Pode ser integrada antes da aprovação desde que não haja link para a página. Ainda assim, a recomendação é integrar junto com T004.

## T004 — Ligar o aviso no login e no cadastro

- Status: pendente
- Issue: #555
- Dependências: T002, T003
- Paralela: sim
- Requisitos: RF-003, RNF-001, RNF-002, CA-002, CA-003, CA-004, CA-007
- Caminhos sob responsabilidade: `frontend/src/pages/Login.tsx`, `frontend/src/pages/Login.test.tsx`, `frontend/src/pages/CreateAccount.tsx`, `frontend/src/pages/CreateAccount.test.tsx`, `frontend/e2e/privacy-notice.spec.ts`, `.github/scripts/tests/test_privacy_notice_contract.py`

### Escopo

- Link "Aviso de privacidade" no rodapé do login e no cadastro (diálogo de termos e junto ao checkbox), abrindo em nova aba.
- Remover o texto "[Política de Privacidade]" e trocar os contatos `@discente` pelo canal oficial.
- E2E anônimo com Axe.
- Verificação de aprovação no contrato.

### Critérios de conclusão

Tab até o link e Enter abre o aviso. Axe sem violações sérias ou críticas em 1280 px e 390 px. O contrato falha sem `aprovacao.md` válido.

### Plano TDD

- RED:
  - `Login.test.tsx` e `CreateAccount.test.tsx` procuram um link com nome acessível e `href="/privacidade"`, e a ausência de "[Política de Privacidade]";
  - o E2E `privacy-notice.spec.ts` falha;
  - o contrato falha sem aprovação.
- GREEN: links e textos.
- REFACTOR: rodapé público compartilhado, se houver repetição.

### Validação

- `npm run test -- --run src/pages/Login.test.tsx src/pages/CreateAccount.test.tsx`
- `npm run test:e2e -- --project=ui privacy-notice`
- `python -m unittest discover -s .github/scripts/tests -p "test_privacy_notice_contract.py" -v`

## T005 — Documentar e ensaiar o procedimento de titulares

- Status: pendente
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
- prazo de resposta (15 dias, Art. 19 da LGPD, para acesso);
- registro com acesso restrito e encerramento.

Ensaio com dois casos fictícios.

### Critérios de conclusão

Todas as etapas têm responsável. O ensaio está registrado sem dados reais.

### Plano TDD

- RED: o checklist do CA-006 aplicado ao documento vazio falha.
- GREEN: procedimento e ensaio.
- REFACTOR: fluxograma em Mermaid, se ajudar a leitura.

### Validação

- Revisão do `revisor-spec` contra o CA-006 e o RNF-003.

## T006 — Publicar a página de LGPD na wiki

- Status: pendente
- Issue: #555
- Dependências: T002, T005
- Paralela: sim
- Requisitos: RF-004, CA-005
- Caminhos sob responsabilidade: `../lab-solos.wiki/Privacidade-e-LGPD.md`, `../lab-solos.wiki/Home.md`, `../lab-solos.wiki/Requisitos-de-Segurança.md`, `../lab-solos.wiki/Guia-de-Boas-Práticas-de-Desenvolvimento-Seguro.md`, `.codex/docs/specs/privacidade-e-lgpd/evidencias/T006.md`

### Escopo

Criar a página com o resumo do aviso aprovado, o link para `/privacidade` e o procedimento. Linkar a partir da Home e das páginas de segurança. Corrigir o RS-05 para descrever as proteções reais. O push da wiki só acontece com autorização explícita.

### Critérios de conclusão

A partir da Home, um clique chega à página. O conteúdo coincide com o aviso aprovado.

### Plano TDD

- RED: `grep -ril lgpd ../lab-solos.wiki/*.md` retorna vazio.
- GREEN: a página e os links.
- REFACTOR: padronizar os links absolutos como no resto da Home.

### Validação

- `grep -l "Privacidade-e-LGPD" ../lab-solos.wiki/Home.md ../lab-solos.wiki/Requisitos-de-Segurança.md`
- Revisão do `revisor-spec`.

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|
