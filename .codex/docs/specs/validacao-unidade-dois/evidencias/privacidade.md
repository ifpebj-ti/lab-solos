# Investigação de privacidade — issue #524, T002

- Data: 2026-11-30.
- Revisão investigada do produto: `264a9354ec4dd97e450778ac02f1f1c107cdebe2`.
- Wiki remota consultada em clone de leitura: `045e012b642dd05102551a67274029eeefd7fb29`.
- Resultado: **bloqueada para publicação e aceite**. Este é um inventário técnico preliminar, não um aviso aprovado nem confirmação da configuração efetiva de produção.

## Verificação inicial

A seção 4 de `frontend/src/pages/CreateAccount.tsx` menciona literalmente `[Política de Privacidade]`, em texto comum; não há âncora ou componente `Link` na seção. `frontend/src/routes.tsx` não apresenta rota explícita de privacidade. A referência, portanto, não oferece o percurso por teclado até um aviso. A busca local inicial em README, docs, especificações, código e páginas Markdown da Wiki não encontrou canal institucional ou aviso para o aplicativo. Em pesquisa posterior, a página oficial [Proteção de Dados (LGPD) do IFPE](https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/), consultada em 2026-11-30 e indicada como atualizada em 04/12/2025, identificou os canais institucionais controladoria@reitoria.ifpe.edu.br e Fala.BR com o assunto “Dados Pessoais – LGPD”. Essa fonte comprova o canal geral de titulares para tratamento no IFPE, mas não confirma que o LabOn esteja sob controle do IFPE, que esse canal tenha sido aprovado para esta aplicação, ou que a pessoa desenvolvedora possa aprovar o aviso do controlador.

O cadastro menciona um endereço de pessoa discente para notificação de incidentes; essa indicação não comprova que a caixa seja o canal institucional de titulares ou que continue válida. Não o reutilizar para esse fim sem comprovação. A autorização geral para decisões de implementação não representa aprovação institucional de fatos ou de uma política.

## Inventário técnico preliminar

As categorias abaixo descrevem campos e mecanismos identificados no código; a existência de campo no modelo não comprova preenchimento, uso, permanência ou configuração real em produção. Não contém dados de pessoas.

| Categoria e finalidade observável | Fontes da revisão | Retenção e descarte identificados / lacuna |
|---|---|---|
| Cadastro e conta: nome, e-mail, telefone opcional, papel, situação, vínculo de responsável; para acadêmicos, instituição, cidade e curso. Usados nos fluxos de conta e vínculo. | `backend/LabSolos-Server-DotNet8/Models/Usuario.cs`, `Models/Academico.cs`, `DTOs/Usuarios/AddUsuarioDTO.cs`, `Models/Dependente.cs` | Não foi encontrada neste levantamento regra geral aprovada de retenção ou descarte de conta, vínculos e registros de negócio. Confirmar com responsável e examinar backups e legados. |
| Credenciais e sessão: hash de senha, estado de recuperação e identificadores de sessão com hash; autenticar, limitar acesso e recuperar conta. | `Models/Usuario.cs`, `Models/SessaoAutenticacao.cs`, `Services/Security/SessaoService.cs`, `Models/PasswordRecoveryJob.cs` | Serviço prevê sessão limitada por 60 minutos de inatividade e oito horas de duração absoluta e remoção de sessões expiradas; isso não determina sozinho a retenção de contas, logs, backups ou recuperação. Fila de recuperação possui prazo e payload cifrado; prazo efetivo, limpeza e backups ainda requerem conferência. |
| Empréstimos e devoluções: referências a solicitante e aprovador, datas, estado e itens vinculados; suportam controle operacional dos empréstimos. | `Models/Emprestimo.cs`, `Models/EmprestimoProduto.cs` | Não foi identificada política completa de retenção e exclusão para estes registros, inclusive obrigações e cópias. |
| Notificações: destinatários, estado de leitura, texto e referência a objetos; permitem comunicar eventos do sistema. | `Models/Notificacao.cs`, `Models/NotificacaoLeitura.cs` | O modelo dispõe de exclusão lógica, o que não implica eliminação física; retenção e descarte completo não foram confirmados. |
| Troca de e-mail: referência protegida, carga de entrega cifrada e estado de tentativas; comunicam a alteração e limitam reutilização do endereço. | `Models/EmailChangeNoticeJob.cs`, `Services/Security/EmailAddressReservationService.cs`, `Services/Security/EmailChangeNoticeService.cs` | O código define carência de sete dias e `RetainUntil` de 30 dias para avisos de troca; verificar limpeza operacional, armazenamento e backups antes de prometer prazo definitivo no aviso. |
| Auditoria e diagnóstico: evento, momento, resultado, referência de ator/recurso, correlação e endereço IP; sustentam rastreabilidade e diagnóstico. Os modelos também contêm campos legados opcionais, cujo preenchimento real precisa ser auditado. | `Models/LogAuditoria.cs`, `Services/AuditoriaEventCatalog.cs`, `Services/AuditoriaService.cs`, `Middlewares/AuditoriaMiddleware.cs`, `.codex/docs/specs/notificacoes-e-auditoria/techspec.md` | O catálogo atribui 365 dias à trilha obrigatória e 30 dias ao diagnóstico. O serviço expurga expirados e o middleware invoca a rotina periodicamente; operação, eventuais falhas, legados e retenção de backups não foram verificadas. A política técnica prevê excluir senhas, tokens e corpos completos; verificar todas as fontes de log, inclusive legadas. |
| Logs da infraestrutura: registros dos serviços podem conter metadados operacionais e dados que dependem da configuração e de bibliotecas. | `docker-compose-prod.yml`, `infra/oci/README.md` | Compose configura rotação local por tamanho (`10m`, três arquivos); isso não determina prazo em dias nem prova política para destinos externos ou backups. Sem acesso à VM, conteúdo e configuração efetivos não foram inspecionados. |

