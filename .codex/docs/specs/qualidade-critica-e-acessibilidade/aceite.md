# Aceite de acessibilidade — issue #522, T007

- Data: 2026-11-30
- Estado: **bloqueado para aceite humano e relatório de CI da branch**
- Issue #522: aberta, atribuída a `nathannmvr`; Project #41 `In Progress` confirmado por GraphQL.
- Base disponível: SHA `264a9354ec4dd97e450778ac02f1f1c107cdebe2`.

## Validação automatizada reproduzida

A primeira tentativa local não iniciou o servidor que o Playwright espera em `127.0.0.1:4173` e os 31 casos falharam com `ERR_CONNECTION_REFUSED`. Após iniciar Vite explicitamente com `npm run dev -- --host 127.0.0.1 --port 4173 --strictPort`, repetir o comando teve êxito:

```text
npm run test:e2e -- --project=ui design-system.spec.ts design-pilots.spec.ts
31 passaram; 0 falharam.
```

Os anexos emitidos durante os pilotos registraram zero violações Axe de `button-name` e `color-contrast` nas telas testadas. Os testes cobrem tema claro/escuro, larguras 320 e 1440 px, foco, `Tab`, setas, `Enter` e `Space` nas jornadas da suíte. Isso comprova os testes automatizados de teclado e Axe; não representa uma sessão humana com leitor de tela.

## Leitor de tela e CI

`C:\Windows\System32\Narrator.exe` existe no ambiente. Não foi executada uma sessão em que o anúncio falado fosse observado e validado; presença do executável não comprova leitura correta de nome, foco ou diálogos. A validação humana por teclado e Narrador permanece pendente.

O workflow `container-ci.yml` é disparado por PR para `develop` e exige o gate de cobertura crítica, além do gate agregado. A PR #528 abriu a validação remota: o primeiro run desta revisão foi `46530563785`, no commit `28cb7bfc` (merge sintético `3f036544`), e terminou com 14 checks aprovados, 6 reprovados e 2 ignorados. O gate de cobertura falhou porque o artefato mediu `1.227/1.390` branches (`88,27%`) no backend crítico e contou como perda uma fonte sem branches aplicáveis. O run de referência `46493200050`, no SHA `264a935`, é anterior às mudanças. A fonte branchless agora tem declaração explícita e validada como não aplicável; novos testes ampliam os ramos cobertos. A execução combinada local passou 75 testes de backend, mas a projeção precisa ser confirmada pelo próximo artefato remoto. A cobertura crítica frontend continua abaixo do requisito em sua última medição (`529/646`, `81,89%`). Nenhum aceite de cobertura é declarado até o próximo run demonstrar pelo menos 90% por módulo.

## Resultado e pendências

O E2E/Axe automatizado e a navegação por teclado automatizada passaram. T007 permanece **bloqueada** até ocorrerem a avaliação humana com leitor de tela e um run remoto bem-sucedido que anexe relatório de cobertura crítico de pelo menos 90% em cada módulo. O run `46530563785` é a primeira evidência remota desta PR, mas falhou nos gates registrados acima. Quando a nova execução terminar, registrar SHA, `run_id`, tentativa e artefato; não tratar a avaliação automatizada como substituta da sessão humana.
