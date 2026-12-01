# Auditoria Axe — issue #522, T005

- Data: 2026-11-30
- Revisão testada: branch `codex/unidade-2-issues`, derivada de `264a935`
- Navegador: Chromium via Playwright
- Temas: claro e escuro
- Viewports: 320×812 e 1440×900
- Dados: fixtures sintéticas dos pilotos

## RED — estado reproduzido antes das correções

O helper de auditoria, temporariamente convertido em asserção para os critérios históricos, reproduziu nove falhas Axe nas 21 execuções dirigidas iniciais. Os anexos por teste estão no relatório local do Playwright. As violações eram:

| Regra/superfície | Achado observado | Resultado |
|---|---|---|
| `button-name`, catálogo do Mentor | Filtro de categoria renderizava um `combobox` sem nome acessível (`#select-input-*`). | Corrigido com o rótulo visível “Filtrar por categoria”; o E2E verifica o nome do controle. |
| `color-contrast`, menu de perfil em catálogo, solicitações e histórico | Iniciais `PS` em texto preto sobre superfície verde: contraste 2,08:1 no claro e 1,63:1 no escuro, abaixo de 4,5:1. | Corrigido para texto branco no fallback do avatar. |
| `color-contrast`, seletor de tema no escuro | “Tema: escuro” em `#1f6f47` sobre `#1a2720`, contraste 2,52:1. | Corrigido usando o token de texto adaptável ao tema (`text-clt-2`). |

## GREEN e REFACTOR

Após as correções, a auditoria Axe passou em todas as superfícies de `design-pilots.spec.ts` e `design-system.spec.ts`, em ambos os temas e nas duas larguras. Cada execução anexou o JSON completo do Axe ao resultado Playwright. Nenhuma violação `button-name` ou `color-contrast` permaneceu nessas superfícies.

Comando executado em `frontend/`:

```text
npm run test:e2e -- --project=ui design-system.spec.ts design-pilots.spec.ts
31 testes passaram; 0 falharam.
```

Os testes cobrem catálogo do Mentor, criação e histórico de empréstimo, pedidos administrativos, histórico de mentorados, login e acesso público, além de teclado e `PopoverInput`. O helper agora falha se esses critérios regressarem; não há exclusões de regra Axe.

Verificações complementares:

- `npm run lint` — passou.
- `npm run build` — passou. Permanecem avisos existentes de `env.js`, referência de imagem não resolvida durante o build e chunks acima de 500 kB.
- `npm run test -- --run` — 165 arquivos e 1.177 testes passaram.

## Limitações

A auditoria automatizada não substitui navegação humana por teclado ou leitor de tela. Este registro não afirma que essas sessões foram realizadas. A execução de CI remota também depende da PR. As conclusões se limitam aos estados e viewports exercitados acima.
