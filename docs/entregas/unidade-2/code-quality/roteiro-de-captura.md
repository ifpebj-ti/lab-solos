# Roteiro de captura do painel de Code Quality

Para um mantenedor com acesso ao painel de Code Quality do repositório `ifpebj-ti/lab-solos`. Leva cerca de 10 minutos e não muda nada no GitHub.

## 1. Abrir o painel

1. Entrar no GitHub com uma conta que tenha acesso de mantenedor ao repositório.
2. Abrir a aba **Security and quality** do repositório e, no menu lateral, **Code quality → Standard findings** (<https://github.com/ifpebj-ti/lab-solos/security/quality>, caminho observado em 2026-12-11).
3. Anotar o commit analisado, que aparece em cada regra como "Last seen ... on main in `<sha abreviado>`". Obter o SHA completo com `git fetch origin main` seguido de `git rev-parse <sha abreviado>`. Se `main` tiver avançado depois da análise, o SHA analisado será diferente de `origin/main`; vale o do painel.

O painel analisa o ramo padrão, **`main`**, e não `develop`. Registre sempre o commit de `main` que o painel mostra. Se o menu mudar de lugar, vale o caminho que o GitHub exibir, desde que a URL fique registrada em `source`.

## 2. O que capturar

- Uma imagem do painel, com a nota de **cada categoria** visível (em 2026-12-11: Maintainability e Reliability; usar os nomes exatamente como o painel mostra). Categorias sem nota, como "Code coverage (Preview): No data", não entram em `categories`.
- A data da captura e o commit analisado, visíveis na imagem ou anotados ao lado dela.
- A URL da página aberta, copiada da barra de endereço.

Não incluir na imagem dados pessoais, tokens, a barra de extensões ou outras abas do navegador. Recortar abaixo da barra do navegador.

## 3. Onde salvar a imagem

Salvar em `docs/entregas/unidade-2/code-quality/` com o nome `painel-AAAA-MM-DD.png`, usando a data da captura (também são aceitos `.jpg`, `.jpeg` e `.webp`).

## 4. Preencher `code-quality-rating.json`

Criar ou atualizar `.github/quality/code-quality-rating.json` com os valores observados, sem arredondar nem traduzir as notas:

```json
{
  "schemaVersion": 1,
  "rating": "<nota geral, exatamente como no painel>",
  "capturedAt": "<AAAA-MM-DD>",
  "commit": "<SHA completo de 40 caracteres, minúsculo>",
  "source": "<URL https://github.com/... do painel>",
  "categories": {
    "<categoria>": "<nota>"
  },
  "evidence": "docs/entregas/unidade-2/code-quality/painel-<AAAA-MM-DD>.png"
}
```

Regras verificadas pelo script e pelos testes:

- todos os campos são obrigatórios e campos extras são rejeitados;
- `capturedAt` é uma data válida e não pode estar no futuro;
- `commit` tem 40 caracteres hexadecimais minúsculos;
- `source` começa com `https://github.com/`;
- `categories` tem pelo menos uma categoria;
- `rating` não pode ser melhor que a pior categoria. A ordem conhecida é "Excellent" > "Good" > qualquer outro rótulo. Por exemplo, "Good" com uma categoria "Fair" é rejeitado. Se o painel não mostrar uma nota geral, use a pior nota entre as categorias;
- `evidence` aponta para uma imagem nesta pasta, e o arquivo precisa estar versionado.

A cor do badge segue a pior nota entre a geral e as categorias: verde quando todas são "Good" ou "Excellent", vermelho nos demais casos.

## 5. Validar e registrar

1. Na raiz do repositório, rodar:

   ```bash
   python -m unittest discover -s .github/scripts/tests -p "test_quality_rating.py" -v
   ```

   O teste `test_versioned_rating_is_valid_when_registered` valida o arquivo versionado e confere que a imagem existe.
2. Atualizar o [índice da evidência](README.md): situação, nota por categoria, data, commit, fonte e link da imagem.
3. Em [`validacao.md`](../validacao.md), trocar "pendente de captura" pela nota, data e commit registrados.
4. Se alguma categoria ficar abaixo de "Good", abrir uma issue de correção e citá-la no índice da evidência (CA-004).
5. Abrir o PR para `develop`. Depois do merge, o próximo push em `develop` publica o novo `quality.svg` no ramo `coverage`.
