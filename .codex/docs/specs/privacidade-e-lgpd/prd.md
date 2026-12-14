# PRD: Privacidade e tratamento de dados pessoais conforme a LGPD

- Status: aprovado
- Issue: #555
- Responsável: Nathan
- Atualizado em: 2026-12-13
- Validação de descoberta: confirmada

## Contexto e problema

O LabOn trata dados pessoais de Administradores, Mentores e Mentorados: nome, e-mail, telefone opcional, instituição, curso, cidade, vínculo com o responsável, sessões, histórico de empréstimos, notificações e trilha de auditoria com IP e user agent. O inventário técnico e uma minuta interna existem desde a #524 (`docs/privacidade/aviso-rascunho.md` e `.codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md`), mas a minuta está marcada como "não publicar".

Hoje:

- nenhuma página de conteúdo da wiki menciona LGPD;
- o cadastro (`CreateAccount.tsx`) diz "conforme nossa [Política de Privacidade]" em texto puro, sem link;
- não existe rota pública de privacidade;
- não existe procedimento documentado para solicitações de titulares;
- a #524 foi fechada com esses itens pendentes, conforme o próprio comentário de encerramento.

## Objetivo e métricas de sucesso

Dar transparência verificável ao tratamento de dados pessoais. Sucesso significa:

- aviso aprovado pelo responsável do projeto e publicado, acessível sem login a partir do cadastro e do login;
- página de privacidade e LGPD na wiki, ligada à Home e às páginas de segurança;
- procedimento de atendimento a titulares documentado e ensaiado com um caso fictício.

## Usuários e jornadas

- **Visitante**: antes de criar a conta, lê o aviso a partir do cadastro ou do login.
- **Usuário autenticado**: consulta o aviso a qualquer momento pelo mesmo endereço público.
- **Titular**: identifica o canal oficial para exercer direitos.
- **Equipe e avaliador**: verificam na wiki como os dados são tratados.

## Escopo

### Incluído

- Revisão da minuta com o IFPE como controlador e o canal da Controladoria (`controladoria@reitoria.ifpe.edu.br` e Fala.BR, assunto "Dados Pessoais – LGPD").
- Registro da aprovação pelo responsável do projeto LabOn: nome e cargo de quem aprova, data, versão e prazos adotados. A Controladoria do IFPE não aprova o aviso (decisão de 2026-12-13); o aviso diz que é mantido pela equipe do projeto e que ainda não teve manifestação da Controladoria.
- Página pública `/privacidade` no frontend, com links no cadastro e no login.
- Página da wiki sobre privacidade e LGPD, com links a partir da Home, de Requisitos de Segurança e do Guia de Boas Práticas.
- Procedimento operacional de atendimento a solicitações de titulares.
- Correção das afirmações não verificadas sobre dados pessoais na wiki (ex.: RS-05, "todos os dados sensíveis criptografados").

### Fora de escopo

- Parecer jurídico formal.
- Mudanças no modelo de dados ou nos prazos de retenção já implementados.
- Fluxo automatizado de solicitação de titular dentro do sistema.
- Registro de consentimento por usuário.

## Requisitos funcionais

### RF-001 — Aviso de privacidade aprovado

O aviso identifica o controlador (IFPE), o canal oficial de atendimento do IFPE, as finalidades, as categorias de dados, os critérios de retenção e descarte, o compartilhamento com operadores e os direitos do titular. Ele traz versão, data e o registro de aprovação pelo responsável do projeto, e diz de forma clara que é mantido pela equipe do projeto e que ainda não teve manifestação da Controladoria do IFPE.

### RF-002 — Publicação pública do aviso

O aviso fica disponível em `/privacidade`, sem login, inclusive por acesso direto ao endereço ou ao recarregar a página.

### RF-003 — Acesso a partir do cadastro e do login

O cadastro e o login trazem um link para `/privacidade`, que funciona com teclado. O texto "[Política de Privacidade]" sem link deixa de existir.

### RF-004 — Página de LGPD na wiki

A wiki tem uma página sobre privacidade e LGPD, consistente com o aviso publicado e alcançável a partir da Home e das páginas de segurança.

### RF-005 — Procedimento para solicitações de titulares

Um documento descreve recebimento, identificação proporcional do titular, encaminhamento, prazos de resposta, registro de acompanhamento e encerramento, com responsáveis e cuidados para não expor dados.

## Requisitos não funcionais

### RNF-001 — Acessibilidade

A página `/privacidade` e os links atendem ao padrão de acessibilidade já validado no projeto: Axe sem violações sérias ou críticas, navegação por teclado e foco visível.

### RNF-002 — Publicação condicionada à aprovação

Nenhuma versão do aviso é publicada ou linkada sem registro de aprovação pelo responsável do projeto LabOn (`docs/privacidade/aprovacao.md`), com a versão igual à do aviso. A aprovação não depende da Controladoria do IFPE, mas o aviso e a página deixam explícito que ela ainda não se manifestou. Até a aprovação, a minuta continua interna.

### RNF-003 — Sem dados pessoais reais

Exemplos, evidências e o ensaio do procedimento usam apenas dados fictícios.

### RNF-004 — Superfície pública controlada

A nova rota pública entra na allowlist do proxy do frontend sem abrir outras rotas e sem enfraquecer CSP ou cabeçalhos de segurança.

## Critérios de aceitação

### CA-001 — Conteúdo do aviso (RF-001, RNF-002)

- Dado o aviso aprovado
- Quando um revisor o compara com o inventário de privacidade
- Então todas as categorias, finalidades, critérios de retenção, operadores e direitos listados no inventário aparecem no aviso, que mostra versão, data e responsável pela aprovação
- Falha observável: categoria do inventário ausente do aviso, ou aviso sem registro de aprovação

