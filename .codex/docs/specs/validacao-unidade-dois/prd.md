# PRD: Evidências e operação da Unidade 2

- Status: planejado
- Responsável: não definido
- Atualizado em: 2026-11-30
- Validação de descoberta: dispensada-pelo-usuário (instrução expressa de decidir sem perguntas)
- Issues: #521, #524, #525, #526, #527

## Contexto e problema
As evidências estão dispersas; a versão do manual e a operação precisam de conferência. O cadastro menciona política de privacidade sem acesso identificado. A avaliação precisa navegar de critérios a resultados verificáveis.

## Objetivo e métricas de sucesso
Rastrear seis fluxos, onze jornadas e itens da checklist, com versão e resultados explícitos; comprovar operação e publicar aviso institucional aprovado. Contar resultados e pendências, sem declarar sucesso por ausência de evidência.

## Usuários e jornadas
Avaliador percorre índice e demos; operador ensaia procedimentos; usuários consultam manual e aviso; responsável institucional aprova informações de tratamento.

## Escopo
Inclui issues enumeradas e validações sanitizadas. Exclui inventar aprovação institucional, realização de sessões humanas ou promover alterações de produção sem ensaio adequado.

## Requisitos funcionais
- RF-001 (#521): rastrear seis fluxos de seus requisitos a testes, pipeline e demos integradas, e registrar review da semana de 25/11 ou lacuna e recuperação.
- RF-002 (#524): apresentar aviso público aprovado sobre tratamento, retenção, responsáveis e canal; descrever atendimento protegido.
- RF-003 (#525): revisar onze jornadas e três perfis contra versão identificada, sincronizar Wiki e registrar sessões humanas ou dispensa aplicável.
- RF-004 (#526): oferecer roteiro reproduzível e evidenciar ensaio, versão, serviços, health, logs e ferramenta de gerenciamento.
- RF-005 (#527): fornecer índice datado da checklist, acesso do avaliador e estado de bugs e vulnerabilidades críticas com CI da versão.

## Requisitos não funcionais
- RNF-001: evidências e exemplos devem usar dados sintéticos e omitir segredos e dados pessoais.
- RNF-002: aviso deve ser público, acessível por teclado e independente de autenticação.
- RNF-003: registrar versão, data, fonte e limitações; não transformar pendência em aceite.

## Critérios de aceitação

### CA-001 — Rastreabilidade dos fluxos (RF-001, RNF-003)

- Dado cada fluxo principal
- Quando o avaliador percorrer a matriz
- Então encontra requisito, resultado, issue, PR, teste, pipeline e demo integrada identificada; review ausente é sinalizada com recuperação datada.

### CA-002 — Aviso acessível (RF-002, RNF-001, RNF-002)

- Dado acesso anônimo ao cadastro
- Quando navegar por teclado ao aviso aprovado
- Então abre conteúdo com categorias, finalidades, retenção, responsável e canal; o procedimento protege solicitações.

### CA-003 — Revisão do manual (RF-003, RNF-001, RNF-003)

- Dado o produto versionado
- Quando as onze jornadas forem revisadas
- Então o resultado por jornada, a sincronização da Wiki e as sessões ou dispensa aplicável são registrados com dados sintéticos.

### CA-004 — Ensaio de operação (RF-004, RNF-001, RNF-003)

- Dado um ambiente preparado
- Quando o operador executar o roteiro
- Então registra versão, serviços, health, demo e acesso sanitizado aos logs e gerenciamento.

### CA-005 — Checklist avaliável (RF-005, RNF-003)

- Dado o perfil de avaliação
- Quando percorrer o índice
- Então encontra cada critério, evidência ou pendência, resultado de acesso e estado datado de problemas críticos e CI.

## Estratégia de validação
Validadores documentais e checagens de links; testes de comportamento do link público por teclado; ensaios integrados com dados sintéticos e comprovação humana quando exigida.

## Dependências e riscos
Revisão institucional de privacidade e canal oficial não podem ser inferidos. Acesso de avaliador, demonstração integrada e sessões humanas dependem de ambiente e perfis reais. A aplicação da dispensa anterior à Unidade 2 não está comprovada.

## Suposições
A autorização ampla do usuário cobre decisões técnicas e dispensa descoberta interativa, mas não substitui confirmação factual de terceiro nem evidências de execução.

## Perguntas abertas
Qual canal e responsável institucional estão aprovados? Qual critério de painel e dispensa de autonomia se aplica? Até encontrar fonte autoritativa, registrar bloqueio e não afirmar aprovação.

## Decisões da validação de descoberta
| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Descoberta interativa | Perguntar decisões | Dispensada pelo usuário | Registrar hipóteses e lacunas verificáveis |
