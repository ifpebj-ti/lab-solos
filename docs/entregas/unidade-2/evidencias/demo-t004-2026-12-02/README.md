# Demos integradas T004 — 2026-12-02

Execução limpa do runner Playwright com aplicação 2.9.0, PostgreSQL efêmero e dados exclusivamente sintéticos. A execução terminou em `2026-12-02T18:05:01.748Z`; SHA do runner/testes: `da2e041d40c4a7ddba24eaa1d44066a9bd656926`.

O [manifesto sanitizado](manifest.json) registra cinco casos aprovados. Os artefatos vieram de frontend/API/PostgreSQL da mesma stack Compose descartável. O acesso do navegador foi feito por túneis SSH locais até a rede Docker interna; nenhuma porta pública foi exposta, e a stack pública/produção não recebeu tráfego.

| Fluxo / caso | Resultado | Evidência |
|---|---|---|
| Acesso e cadastro — cadastro, aprovação por Mentor e primeiro acesso | Passou | [Screenshot](access-registration-screenshot.png) · [vídeo](access-registration-video-02.webm) |
| Empréstimo e devolução — registrar devolução e consultar autoria | Passou | [Screenshot](loan-return-screenshot-03.png) · [vídeo](loan-return-video-02.webm) · [detalhes](loan-return-screenshot.png) |
| Materiais e estoque — inventário, alertas e restrição móvel | Passou | [Screenshot móvel de alertas](materials-stock-screenshot.png) · [vídeo](materials-stock-video-02.webm) · [acesso restrito](materials-stock-screenshot-03.png) |
| Consulta e acompanhamento — Mentor consulta vínculo autorizado | Passou; API-only | Sem captura visual. O teste verificou autorização e persistência via API. |
| Equipe e turma | Sem E2E real | `not-covered` no manifesto; contratos e navegação existentes não demonstram integração/persistência. |
| Conta e credenciais — login válido e senha inválida recusada | Passou | [vídeo](account-credentials-video.webm) |

Os arquivos mostram apenas fixtures de teste (nomes, endereços `example.invalid` e produtos artificiais). O caso de cadastro usa telefone de teste fixo. Não contêm contas reais. O manifesto contém hashes e tamanhos para verificar cada captura.

## Limites

- É uma execução reproduzível de casos selecionados, não a aceitação formal dos seis fluxos nem a suíte E2E completa.
- O fluxo equipe/turma permanece sem E2E real dedicado.
- Consulta/acompanhamento passou como teste de API sem vídeo de interface.
- Não foi encontrada evidência da review humana marcada para 25/11/2026 nem de uma demo integrada de recuperação daquela review.
- Por isso, a issue #521 permanece aberta e T004 parcial.
