# Aviso de Privacidade do LabOn — minuta interna

> **Esta minuta foi substituída pelo texto consolidado em [`aviso.md`](aviso.md) (versão 1.0.0, aguardando aprovação). Use o arquivo novo.**
>
> **MINUTA INTERNA PARA REVISÃO. NÃO PUBLICAR, NÃO VINCULAR AO CADASTRO E NÃO APRESENTAR COMO APROVADA.**
>
> Revisada em 02/12/2026. Elaborada a partir de leitura estática do código e da fonte institucional citada abaixo. O controlador aplicável ao LabOn, a efetiva operação do sistema e a aprovação do conteúdo ainda não foram confirmados. Os itens entre colchetes são pendências, não fatos.

## 1. Responsável pelo tratamento

**[PENDENTE DE CONFIRMAÇÃO INSTITUCIONAL]** Identificar formalmente a pessoa jurídica que controla o LabOn, a unidade responsável pelo serviço e a pessoa ou equipe que responde por este tratamento. A existência de uma instância do sistema ou sua associação acadêmica, por si só, não confirma vínculo ou controle pelo IFPE. Não informar bases legais até validação pelo responsável institucional.

## 2. Dados e usos observáveis no código

Este inventário descreve campos e fluxos encontrados na revisão do código; não prova que todos os campos sejam coletados, preenchidos ou estejam ativos em produção. As finalidades abaixo são descrições técnicas provisórias e precisam de validação institucional.

| Categoria observada | Uso técnico aparente | Confirmação pendente |
|---|---|---|
| Conta e perfil: nome, e-mail, telefone opcional, data de ingresso, papel e situação da conta; vínculo de responsável e, para perfil acadêmico, instituição, cidade e curso. | Criar e administrar conta, autenticar, aplicar permissões e manter vínculos de perfil. | Campos efetivamente solicitados, necessidade, finalidade institucional e dados de menores, se aplicável. |
| Credenciais, sessões e recuperação: hash de senha, identificadores de sessão protegidos por hash e registros de recuperação com carga cifrada e prazo de expiração. | Autenticação, manutenção de sessão e recuperação de acesso. | Conteúdo e prazo de cada dado de recuperação, expurgo efetivo, backups e fornecedor de entrega. |
| Empréstimos: solicitante, eventual aprovador, datas, estado e itens relacionados. | Solicitar, avaliar, acompanhar e devolver materiais. | Período de guarda, obrigações aplicáveis, exclusão, anonimização e cópias. |
| Notificações: destinatário, mensagem, referência a objeto e estado/data de leitura. | Comunicar eventos e acompanhar leitura no produto. | Tipos de mensagem, dados nelas incluídos, retenção, exclusão física e acesso administrativo. |
| Troca de e-mail: endereço normalizado em referência protegida, payload de aviso cifrado, estado e prazos do fluxo. | Validar e comunicar alteração de endereço, além de evitar reutilização durante uma carência técnica. | Prazo e limpeza em operação, conteúdo efetivamente enviado, infraestrutura de e-mail e backups. |
| Auditoria, diagnóstico e segurança: ator/recurso, evento, horário, resultado, correlação e endereço IP; podem existir campos legados. | Rastrear ações administrativas e diagnosticar falhas e incidentes. | Eventos realmente habilitados, dados registrados por cada serviço, acesso, destinos de log, expurgo real, legados e backups. |
| Logs de infraestrutura. | Operar e diagnosticar os componentes. | Campos produzidos por cada componente, destinatários, terceiros, retenção e cópias externas. |

