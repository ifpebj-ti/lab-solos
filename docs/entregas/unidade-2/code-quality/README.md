# Evidência de Code Quality

- Situação: **capturada**, nota "Good" em todas as categorias avaliadas
- Issue: [#556](https://github.com/ifpebj-ti/lab-solos/issues/556)
- Requisitos: RF-003, RF-004, CA-004 e CA-005 do PRD [qualidade-e-releases-unidade-2](../../../../.codex/docs/specs/qualidade-e-releases-unidade-2/prd.md)
- Nota geral: Good. O painel não exibe uma nota geral; o valor é a pior nota entre as categorias, conforme a regra do roteiro.
- Data da captura: 2026-12-11
- Commit analisado: `b5712a2e930ebd35d3db489595a585527d168063` (HEAD de `main`, de 2026-12-04T10:55:30Z)
- Fonte: [Security and quality → Code quality → Standard findings](https://github.com/ifpebj-ti/lab-solos/security/quality)
- Registro versionado: [`code-quality-rating.json`](../../../../.github/quality/code-quality-rating.json)

O painel de Code Quality analisa o ramo padrão do repositório, `main`, e não `develop`. A nota vale para o commit acima. Mudanças que ainda estão só em `develop` entram na nota depois de uma release para `main` e de uma nova análise do CodeQL.

## Nota por categoria

| Categoria | Nota | Achados abertos |
|---|---|---|
| Maintainability | Good | 4 |
| Reliability | Good | 10 |
| Code coverage (Preview) | sem dados ("No data"); não entra na nota | — |

As 5 regras com achados abertos, todas de severidade "Note", em Python e detectadas pelo CodeQL na última análise de `main` em `b5712a2`:

- Empty except (9, Reliability);
- Imprecise assert (2, Maintainability);
- Module is imported with 'import' and 'import from' (1, Maintainability);
- Explicit returns mixed with implicit (fall through) returns (1, Reliability);
- Unused local variable (1, Maintainability).

Nenhuma categoria ficou abaixo de "Good", então não foi aberta issue de correção (CA-004).

## Imagem do painel

![Painel de Code Quality em 2026-12-11](painel-2026-12-11.png)

A imagem [`painel-2026-12-11.png`](painel-2026-12-11.png) é uma captura de tela de 2026-12-11, convertida para PNG. Ela foi recortada abaixo da barra do navegador e mostra só a página do GitHub: o repositório, as notas por categoria e a lista de regras.

## Como foi capturada

Em 2026-12-11, o orquestrador da execução SDD abriu o painel na conta do mantenedor, no navegador, e leu os valores na tela, seguindo o [roteiro de captura](roteiro-de-captura.md). A interface do GitHub mostrava o commit abreviado `b5712a2`. O SHA completo foi conferido com `git rev-parse origin/main`. Para atualizar a nota, repita o roteiro.

## Badges no README

- `code-quality`: lê `.github/quality/code-quality-rating.json` e mostra a nota geral. A cor segue a pior nota entre a geral e as categorias. O link leva ao [painel de Code Quality](https://github.com/ifpebj-ti/lab-solos/security/quality).
- `vulnerabilities`: soma os alertas abertos de Dependabot e de code scanning, consultados pela `Container CI` em cada push para `develop`. O link leva à [visão geral de segurança](https://github.com/ifpebj-ti/lab-solos/security).

Os dois SVGs ficam no ramo `coverage`, junto dos badges de cobertura, e são gerados por `.github/scripts/publish_quality_badges.py`.
