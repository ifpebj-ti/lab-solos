# Procedimento para pedidos de titulares de dados (LabOn)

- Versão: 1.0.0
- Status: adotado pelo responsável do projeto LabOn (T002), sem manifestação da Controladoria do IFPE
- Data da versão: 2026-12-13
- Relacionado: [Aviso de Privacidade](aviso.md)

> Os prazos e as responsabilidades abaixo foram definidos e adotados pelo responsável do projeto LabOn. A Controladoria do IFPE ainda não se manifestou sobre eles. Se ela definir outros prazos ou outro fluxo, valem os dela.

## 1. Para que serve

Explica como o IFPE e a equipe do LabOn tratam um pedido de pessoa que usa o sistema (o "titular") sobre os próprios dados pessoais, conforme o Art. 18 da LGPD.

## 2. Quem faz o quê

| Papel | Quem | O que faz |
|---|---|---|
| Titular | Pessoa dona dos dados | Envia o pedido. |
| Controladoria | Atendimento do IFPE | Recebe, identifica, encaminha, responde e encerra. |
| Equipe LabOn | Administradores do sistema | Executa o pedido no sistema e devolve o resultado à Controladoria. |

**Suposição:** a Controladoria, canal oficial do IFPE, assume o contato com o titular, e a equipe do LabOn só age sobre o sistema. A Controladoria ainda não confirmou isso. Se um pedido chegar direto à equipe do LabOn, o responsável pelo projeto o trata nestas mesmas etapas e avisa a Controladoria.

## 3. Etapas

| # | Etapa | Responsável | O que fazer |
|---|---|---|---|
| 1 | Recebimento | Controladoria | Receber o pedido por `controladoria@reitoria.ifpe.edu.br` ou pelo Fala.BR, com assunto "Dados Pessoais – LGPD". Abrir um registro (seção 6) e anotar a data de entrada. |
| 2 | Identificação proporcional | Controladoria | Conferir se o pedido veio do e-mail da conta, sem pedir documento. Pedir mais comprovação só se houver dúvida real, ou se o pedido for de exclusão ou de acesso a dados sensíveis. Nunca pedir senha. |
| 3 | Encaminhamento | Controladoria | Enviar à equipe do LabOn só o necessário: e-mail da conta, tipo de pedido e o que corrigir, se for o caso. Sem anexos desnecessários. |
| 4 | Execução | Equipe LabOn | Fazer o que o pedido exige (seção 4) e devolver o resultado à Controladoria. |
| 5 | Resposta | Controladoria | Responder ao titular no prazo da seção 5, pelo mesmo canal em que o pedido chegou. |
| 6 | Encerramento | Controladoria | Marcar o pedido como concluído, anotar a data e o resultado, e guardar o registro conforme a seção 6. |

```mermaid
flowchart LR
  A[1. Recebimento<br/>Controladoria] --> B[2. Identificação<br/>Controladoria]
  B --> C[3. Encaminhamento<br/>Controladoria]
  C --> D[4. Execução<br/>Equipe LabOn]
  D --> E[5. Resposta<br/>Controladoria]
  E --> F[6. Encerramento<br/>Controladoria]
```

## 4. Como a equipe executa cada tipo de pedido

O que o sistema permite hoje (consulta pontual ao código do backend, `UsuariosController`):

| Pedido | O que o sistema permite | Cuidado |
|---|---|---|
| Confirmação e acesso | Um administrador consulta os dados da conta (`GET /api/Usuarios/{id}`) e os empréstimos e notificações ligados a ela. Não há exportação automática. | A equipe monta o texto à mão. Não incluir dados de outras pessoas. |
| Correção | A própria pessoa altera nome, e-mail e telefone no perfil (`PATCH /api/Usuarios/{id}`). Se ela não puder, o administrador altera. | Troca de e-mail segue as regras de segurança e gera aviso ao endereço antigo. |
| Exclusão | Um administrador pode remover a conta (`DELETE /api/Usuarios/{id}`). O sistema bloqueia a remoção que deixe o sistema sem administrador. | **Suposição:** o efeito sobre empréstimos e auditoria ligados à conta não foi verificado. Registros que a lei manda guardar (auditoria de 365 dias) podem ficar. |
| Anonimização | **Suposição:** não foi encontrada função própria de anonimização. Precisa ser decidida pela equipe e pela Controladoria antes de oferecer. | Até lá, responder que o pedido está em análise. |