Os perfis e limites de autorização estão documentados em `.codex/docs/specs/protecao-acesso-autenticacao/operacao.md`; essas restrições são informação técnica, não substituem definição institucional de controlador, responsável pelo atendimento, bases ou finalidades aprovadas.

## Lacunas que impedem o aceite

1. Confirmar se o LabOn opera sob o controlador IFPE e se o canal geral oficial publicado pelo IFPE se aplica ao serviço; obter validação do responsável pelo tratamento para uso no aviso. A fonte institucional geral já foi localizada; sua aplicabilidade ao aplicativo permanece sem confirmação.
2. Completar inventário e confirmar finalidades, compartilhamentos, retenção e descarte para contas, empréstimos, notificações, logs, legados, backups e terceiros; verificar implantação real. Prazos técnicos acima não são garantias operacionais nem política geral.
3. Revisar e obter aprovação efetiva do aviso e do procedimento pelo responsável institucional, com data, versão e registro verificável. A aprovação genérica das decisões técnicas não constitui esse registro.
4. Após aprovação, implementar página pública e ligação sem exigência de login, com teste automatizado de acesso anônimo e navegação por teclado; validar lint, compilação e testes. Enquanto não houver conteúdo e canal aprovados, não publicar uma política que afirme fatos não verificados.
5. Definir procedimento de recebimento, identificação adequada, encaminhamento, acompanhamento e encerramento com acesso restrito e minimização; ensaiar com cenário fictício sem expor solicitação real. Não assumir prazo de resposta, atribuição nominal ou exclusão automática.

## Evidência de validação

- A verificação estática inicial encontrou o texto da política, nenhuma âncora na seção, nenhuma rota explícita com `privacy` ou `privacidade` e ausência deste relatório. Não houve mudança de comportamento; RED/GREEN de interface não se aplica ainda.
- O workflow `.github/workflows/container-ci.yml` é acionado em PRs para `develop` e possui job de qualidade frontend. Como não houve mudança frontend, os comandos de teste, lint e build da tarefa não demonstrariam a existência ou aprovação do aviso; ficam para a implementação posterior.
- Issue #524 atribuída a `nathannmvr` e item do Project #41 confirmado em `In Progress`; permanece aberta, pois os critérios ainda não foram satisfeitos.
- Não foram acessados dados reais, segredos ou solicitações de titulares nesta investigação.

## Retomada — 2026-12-01

A rechecagem em fontes oficiais do IFPE confirmou que a página institucional de Proteção de Dados identifica a pessoa que exerce atualmente a função de Encarregada e publica dois canais gerais de atendimento a titulares: `controladoria@reitoria.ifpe.edu.br` e a plataforma Fala.BR com o assunto “Dados Pessoais – LGPD”. A página de legislação interna do IFPE também lista a Resolução CONSUP/IFPE nº 124/2022 e disponibiliza links para o Termo de Uso e o Aviso de Privacidade da instituição. Fontes: [Proteção de Dados (LGPD) — IFPE](https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/) e [Legislação Interna — IFPE](https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/legislacao-interna/).

Essas fontes descrevem o tratamento no IFPE em geral; não comprovam que o LabOn esteja sob responsabilidade do IFPE, que o aviso institucional cubra este aplicativo ou que o canal tenha sido aprovado para solicitações relativas ao LabOn. A lei vigente também não determina por si só os fatos operacionais, finalidades específicas ou prazos deste sistema; fonte oficial: [Lei nº 13.709/2018 — Planalto](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709compilado.htm).

A conferência do código nesta retomada confirmou que `frontend/src/pages/CreateAccount.tsx` ainda apresenta “Política de Privacidade” como texto sem link, `frontend/src/routes.tsx` não define rota de privacidade e não há `frontend/src/pages/Privacy.tsx` nem `docs/privacidade/`. Nenhum arquivo de produção foi alterado: publicar um aviso com controlador, finalidades, retenção ou canal não verificados poderia induzir titulares a erro.

