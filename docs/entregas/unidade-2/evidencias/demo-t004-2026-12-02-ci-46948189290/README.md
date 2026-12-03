# Demo integrada T004 — 2026-12-02

- Issue: [#521](https://github.com/ifpebj-ti/lab-solos/issues/521)
- PR: [#536 para `develop`](https://github.com/ifpebj-ti/lab-solos/pull/536), head `0571f686ba91b7110c22c54857e2e5a8b21c93f8`
- Pipeline: [Container CI, run 46948189290](https://github.com/ifpebj-ti/lab-solos/actions/runs/46948189290), conclusão `success`
- Job: `Authentication E2E`; suíte de autenticação e runner de seis fluxos aprovados
- Execução da demo: `2026-12-02T19:23:49Z`–`2026-12-02T19:24:25Z`
- Ambiente: `synthetic-compose-loopback`, frontend/API/Mailpit e PostgreSQL descartável
- Aplicação: `2.9.0`; revisão de origem do manifesto: `6c11096483630eeec0c87984d4d9b64c6bdc3ab8` (candidato de merge do PR)
- Manifesto: [manifest.json](manifest.json); cada arquivo visual tem SHA-256 e tamanho registrados nele

Os seis casos Playwright executaram pela interface e exercitaram a API e a persistência sintéticas. O catálogo associa cada fluxo a um perfil e a um `testId`; todos os seis terminaram `passed` e têm evidência visual.

| Fluxo | Perfil / caso selecionado | Evidência visual |
|---|---|---|
| Acesso e cadastro | Mentor, Mentorado e Administrador; `registration-approval` | [captura](access-registration-screenshot.png) · [vídeo](access-registration-video-02.webm) |
| Empréstimo e devolução | Mentorado, Mentor e Administrador; `loan-return-stock-audit` | [captura](loan-return-screenshot-03.png) · [vídeo](loan-return-video-02.webm) · [detalhe](loan-return-screenshot.png) |
| Materiais e estoque | Administrador; `product-alerts-inventory` | [captura](materials-stock-screenshot.png) · [vídeo](materials-stock-video-02.webm) · [acesso restrito](materials-stock-screenshot-03.png) |
| Consulta e acompanhamento | Mentor; `mentor-linked-history` | [captura](consultation-follow-up-screenshot.png) · [vídeo](consultation-follow-up-video-02.webm) |
| Equipe e turma | Mentor; `mentor-linked-class` | [captura](team-class-screenshot.png) · [vídeo](team-class-video-02.webm) |
| Conta e credenciais | Administrador; `credential-login` | [vídeo](account-credentials-video.webm) |

### Review semanal de 25/11

A timeline e os registros públicos consultados não comprovaram uma review em 25/11/2026. Esta demo integrada, executada e registrada em 02/12/2026, é a recuperação datada da evidência; não é apresentada como se a reunião anterior tivesse ocorrido.

### Limites

- Os dados e as contas da execução são sintéticos; endereços usam `example.invalid`.
- O Compose foi descartável e acessado apenas por loopback. O run não usou nem mediu a stack pública ou a VM de produção.
- Cada caso representa a jornada indicada, não todas as regras e variantes do fluxo.
- A evidência está versionada nesta PR; a issue #521 aguarda integração da PR em `develop`.
