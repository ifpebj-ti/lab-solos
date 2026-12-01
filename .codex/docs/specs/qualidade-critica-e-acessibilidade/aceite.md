# Aceite de acessibilidade — issue #522, T007

- Data: 2026-12-01
- Estado: **bloqueado para avaliação humana assistiva; CI e cobertura crítica aprovadas**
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

O workflow `container-ci.yml` é disparado por PR para `develop` e exige o gate de cobertura crítica, além do gate agregado. A PR #528 abriu a validação remota: o primeiro run desta revisão foi `46530563785`, no commit `28cb7bfc` (merge sintético `3f036544`), e terminou com 14 checks aprovados, 6 reprovados e 2 ignorados. Naquele primeiro run, o gate de cobertura falhou porque o artefato mediu `1.227/1.390` branches (`88,27%`) no backend crítico e contou como perda uma fonte sem branches aplicáveis. O run de referência `46493200050`, no SHA `264a935`, é anterior às mudanças. A fonte branchless agora tem declaração explícita e validada como não aplicável; novos testes ampliam os ramos cobertos. A medição inicial desta PR (`529/646`, `81,89%` no frontend; backend crítico `1.227/1.390`, `88,27%`) foi superada pelo run `46541850812`, que confirmou frontend `584/646` (`90,40%`) e backend `1.258/1.390` (`90,50%`). A pendência remanescente é a avaliação humana assistiva; a aprovação de CI não a substitui.

## Resultado e pendências

O E2E/Axe automatizado e a navegação por teclado automatizada passaram. O run `46530563785` foi a primeira evidência remota desta PR e falhou nos gates registrados acima; a retomada abaixo documenta a execução posterior que concluiu os gates de CI e cobertura crítica. A avaliação humana continua pendente, e os resultados automatizados não a substituem.

## Retomada — 2026-12-01

### CI e cobertura crítica

A consulta do run remoto confirma que o workflow **Container CI** (`pull_request`) concluiu com `success` na tentativa 2, no SHA `8b90e6ded6ffafdb4f536b7a722c647dfc3ba930`: [run 46541850812](https://github.com/ifpebj-ti/lab-solos/actions/runs/46541850812). O relatório de cobertura crítico anexado registra frontend em 584/646 branches (90,40%) e backend em 1.258/1.390 (90,50%); o Browser security E2E também passou. A falha anterior do run 46530563785 foi resolvida na execução posterior. Esses resultados atendem a parte automatizada de CI e cobertura de T007, sem substituir a avaliação assistiva manual.

### Tentativa de leitor de tela

O Narrator do Windows foi iniciado para tentar observar a interface. A automação não conseguiu inspecionar a janela-alvo porque ela estava em nível de integridade superior ao helper de controle; portanto, não houve captura nem validação da fala do Narrator. Nenhuma pessoa usuária realizou uma sessão observada nesta retomada. Os testes automatizados de teclado já registrados não são apresentados como uma sessão humana de teclado.

### Estado

A evidência automatizada Axe e o run remoto de cobertura estão disponíveis. Continua pendente uma avaliação real de teclado e leitor de tela nas telas, perfis e tamanhos previstos, com foco, nomes anunciados e diálogos observados. T007 e a issue #522 permanecem **bloqueadas/abertas**, sem declarar aceite humano.
