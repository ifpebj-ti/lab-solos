# Aviso de Privacidade do LabOn

- Versão: 1.0.0
- Status: aguardando aprovação
- Data da versão: 2026-12-13
- Fonte institucional dos canais: [Proteção de Dados (LGPD) — IFPE](https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/), consultada em 02/12/2026.

> Este texto só pode ser publicado depois da aprovação institucional (seção 8). Sem versão aprovada, o aviso não é publicado.

## 1. Quem é o controlador

O Instituto Federal de Pernambuco (IFPE) é o controlador dos dados pessoais tratados no LabOn. Ele decide por que e como esses dados são usados.

A Controladoria do IFPE atende pedidos sobre dados pessoais. Use um destes canais:

- E-mail: `controladoria@reitoria.ifpe.edu.br`
- Fala.BR

Em ambos, escreva o assunto "Dados Pessoais – LGPD".

## 2. O que é o LabOn

O LabOn é um sistema para gerenciar o laboratório: contas, empréstimos de materiais e avisos aos usuários.

## 3. Dados, finalidades e categorias

| Categoria | Dados | Para que usamos |
|---|---|---|
| Conta e perfil | Nome, e-mail, telefone (opcional), data de ingresso, papel e situação da conta. Vínculo de responsável. Para perfil acadêmico: instituição, cidade e curso. | Criar e administrar a conta e aplicar permissões. |
| Credenciais, sessões e recuperação de acesso | Hash da senha, identificador de sessão protegido por hash, pedido de recuperação com conteúdo cifrado e prazo de validade. | Entrar no sistema, manter a sessão e recuperar o acesso. |
| Empréstimos | Quem pediu, quem aprovou, datas, estado e itens. | Pedir, aprovar, acompanhar e devolver materiais. |
| Notificações | Destinatário, mensagem, referência ao objeto e estado ou data de leitura. | Avisar sobre eventos e mostrar o que foi lido. |
| Troca de e-mail | Endereço em referência protegida, aviso cifrado, estado e prazos. | Avisar sobre a troca e impedir o reuso do endereço por um período curto. |
| Auditoria, diagnóstico e segurança | Autor e recurso, evento, horário, resultado, código de correlação e endereço IP. Podem existir campos antigos. | Rastrear ações administrativas e investigar falhas e incidentes. |
| Logs de infraestrutura | Registros técnicos dos serviços. Podem conter dados que dependem da configuração. | Operar e diagnosticar o sistema. |

## 4. Com quem compartilhamos

Operadores tratam dados em nome do IFPE e seguem suas instruções.

| Operador | O que faz com os dados |
|---|---|
| Oracle Cloud Infrastructure (OCI) | Hospeda a máquina virtual onde ficam o sistema e o banco de dados. |
| Serviço de e-mail (SMTP) | Entrega mensagens de recuperação de acesso e aviso de troca de e-mail. |

Outros fornecedores não tratam dados dos titulares. O GitHub (GHCR) só guarda as imagens de software. Não há venda de dados.

## 5. Por quanto tempo guardamos

Estes prazos são o critério inicial, tirado do código atual. O IFPE pode revê-los.

- Sessões: até 60 minutos sem uso e no máximo 8 horas. Sessões expiradas são removidas.
- Auditoria obrigatória: 365 dias.
- Diagnóstico: 30 dias.
- Troca de e-mail: carência de 7 dias. Avisos ficam até 30 dias.
- Logs de infraestrutura: rotação por tamanho (10 MB, 3 arquivos). Não há prazo em dias.
- Conta, empréstimos, notificações e recuperação de acesso: o código usa prazos ou exclusão lógica em alguns fluxos. Não há prazo geral aprovado. Suposição: o IFPE definirá esses prazos.

Descarte: dados vencidos são apagados ou anonimizados. Cópias de segurança podem guardar dados por mais tempo. Suposição: o tempo exato nas cópias ainda não foi verificado.

## 6. Seus direitos

Pela LGPD (Art. 18), você pode pedir:

- confirmação de que tratamos seus dados;
- acesso aos dados;
- correção de dados incompletos, errados ou desatualizados;
- anonimização, bloqueio ou eliminação de dados desnecessários ou excessivos;
- portabilidade;
- eliminação de dados tratados com seu consentimento;
- informação sobre com quem compartilhamos os dados;
- informação sobre a possibilidade de não dar consentimento e suas consequências;
- revogação do consentimento.

Alguns pedidos podem ter limites legais, como a guarda obrigatória de registros.

## 7. Como fazer um pedido

Envie o pedido pelo e-mail `controladoria@reitoria.ifpe.edu.br` ou pelo Fala.BR. Use o assunto "Dados Pessoais – LGPD". Para sua segurança, a Controladoria pode pedir que você comprove quem é. Não envie senhas.

Os prazos de resposta seguem a lei aplicável ao IFPE. Suposição: a Controladoria confirma esses prazos na aprovação.

## 8. Versão e aprovação

- Versão: 1.0.0
- Status: aguardando aprovação
- Data da versão: 2026-12-13
- Aprovador: **[PENDENTE]** nome e cargo da pessoa autorizada pelo IFPE
- Data da aprovação: a registrar na aprovação (T002)

O aviso só vale depois de preencher o aprovador e a data da aprovação e de trocar o status para "aprovado".
