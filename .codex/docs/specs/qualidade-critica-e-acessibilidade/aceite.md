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

O workflow `container-ci.yml` é disparado por PR para `develop` e agora exige o gate de cobertura crítica, além do gate agregado. Esta branch ainda não tem execução remota ou artefato associado ao seu SHA: a PR não foi aberta no momento desta verificação. O run de referência `46493200050`, no SHA `264a935`, é anterior às mudanças. A medição local anterior do recorte frontend foi `529/646` branches (`81,89%`); permanece abaixo de 90%. Ainda não há evidência de que o backend atinja 90% no recorte, então nenhum aceite de cobertura é declarado.

## Resultado e pendências

O E2E/Axe automatizado e a navegação por teclado automatizada passaram. T007 permanece **bloqueada** até ocorrerem a avaliação humana com leitor de tela, uma execução remota da CI desta revisão e a obtenção de relatório de cobertura crítico que atinja 90% em cada módulo. Registrar também SHA, `run_id`, tentativa e artefato dessa execução quando disponíveis. Não tratar as evidências automatizadas ou o run de base como substitutas dessas verificações.
