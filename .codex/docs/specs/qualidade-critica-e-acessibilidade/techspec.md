# Especificação técnica: Cobertura crítica e acessibilidade

- Status: planejado
- PRD: `./prd.md`
- Atualizado em: 2026-11-30
- Validação de design: dispensada-pelo-usuário; decisões autorizadas sem perguntas.

## Resumo técnico e estado atual

Em `origin/develop` na revisão `264a935`, React/Vite usa Vitest/V8 e Playwright/Axe; .NET 8/xUnit está incluído em `backend/backend.sln`. `.github/workflows/container-ci.yml` executa em PR para develop, coleta frontend e backend e aplica 70% de branches separadamente. Esse estado substitui a linha de base antiga citada na skill. O frontend gera `json-summary` e HTML; backend gera Cobertura XML e HTML ReportGenerator. O helper `frontend/e2e/design-support.ts` anexa resultados Axe mas verifica apenas se violations é array. As evidências históricas estão em `frontend-responsivo/evidencias/T016.md` e `reformulacao-design/integracao/matriz-T029.md`.

## Arquitetura proposta, fluxos e componentes

Manter inventário versionado dos seis fluxos com caminhos de produção, testes e justificativas. Incluir código que toma decisões críticas e seus limites de autorização, não apenas arquivos escolhidos pelo percentual; componentes partilhados são contados uma vez por módulo. Usar relatório detalhado por arquivo do V8 e Cobertura/ReportGenerator do mesmo ciclo de testes para calcular soma de branches cobertos e totais distintos por módulo. Emitir por arquivo e fluxo sem somar fluxos para total quando compartilharem arquivos. Preservar regra e relatório do gate agregado de 70%.

Auditar superfícies históricas e fluxos principais em duas larguras, perfis apropriados e estados realistas; conservar anexos sanitizados. Criar testes de regressão que falhem em violações corrigidas, sem suprimir genericamente regras Axe para produzir verde. Corrigir componentes de UI e conferir navegação manual por teclado e leitor de tela.

## Contratos e APIs

Não há mudanças em API pública. O inventário deve ter módulo, caminho normalizado relativo ao repositório, fluxo(s), testes e justificativa; rejeitar duplicatas inconsistentes, arquivos inexistentes, cobertura ausente, zero denominador, contagens inválidas e misturas de execução. Relatório inclui revisão, execução/tentativa, origem dos arquivos e por módulo/arquivo branches cobertos/total e percentual; comparação usa inteiros (`covered * 100 >= total * 90`), sem arredondamento para aprovação. Assegurar correspondência inequívoca entre fonte e arquivo de cobertura; falhar fechado quando impossível.

## Dados e migrações

Sem migração nem acesso a dados reais. O inventário é versionado, relatórios de execução são artefatos da CI com retenção existente; não incluir dados pessoais, cookies ou segredos nos anexos.

## Segurança, privacidade e permissões

Executar auditorias com fixtures sintéticas e sem privilégios adicionais; manter as permissões de CI de leitura. Não copiar dados de produção ou capturas contendo credenciais.

## Falhas, observabilidade e operação

Ausência ou inconsistência do relatório falha a verificação e aponta arquivo e motivo. Registrar linha de base, data, ambiente, SHA, run ID e tentativa; discriminar falhas, testes ignorados e lacunas manuais. Não substituir o diagnóstico do gate agregado nem fabricar evidências.

## Compatibilidade, disponibilização e reversão

Relatório e gate críticos são aditivos ao fluxo existente. Reverter o commit aditivo restaura comportamento anterior; correções de UI devem preservar contratos e navegação. A proteção da branch depende de configuração remota e não pode ser deduzida da existência do workflow.

## Estratégia TDD e pirâmide de testes

### RED

Testes unitários do verificador com cobertura faltante, identidade divergente, zero branches, duplicação e limiares de fronteira devem falhar antes da implementação. Reproduzir falha Axe confirmada antes de corrigir. Para código já correto, criar testes de caracterização sem fabricar falha.

### GREEN

Implementar cálculo mínimo e correções comprovadas; ampliar testes de comportamento significativos em decisões, erros e permissões até atingir meta, sem exclusões oportunistas.

### REFACTOR

Simplificar fixtures e agregação, mantendo resultados e evidência de cada etapa. Testes unitários e integração validam dados; Playwright/Axe verifica interface renderizada; navegação assistiva real é manual.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Frontend | `npm --prefix frontend run test -- --run --coverage` | frontend-quality em PR | Acrescentar saída detalhada por arquivo. |
| Backend | `dotnet test backend/Tests/Tests.csproj -c Release --collect:"XPlat Code Coverage"` | backend-quality em PR | Extrair contagens por arquivo da execução completa. |
| Regras de cobertura | `python -m unittest discover -s .github/scripts/tests -p 'test_check_coverage.py'` | coverage-gate em PR | Acrescentar verificador específico do recorte e seus testes. |
| Acessibilidade | `npm --prefix frontend run test:e2e -- --project=ui design-system.spec.ts design-pilots.spec.ts` | Verificar job efetivo antes de alterar | Executar regressões Axe em PR; leitor de tela requer sessão real. |
| Estática | `npm --prefix frontend run lint`; `npm --prefix frontend run build` | frontend-quality em PR | Preservar. |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001, CA-001 | Inventário | Validação de caminhos e referência | Inventário por fluxo |
| RF-002, RNF-001, CA-002, CA-003 | Coleta, verificador, CI | Limiares, identidade, falhas e testes dos fluxos | Linha de base e artefato CI identificado |
| RF-003, CA-004 | Playwright/Axe e UI | Diagnóstico e regressão para cada achado | Anexos e relatório por tela |
| RF-004, RNF-002, CA-005 | Jornadas e relatório | Teclado e leitor de tela reais | Registro sanitizado e lacunas |

## Alternativas e decisões

| Decisão | Alternativas | Recomendação | Escolha confirmada | Consequências |
|---|---|---|---|---|
| Recorte | Apenas agregado global ou arquivos críticos | Arquivos críticos documentados por fluxo, separados por módulo | Autonomia delegada | Não permite compensar um módulo com o outro. |
| Axe | Diagnóstico não bloqueante ou regressão efetiva | Assertivas para casos confirmados | Autonomia delegada | Falhas existentes precisam ser corrigidas ou explicitadas. |

## Riscos e mitigação

Cobertura por arquivo pode não retratar todos os caminhos de um fluxo: registrar testes e não alegar prova funcional apenas por percentual. Ferramentas divergentes podem gerar contagens diferentes: usar cada ferramenta nativa e nunca somar denominadores entre módulos. Leitor de tela indisponível implica aceite pendente, não dispensa inventada.

## Perguntas abertas

Nenhuma questão arquitetural bloqueante conhecida; verificar disponibilidade de leitor de tela e CI durante execução.
