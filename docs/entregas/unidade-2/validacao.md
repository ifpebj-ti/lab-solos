# Validação da Unidade 2

- Data da revisão: 2026-11-30
- Responsável pela consolidação: `nathannmvr`
- Produto de referência observado: `264a9354ec4dd97e450778ac02f1f1c107cdebe2` (`develop`)
- Fonte: issues #518–#527, Project #41, CI e evidências listadas abaixo.
- Situação: **parcial**. Este índice distingue evidência documental, teste automatizado e aceite operacional/humano.

Esta revisão cobre a revisão de referência indicada. A branch desta entrega ainda não tem execução remota de CI nem publicação. Um teste ou uma matriz rastreável demonstra que existe uma verificação, mas não demonstra por si só que uma demo, operação ou sessão humana ocorreu. A PR que contém este índice ainda está pendente de criação; referências à PR comum serão registradas após a abertura.

## Estado dos critérios da Unidade 2

| Requisito e critério | Situação | Evidência e lacuna |
|---|---|---|
| RF-001 / CA-001 — seis fluxos rastreáveis a critérios, testes, pipeline e demo integrada | Parcial; aceite bloqueado | A [matriz dos seis fluxos](fluxos.md) liga PRDs e testes e identifica a CI de referência. Foram localizadas demos visuais dos fluxos 1–4 (04/11, 11/11 e 18/11) com API sintética; não comprovam backend ou persistência integrados. Faltam demos dos seis fluxos na mesma revisão, resultado por perfil e a review de recuperação de 25/11. Ver [investigação de #521](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/fluxos.md). |
| RF-002 / CA-002 — aviso de privacidade aprovado, público e acessível | Bloqueado | O cadastro contém texto de política sem ligação pública. Não foi confirmada a aplicação de um canal institucional ao LabOn nem a aprovação do aviso pelo responsável. O inventário técnico e os prazos observados no código estão em [#524](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md); não equivalem a política aprovada. |
| RF-003 / CA-003 — onze jornadas revisadas, Wiki sincronizada e autonomia registrada | Parcial; aceite bloqueado | O validador estrutural passou e dois rótulos administrativos foram corrigidos na fonte candidata `2026-11-30.1`. A Wiki ainda divergia; não houve ensaio integral na versão de referência nem sessão de autonomia para os três perfis ou dispensa confirmada para a Unidade 2. Ver [#525](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/manual.md). |
| RF-004 / CA-004 — roteiro de VM ensaiado com versão, serviços, health e logs | Bloqueado | O health público respondeu 200, mas SSH expirou, a consulta OCI não retornou e não havia daemon Docker local. Versão implantada, estado dos serviços, logs e ensaio de deploy/reinício não foram comprovados. Ver [#526](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/operacao.md) e o [guia OCI](../../../infra/oci/README.md). |
| RF-005 / CA-005 — índice, acesso de avaliador e estado datado de bugs, vulnerabilidades e CI | Parcial | Este documento consolida fontes e pendências. O Project #41 é privado; a leitura e alteração de status pela conta de desenvolvimento não comprova acesso de um perfil avaliador. Nenhuma alternativa compartilhada foi aprovada. A execução da branch ainda não existe. Os snapshots abaixo têm escopo limitado às APIs e filtros consultados. |

## Issues e resultados verificados

As dez issues continuam abertas e atribuídas a `nathannmvr` na consulta de 2026-11-30. O status geral de seus itens no Project #41 é `In Progress`; o projeto é privado e esse estado não comprova acesso de avaliação.

| Issue | Resultado nesta entrega | Evidência / pendência principal |
|---|---|---|
| [#518 — cobertura crítica](https://github.com/ifpebj-ti/lab-solos/issues/518) | Parcial | [Inventário de 40 arquivos](../../../.codex/docs/specs/qualidade-critica-e-acessibilidade/inventario.json) cobre seis fluxos. Frontend crítico: 584/646 branches (90,40%) após 1.194 testes locais. Backend crítico: 742/1.390 (53,38%), ante 495/1.390; o gate exige 90% em ambos e ainda falha localmente. A suíte backend teve 765 passagens e 487 falhas `DockerUnavailableException` pela indisponibilidade do Docker. CI desta branch ainda pendente. |
| [#519 — métricas e traces](https://github.com/ifpebj-ti/lab-solos/issues/519) | Parcial | Instrumentação e correlação passaram testes dirigidos com SDK 8.0.428, segundo o [log da tarefa](../../../.codex/docs/specs/observabilidade-e-carga/tasks.md). Stack de consulta e ensaio integrado com VM permanecem pendentes; não há métricas ou traces de ambiente em execução comprovados. |
| [#520 — carga k6](https://github.com/ifpebj-ti/lab-solos/issues/520) | Parcial | [Cenários limitados](../../../infra/testing/load/README.md), cinco testes de contrato e `k6 inspect` passaram; nenhum teste de carga foi disparado. Faltam medições reais, p95, erros, recursos e análise de gargalos. |
| [#521 — demos dos seis fluxos](https://github.com/ifpebj-ti/lab-solos/issues/521) | Parcial; aceite bloqueado | [Matriz rastreável](fluxos.md); demos visuais dos fluxos 1–4 em `LabOn-Presentation` encontradas, mas usam API em memória. Integração e review de 25/11 faltam; ver evidência de #521 acima. |
| [#522 — acessibilidade](https://github.com/ifpebj-ti/lab-solos/issues/522) | Parcial | [Auditoria Axe](../../../.codex/docs/specs/qualidade-critica-e-acessibilidade/axe.md): nove achados reproduzidos e corrigidos; 31/31 testes Axe passaram nas superfícies avaliadas, em temas claro/escuro e larguras 320/1440. Sessão humana com leitor de tela e execução remota de CI ainda pendentes. |
| [#523 — release e changelog](https://github.com/ifpebj-ti/lab-solos/issues/523) | Parcial | Diagnóstico, preparador e correção de retomada têm testes dirigidos verdes; [operação e recuperação](../../../.codex/docs/specs/retomada-de-release/operacao.md) registram os passos. O 404 inicial não teve causa comprovada e não houve publicação/retomada real desta mudança. |
| [#524 — privacidade](https://github.com/ifpebj-ti/lab-solos/issues/524) | Bloqueado | [Inventário](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/privacidade.md); faltam confirmação do controlador, canal aplicável e aprovação institucional do conteúdo. |
| [#525 — manual](https://github.com/ifpebj-ti/lab-solos/issues/525) | Parcial; aceite bloqueado | [Revisão por jornada](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/manual.md); a fonte candidata não está publicada, a Wiki diverge e a autonomia não foi observada. |
| [#526 — operação VM](https://github.com/ifpebj-ti/lab-solos/issues/526) | Bloqueado | [Evidência operacional](../../../.codex/docs/specs/validacao-unidade-dois/evidencias/operacao.md); acesso SSH/OCI e ambiente local de ensaio não estavam disponíveis. |
| [#527 — documentação final e acesso](https://github.com/ifpebj-ti/lab-solos/issues/527) | Parcial | Este índice está versionado. A conta autenticada confirmou `In Progress` no Project #41; não foi testado o perfil de avaliação, nem há compartilhamento alternativo aprovado. |

## CI, bugs e vulnerabilidades consultados

- **Container CI:** execução [46493200050](https://github.com/ifpebj-ti/lab-solos/actions/runs/46493200050), conclusão `success`, criada em 2026-11-30, para o SHA `264a9354ec4dd97e450778ac02f1f1c107cdebe2`. Os jobs consultados de qualidade, contratos, testes, scanners de imagem e cobertura concluíram com sucesso nessa revisão. Ela é a linha de base de `develop`, não a validação desta branch/PR.
- **Dependabot e code scanning:** consulta autenticada das APIs do repositório em 2026-11-30, filtro `state=open`, até 100 registros por resposta: 0 alertas abertos de Dependabot e 0 de code scanning foram retornados. Isso não cobre riscos de aplicação, alertas fechados, conteúdo de logs ou vulnerabilidades ainda não detectadas.
- **Issues de bug:** consulta `gh issue list --state open --label bug` não retornou issues abertas com esse rótulo em 2026-11-30. A busca por esse rótulo não é uma triagem completa de bugs; os achados Axe desta entrega estão descritos separadamente em #522.
- **Perfil de avaliação:** nenhum acesso ao Project #41 ou aos artefatos foi testado com esse perfil. O README informa que o Project é privado. Nenhum meio alternativo de compartilhamento foi aprovado nesta revisão.

## Validações desta documentação

A ausência de `docs/entregas/unidade-2/validacao.md` foi confirmada antes da escrita. O conteúdo acima registra o estado observado e mantém os critérios externos como pendentes. Links Markdown locais de `README.md`, desta checklist e da matriz de fluxos foram percorridos; todos os destinos locais existem. `git diff --check` passou. `python -B -m unittest discover -s .github/scripts/tests -p 'test_delivery_docs*.py' -v` passou com 24 testes e 1 skip por Docker indisponível, usando `core.autocrlf=false` temporário no processo para as fixtures Git.

Referências principais: [README](../../../README.md), [guia OCI](../../../infra/oci/README.md), [issues abertas](https://github.com/ifpebj-ti/lab-solos/issues?q=is%3Aissue+is%3Aopen), [Project #41](https://github.com/orgs/ifpebj-ti/projects/41/views/1) e [site de apresentações](https://lab-on-presentation.vercel.app/).