Portabilidade e revogação de consentimento: encaminhar à Controladoria, que decide caso a caso. Não há rotina própria no sistema.

## 5. Prazos de resposta

Contados em dias corridos a partir da data de recebimento (etapa 1).

| Tipo de pedido | Prazo | Base |
|---|---|---|
| Confirmação de que há tratamento | Imediato, em formato simplificado, ou declaração completa em até 15 dias | LGPD, Art. 19, I e II |
| Acesso aos dados | Imediato, em formato simplificado, ou declaração completa em até 15 dias | LGPD, Art. 19, I e II |
| Correção | 15 dias (definido pelo responsável do projeto) | Art. 18, §5º, remete os prazos a regulamento. Ainda não há prazo geral fixado. Foi adotado o mesmo prazo do Art. 19, II, por ser o único que a lei fixa para atender o titular, e por ser uma providência simples no sistema. |
| Exclusão e anonimização | 30 dias (definido pelo responsável do projeto) | Mesma razão: prazo não fixado em regulamento. Prazo maior por exigir checar o efeito sobre empréstimos e auditoria (seção 4). |

Observações:

- O IFPE é órgão público. Pelo Art. 23, §3º da LGPD, devem ser observadas também as leis específicas (Habeas Data, Lei 9.507/1997; Lei 9.784/1999 e Lei de Acesso à Informação). Elas podem prevalecer sobre os prazos acima.
- Se o prazo não puder ser cumprido, a Controladoria avisa o titular e informa o motivo antes de vencer.
- Revisão de 2026-12-13 (T002): os prazos de acesso conferem com o Art. 19, I e II, da LGPD (Lei 13.709/2018), e a remissão aos prazos específicos do poder público confere com o Art. 23, §3º, ambos no texto compilado do Planalto. O Art. 18, §4º, obriga a responder ao titular com as razões quando a providência não puder ser imediata. Os prazos de correção e de exclusão/anonimização são escolha do projeto, sem exigência legal específica. A Controladoria pode ajustá-los quando se manifestar.
- Fala.BR: o endereço `https://falabr.cgu.gov.br/` responde com redirecionamento permanente para a página inicial da Plataforma Integrada de Ouvidoria e Acesso à Informação, e a página de Proteção de Dados do IFPE pede o assunto "Dados Pessoais – LGPD". Conferido em 2026-12-13; o endereço foi mantido.

## 6. Registro e acesso restrito

- O registro dos pedidos fica **fora do sistema LabOn**, em planilha ou protocolo da Controladoria.
- Só a Controladoria e a equipe do LabOn designada têm acesso.
- Campos sugeridos: protocolo, data de entrada, tipo, etapa atual, responsável, data de resposta, resultado e data de encerramento.
- Não gravar no registro senhas, documentos nem cópia dos dados entregues. Anotar só o que foi feito.
- **Suposição:** o tempo de guarda do registro será definido pela Controladoria.

## 7. Cuidados para não expor dados

- Responder só ao e-mail da conta.
- Não pedir nem aceitar senha.
- Não enviar dados do titular por canal que não seja o oficial.
- Em testes e treinos, usar apenas dados fictícios (e-mails `@exemplo.invalid`).

## 8. Ensaio

O ensaio com um pedido de acesso e um de correção, com dados fictícios, está em `.codex/docs/specs/privacidade-e-lgpd/evidencias/T005.md`.
