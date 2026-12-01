# PRD: Cobertura crítica e acessibilidade

- Status: planejado
- Responsável: não definido
- Atualizado em: 2026-11-30
- Validação de descoberta: dispensada-pelo-usuário, que aprovou decisões e pediu para não receber perguntas.
- Fontes: [issue #518](https://github.com/ifpebj-ti/lab-solos/issues/518), [issue #522](https://github.com/ifpebj-ti/lab-solos/issues/522).

## Contexto e problema

Os percentuais agregados de branches não demonstram o exercício dos fluxos críticos. Achados históricos Axe de contraste e nome acessível também não reprovam a suíte de design atual. Isso prejudica a avaliação de qualidade e a utilização das jornadas por pessoas com deficiência.

## Objetivo e métricas de sucesso

Documentar e medir os componentes das seis jornadas principais, com pelo menos 90% de branches cobertos no recorte crítico de cada módulo, e demonstrar a situação dos achados históricos de acessibilidade nas jornadas avaliadas. Publicar contagens, origem da execução e resultados por componente; relatar separadamente o gate agregado já existente.

## Usuários e jornadas

Equipe e avaliadores precisam acompanhar resultados reproduzíveis; pessoas nos perfis Administrador, Mentor e Mentorado utilizam acesso e cadastro, empréstimo e devolução, materiais e estoque, consulta e acompanhamento, equipe e turma, e conta e credenciais.

## Escopo

### Incluído

Inventariar arquivos de produção e testes relevantes aos seis fluxos, medir linha de base e resultado final, ampliar testes de comportamento, automatizar a detecção de regressões de contraste e nome acessível e documentar execução assistiva em móvel e desktop.

### Fora de escopo

Garantir acessibilidade universal ou 90% em todo o repositório; substituir testes assistivos por verificação automatizada; alterar políticas de acesso ou dados de produção.

## Requisitos funcionais

### RF-001 — Inventário rastreável

Cada fluxo deve ligar componentes de frontend e backend, arquivos, testes e justificativa de inclusão ao relatório.

### RF-002 — Medição verificável

Apresentar cobertura de branches e contagens por componente e módulo, com identidade da execução e linha de base, sem misturar o indicador com o gate agregado.

### RF-003 — Tratamento dos achados históricos

Reproduzir os diagnósticos históricos de contraste e nome, registrar resultados, corrigir os problemas confirmados e detectar regressões automaticamente.

### RF-004 — Navegação assistiva

Registrar telas, perfis, larguras, ordem de foco, diálogos e navegação por teclado e leitor de tela, distinguindo execução real de lacunas.

## Requisitos não funcionais

### RNF-001 — Meta e integridade

O recorte crítico de cada módulo deve alcançar 90% de branches, calculados pelas contagens exatas; medição ausente, vazia ou sem identidade não comprova a meta.

### RNF-002 — Segurança e transparência

As evidências usam dados sintéticos e registram achados pendentes e sua gravidade, sem afirmar que passaram verificações não executadas.

## Critérios de aceitação

### CA-001 — Inventário (RF-001)

- Dado um dos seis fluxos, quando o avaliador consultar o inventário, então encontrará componentes, arquivos, testes e justificativas para ambos os módulos ou uma ausência justificada.

### CA-002 — Relatório (RF-002, RNF-001)

- Dado um relatório de execução completa identificado por revisão e execução, quando consultar os componentes críticos, então verá branches cobertos e totais, resultado por componente e módulo, linha de base e resultado mínimo de 90% por módulo, além do gate agregado separado.

### CA-003 — Medição incompleta (RF-002, RNF-001)

- Dado que falta uma medição, contagem válida ou identidade, quando o relatório for avaliado, então a meta não será declarada comprovada.

### CA-004 — Achados (RF-003, RNF-002)

- Dado cada achado histórico de contraste ou nome, quando a superfície e estado correspondentes forem auditados em móvel e desktop, então haverá resultado reproduzível e correção ou evidência de resolução anterior; a regressão dos casos corrigidos falhará automaticamente.

### CA-005 — Acesso assistivo e limitações (RF-004, RNF-002)

- Dado o relatório de jornadas, quando examinado, então identificará perfil, tela, tamanho, testes reais de teclado e leitor de tela, resultados e achados com gravidade; qualquer execução ausente aparecerá como pendente, não como aprovada.

## Estratégia de validação

Testes automatizados de medição cobrem arquivos faltantes, contagens inválidas e resultados abaixo do limite; testes de comportamento cobrem decisões, falhas e permissões. Auditorias Axe e regressões executam nos estados e tamanhos documentados. Leitor de tela e teclado requerem observação real, com evidências sanitizadas.

## Dependências e riscos

Dependência de navegador, ambiente de testes e leitor de tela funcional. Percentuais isolados não demonstram qualidade dos testes. Uma execução remota de CI e verificação humana não podem ser presumidas.

## Suposições

Os seis fluxos indicados na issue #521 são referência inicial; o inventário deve justificar arquivos de responsabilidade compartilhada e exclusões. Os 90% aplicam-se separadamente a cada módulo, com contagens agregadas dos arquivos críticos distintos; esta interpretação evita que um módulo compense o outro.

## Perguntas abertas

Nenhuma decisão de produto bloqueante identificada. A disponibilidade efetiva de leitor de tela e da CI será verificada durante a execução.

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Descoberta interativa | Perguntar antes da especificação | Dispensada pelo pedido explícito de não perguntar; decisões aprovadas | Registrar hipóteses e evidências verificáveis. |
| Métrica | Branches por módulo, sem compensação | Autonomia delegada | Os totais críticos são reportados separados do gate de 70%. |