Fontes técnicas examinadas: `backend/LabSolos-Server-DotNet8/Models/Usuario.cs`, `Academico.cs`, `Dependente.cs`, `SessaoAutenticacao.cs`, `PasswordRecoveryJob.cs`, `Emprestimo.cs`, `EmprestimoProduto.cs`, `Notificacao.cs`, `NotificacaoLeitura.cs`, `EmailChangeNoticeJob.cs`, `LogAuditoria.cs`; `Services/Security/SessaoService.cs`, `Services/Security/EmailAddressReservationService.cs`, `Services/AuditoriaEventCatalog.cs`, `Services/AuditoriaService.cs` e `Middlewares/AuditoriaMiddleware.cs`.

## 3. Compartilhamento e operações por terceiros

**[PENDENTE DE INVENTÁRIO E APROVAÇÃO]** Confirmar hospedagem, operadores, provedores de e-mail, monitoramento, suporte, backups, destinatários internos, eventuais integrações, localização de dados e transferências internacionais. Esta minuta não afirma que haja ou não haja compartilhamento.

## 4. Retenção e descarte

Os períodos abaixo são regras técnicas localizadas no código, não prazos aprovados nem confirmação do que ocorre na produção:

- Sessões: inatividade máxima de 60 minutos e duração absoluta máxima de 8 horas; o serviço prevê remover sessões expiradas. Esses prazos não definem a guarda das contas, credenciais ou cópias de segurança.
- Auditoria e diagnóstico: catálogo técnico define 365 dias para eventos de trilha obrigatória e 30 dias para eventos de diagnóstico; há serviço de expurgo chamado periodicamente por middleware. Execução efetiva, falhas, registros legados e backups não foram confirmados.
- Troca de e-mail: código define carência de 7 dias e `RetainUntil` de 30 dias para avisos; o expurgo efetivo e os backups precisam ser verificados.
- Recuperação de conta, contas, empréstimos, notificações e outros registros: o código/modelos incluem prazos ou exclusão lógica em alguns fluxos, mas esta revisão não comprovou um prazo institucional completo nem eliminação efetiva de todos os dados e cópias.
- Compose de produção configura rotação de log por tamanho (`10m`, três arquivos); tamanho não equivale a prazo em dias nem cobre destinos externos.

**[PENDENTE]** O responsável pelo tratamento deve aprovar prazos por categoria e confirmar execução, exclusão/anonimização, retenção legal quando aplicável, backups, legados e todos os operadores antes que qualquer prazo seja comunicado como compromisso do LabOn.

## 5. Direitos e canal de atendimento

A página oficial de Proteção de Dados do IFPE informa que a Encarregada institucional é atualmente Maria Dayana Lopes de Oliveira, titular da Controladoria, designada pela Portaria IFPE nº 1.440, de 27/11/2025. A página lista `controladoria@reitoria.ifpe.edu.br` e Fala.BR, com o assunto “Dados Pessoais – LGPD”, como canais gerais para solicitações, dúvidas, reclamações e incidentes relacionados a dados pessoais no IFPE.

Fonte: [Proteção de Dados (LGPD) — IFPE](https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/) (consultada em 02/12/2026; a página informa atualização em 04/12/2025).

**Essa informação institucional geral não confirma que o IFPE seja controlador do LabOn nem que esses canais estejam aprovados para solicitações relativas a este aplicativo.** Não apresentar a Encarregada ou os canais como contato específico do LabOn até haver confirmação formal. **[PENDENTE]** Validar o canal, a equipe responsável, os meios de identificação proporcional, o fluxo restrito de encaminhamento e acompanhamento e eventuais prazos institucionais. Não assumir prazos legais ou compromissos de resposta nesta minuta.

## 6. Aprovação e condição de publicação

**[PENDENTE DE APROVAÇÃO FORMAL]** A unidade/controlador responsável deve confirmar os fatos e o texto, registrando aprovador autorizado, versão e data. Após isso, pode-se preparar a página pública e o link no cadastro, acessíveis sem login e por teclado, e validar acesso anônimo, testes disponíveis, lint e build. Até a confirmação, esta minuta permanece somente material interno de revisão e não deve ser publicada, incorporada à interface ou tratada como aviso oficial.