### CA-002 — Acesso anônimo à página (RF-002, RNF-004)

- Dado um visitante sem sessão
- Quando acessa `https://labon.nmvr.me/privacidade` diretamente ou recarrega a página
- Então recebe HTTP 200 com o aviso, e os cabeçalhos de segurança são os mesmos das demais rotas públicas
- Falha observável: 404, redirecionamento para o login ou cabeçalhos de segurança ausentes

### CA-003 — Link no cadastro e no login (RF-003, RNF-001)

- Dado o cadastro ou o login
- Quando a pessoa navega com Tab até o link de privacidade e pressiona Enter
- Então a página `/privacidade` abre com foco no título; no login, na mesma aba; no cadastro, em nova aba anunciada no nome do link, sem perder o formulário em andamento
- Falha observável: o link não recebe foco, não abre o aviso ou o texto "[Política de Privacidade]" continua sem link

### CA-004 — Acessibilidade da página (RNF-001)

- Dada a página `/privacidade` em desktop e celular
- Quando a verificação Axe e o teste de teclado rodam
- Então não há violações sérias ou críticas, e todo o conteúdo é alcançável
- Falha observável: violação Axe sem exceção registrada

### CA-005 — Wiki de LGPD (RF-004)

- Dada a wiki
- Quando o avaliador parte da Home
- Então chega à página de privacidade e LGPD em até um clique, a página aponta para `/privacidade` e o RS-05 deixa de afirmar criptografia não verificada
- Falha observável: página inexistente, sem link na Home ou com conteúdo divergente do aviso

### CA-006 — Procedimento de titular (RF-005, RNF-003)

- Dado o procedimento documentado
- Quando a equipe ensaia uma solicitação fictícia de acesso e outra de correção
- Então o registro mostra recebimento, identificação proporcional, encaminhamento, resposta dentro do prazo definido no procedimento para aquele tipo de pedido e encerramento, sem dados reais
- Falha observável: etapa sem responsável ou ensaio com dado pessoal real

### CA-007 — Bloqueio sem aprovação (RNF-002)

- Dada a minuta ainda sem aprovação registrada pelo responsável do projeto
- Quando alguém tenta publicar o aviso ou linkar o cadastro
- Então a tarefa de publicação fica `bloqueada` e a minuta continua com o aviso "não publicar"
- Falha observável: publicação ou link sem registro de aprovação

## Estratégia de validação

- Testes de componente (Vitest + Testing Library) para os links e a página.
- Teste de rotas públicas (`routes.test.tsx`) e validador de cobertura de design (`check_design_coverage.py`).
- Teste de contrato do nginx (`test_browser_security_policy.py`).
- E2E Playwright do acesso anônimo e da navegação por teclado, com Axe.
- Revisão documental do aviso contra o inventário.
- Ensaio registrado do procedimento de titular.

## Dependências e riscos

- **Risco de legitimidade:** o IFPE é o controlador, mas o aviso é aprovado pelo responsável do projeto, sem manifestação da Controladoria. Mitigação: o aviso e a página declaram essa condição, o canal oficial do IFPE segue indicado e, se a Controladoria se manifestar, o aviso e o procedimento ganham nova versão. A aprovação não atesta conformidade jurídica (fora de escopo: parecer jurídico).
- Mudar a allowlist do nginx afeta a política de segurança do navegador; os testes de contrato existentes cobrem isso.
- A wiki é editada à mão em repositório separado (`lab-solos.wiki`), fora do fluxo de PR do código.

## Suposições

- O IFPE é o controlador e o canal da Controladoria aceita solicitações sobre o LabOn, conforme a página de Proteção de Dados do IFPE. A Controladoria não revisou o aviso nem confirmou esse fluxo para o LabOn; o aviso informa isso.
- Prazos de resposta: a LGPD (Art. 19) prevê confirmação e acesso em formato simplificado imediatamente, ou declaração completa em até 15 dias do requerimento; para os demais direitos, o Art. 18, §5º, remete os prazos a regulamento, ainda sem prazo geral fixado. Como o IFPE é órgão público, o Art. 23, §3º, determina que prazos e procedimentos observem a legislação específica (Habeas Data, Lei 9.784/1999 e Lei de Acesso à Informação, usada pelo Fala.BR), que pode prevalecer sobre os 15 dias do Art. 19. O procedimento define um prazo por tipo de pedido (correção em 15 dias; exclusão e anonimização em 30 dias), adotado pelo responsável do projeto na aprovação e sujeito a ajuste se a Controladoria se manifestar.
- Os prazos de retenção atuais no código (auditoria 365 dias, diagnóstico 30 dias, logs 10 MB × 3) serão aceitos como critérios iniciais e revistos pelo controlador.

## Perguntas abertas

- Nenhuma. Decisão de 2026-12-13: o aprovador é o responsável pelo projeto LabOn, e não há aprovação da Controladoria do IFPE.

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Agrupamento | PRD próprio para privacidade | Confirmado (3 PRDs) | Bloqueio institucional isolado das outras frentes |
| Controlador e canal | IFPE + canal da Controladoria | Confirmado | Aviso usa o canal oficial; publicação depende de aprovação registrada |
| Aprovador do aviso | Controladoria do IFPE | Alterado em 2026-12-13: responsável pelo projeto LabOn, com ressalva de que a Controladoria não se manifestou | Aviso e página declaram a condição; T002 passa a registrar a aprovação do responsável |
| Local do aviso | Rota pública `/privacidade` no app | Confirmado | Exige rota, allowlist no nginx e testes; a wiki aponta para ela |
| Alcance do fluxo | Até tasks e análise, sem execução | Confirmado | Nenhum código alterado neste ciclo |