A aprovação geral do usuário para decisões de implementação e para não fazer perguntas não substitui a aprovação factual do responsável institucional que a issue #524 exige. Portanto, a implementação do aviso, o procedimento de atendimento e o aceite da issue permanecem bloqueados até confirmação institucional verificável do controlador aplicável, do inventário/finalidades e retenção efetivas, do canal e do texto aprovado. Depois disso, a página pública e seu link poderão ser implementados com teste anônimo e navegação por teclado.

A issue #524 permanece aberta, atribuída a `nathannmvr` e `In Progress` no Project #41. Nenhum dado pessoal, solicitação real ou segredo foi consultado nesta investigação.
## T006 — 2026-12-02: minuta interna rastreável (#524)

### Estado e fontes

- Issue #524 confirmada aberta, atribuída a `nathannmvr` e `In Progress` no Project #41 antes desta execução. Nenhum campo da issue/Project foi alterado.
- Reconsulta da fonte oficial [Proteção de Dados (LGPD) — IFPE](https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/) em 02/12/2026. A página, indicada como atualizada em 04/12/2025, informa Maria Dayana Lopes de Oliveira como titular da Controladoria e Encarregada, designada pela Portaria IFPE nº 1.440 de 27/11/2025; publica `controladoria@reitoria.ifpe.edu.br` e Fala.BR, assunto “Dados Pessoais – LGPD”, para contatos relativos ao tratamento de dados no IFPE.
- O fato institucional acima não comprova que o IFPE controle o LabOn nem que a Encarregada/canais sejam o canal aprovado para o aplicativo. Não foi consultado VM, banco, log ou dado real nesta tarefa; não houve contato com a instituição.
- O inventário técnico base continua sendo o descrito nesta evidência: campos e mecanismos inferidos da revisão do código não provam coleta, preenchimento, configuração ou retenção efetiva em produção. A minuta vincula cada categoria a finalidades apenas técnicas e marca a validação institucional pendente. Prazos localizados: sessão 60 min de inatividade/8 h absoluta (`SessaoService`); auditoria 365 dias e diagnóstico 30 dias (`AuditoriaEventCatalog`, com expurgo implementado em serviço/middleware); troca de e-mail com carência de 7 dias e `RetainUntil` de 30 dias (`EmailAddressReservationService`). Não são compromissos operacionais ou política geral.

### RED documental

Antes da minuta, `Test-Path docs/privacidade/aviso-rascunho.md` retornou `False`. A checagem do inventário anterior confirmou como pendentes: controlador/aplicabilidade do IFPE, retenção efetiva, aprovação institucional. Sem essas fontes/aprovações, os requisitos de aviso público não poderiam ser satisfeitos; por isso não foi implementada nem publicada interface.

### GREEN documental

Criada [minuta interna de aviso](../../../../../docs/privacidade/aviso-rascunho.md) com categorias e usos observáveis, citação direta à fonte oficial atual, distinção explícita entre regra de código e retenção efetiva, e marcadores `[PENDENTE]` para fatos sem fonte ou aprovação. A primeira seção proíbe publicação, vínculo ao cadastro ou apresentação como aprovada. Nenhum componente, rota, API, banco, produção, Wiki ou issue foi alterado.

### Pendências objetivas para concluir #524

1. Confirmação institucional documentada de qual entidade controla o LabOn, da unidade responsável e de quem tem autoridade para aprovar o aviso; confirmar especificamente se a governança/canal geral do IFPE se aplica ao produto.
2. Validação do inventário real de campos e fluxos, necessidade/finalidade por categoria, dados eventualmente sensíveis ou de menores e bases legais, por responsável institucional.
3. Relação aprovada de operadores/terceiros, hospedagem, envio de e-mail, monitoramento, suporte, destinatários, localização e eventuais transferências.
4. Prazos e critérios aprovados por categoria, incluindo contas, empréstimos, notificações, filas de recuperação/troca de e-mail, auditoria, logs, legados, backups e comprovante de expurgo/eliminação aplicável na operação real.
5. Canal e procedimento aprovados para direitos e incidentes: equipe receptora, identificação proporcional, acesso restrito, encaminhamento, acompanhamento e prazos institucionais. A Encarregada e canais gerais do IFPE não devem ser apresentados como canal do LabOn sem confirmação.
6. Aprovação formal rastreável do conteúdo final (responsável autorizado, versão e data). Depois da aprovação, implementar página pública e link no cadastro sem login; executar validação automatizada de acesso anônimo e navegação por teclado, além dos testes disponíveis, lint e build frontend.

### Validações desta execução

- RED/GREEN documental: confirmado acima; a minuta contém fonte primária, marcação de rascunho interno e pendências explícitas.
- `git diff --check -- .codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md docs/privacidade/aviso-rascunho.md`: passou.
- Testes/lint/build frontend não executados: a condição de aprovação para alteração de UI permanece ausente; nenhum arquivo de produção foi alterado. O workflow de testes da interface fica para a etapa de publicação após aprovação.
- Nenhum dado pessoal, segredo, solicitação real, VM ou serviço de rede foi acessado.
