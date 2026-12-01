# PRD: Preparação e retomada de releases

- Status: pronto para planejamento
- Responsável: não definido
- Atualizado em: 2026-11-30
- Validação de descoberta: dispensada pelo usuário, que autorizou decisões e pediu que não fossem feitas perguntas.
- Origem: [issue #523](https://github.com/ifpebj-ti/lab-solos/issues/523)

## Contexto e problema

A release 2.8.1 e sua tag estão publicadas, mas a execução [46497768142](https://github.com/ifpebj-ti/lab-solos/actions/runs/46497768142) falhou na finalização e sua retomada não encontrou a intenção esperada. Preparar manualmente a seção versionada pode provocar divergências e deixa a recuperação sem comprovação.

## Objetivo e métricas de sucesso

Comprovar uma publicação completa em que changelog, tag, release e imagens pertençam à mesma revisão e demonstrar uma retomada após falha sem duplicação ou regravação de tags. Sucesso exige evidência de uma execução de publicação e de uma retomada controlada, além dos testes de contrato verdes. Não se presume uma execução bem-sucedida antes de observá-la.

## Usuários e jornadas

A pessoa responsável pela release prepara conteúdo revisável, executa a publicação e consulta seu resultado; em falha, consulta a causa e retoma somente com identidade e evidências consistentes.

## Escopo

### Incluído

Diagnóstico das duas tentativas, preparação automatizada e revisável da seção de changelog, retomada segura, testes e instruções operacionais. Comprovação de identidade entre os canais e registro das evidências.

### Fora de escopo

Reescrever histórico, movimentar tags existentes, reconstruir releases históricas ou mudar as regras de versionamento. Criar conteúdo de negócio ou declarar revisão humana sem que tenha ocorrido.

## Requisitos funcionais

### RF-001 — Preparar conteúdo

Preparar a seção da versão a partir do conteúdo não publicado, preservando texto e ligações para issues e PRs e permitindo revisão humana antes de integrar a revisão destinada à publicação.

### RF-002 — Publicar coerentemente

A publicação só pode concluir quando versão e revisão do changelog, tag, release e imagens forem verificáveis e coerentes.

### RF-003 — Retomar com segurança

Após interrupção, recuperar a intenção e provas correspondentes; reutilizar o que já estiver consistente e interromper diante de ausência, conflito ou identidade não verificável, sem regravar tags.

### RF-004 — Diagnóstico e operação

Registrar causas observáveis, passos de primeira execução e retomada, e evidências sanitizadas para que a pessoa operadora possa identificar e resolver falhas.

## Requisitos não funcionais

### RNF-001 — Integridade e autorização

Não publicar quando identidade, prova ou autorização necessárias não forem verificáveis; não divulgar segredos nos registros.

### RNF-002 — Reprodutibilidade

Os contratos relevantes devem ter testes automatizados executáveis antes do merge e documentação dos comandos e cenários.

## Critérios de aceitação

### CA-001 — Preparação revisável (RF-001)

- Dado conteúdo não publicado com referências a issues e PRs, quando a seção de uma versão válida é preparada, então o conteúdo e suas referências são preservados, a versão e data ficam identificadas e o resultado pode ser revisado antes da integração.

### CA-002 — Entrada inválida (RF-001, RNF-001)

- Dado conteúdo ausente, versão inválida ou seção conflitante, quando a preparação é solicitada, então ela falha com diagnóstico e sem sobrescrever conteúdo.

### CA-003 — Publicação rastreável (RF-002, RNF-001)

- Dada uma revisão aprovada e autorização válida, quando a publicação termina, então a evidência identifica versão, revisão, changelog, tag, release e imagens coerentes.

### CA-004 — Retomada idempotente (RF-003, RNF-001)

- Dada falha após publicação parcial, quando a execução é retomada com prova correspondente, então apenas operações faltantes e seguras são realizadas e nenhuma tag existente é regravada.

### CA-005 — Retomada insegura (RF-003, RNF-001)

- Dada prova ausente, conflitante, expirada ou autorização insuficiente, quando há tentativa de retomada, então ela termina com diagnóstico, sem publicação não verificável.

### CA-006 — Diagnóstico reproduzível (RF-004, RNF-002)

- Dadas as tentativas de 2.8.1 e os cenários controlados, quando a pessoa operadora consulta o registro, então encontra os resultados observados, suas limitações e instruções testáveis para primeira execução e retomada sem segredos.

### CA-007 — Proteção pré-merge (RNF-002)

- Dada uma alteração nos contratos de release, quando a CI de PR executa, então os testes de preparação e recuperação são executados e reportados.

## Estratégia de validação

Testes automatizados verificam entradas inválidas, preservação, conflitos, retomada parcial e repetida. Uma execução controlada em ambiente autorizado fornece identificadores, versão, SHA, digests e resultado de retomada. Evidência simulada é identificada como tal e não substitui a execução real.

## Dependências e riscos

GitHub Actions, permissões de publicação, GHCR e conteúdo revisado são necessários. Estados externos podem mudar entre observação e escrita; provas e verificações devem ser mantidas até o encerramento. Dados de produção não são necessários.

## Suposições

A seção “Não publicado” contém entradas preparadas por contribuidores e sua revisão ocorre no PR de preparação; a seção de versão deve fazer parte do commit efetivamente publicado. A release real de validação depende de uma versão apropriada e do fluxo de integração para main.

## Perguntas abertas

Nenhuma decisão de produto bloqueante. Disponibilidade de ambiente isolado e execução real devem ser verificadas; sua ausência bloqueia somente o aceite que exige evidência real.

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Consulta interativa | Registrar alternativas e hipóteses | Dispensada pelo usuário | Decisões práticas tomadas autonomamente, sem atribuir validação humana inexistente. |
| Conteúdo | Preparar em PR revisável antes do commit publicado | Autorização geral do usuário | Sem alterar o SHA após publicação ou simular revisão. |
