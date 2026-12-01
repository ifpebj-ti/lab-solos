# Operação da cobertura crítica e regressões Axe

## Medição da cobertura crítica

O workflow `Container CI` roda em pull requests para `develop`. Os jobs de frontend e backend coletam relatório detalhado dentro do mesmo SHA, `run_id` e `run_attempt` e anexam um sidecar JSON com esses valores e o SHA-256 do relatório. `coverage-gate` baixa esses artefatos e executa o verificador sobre `inventario.json`; qualquer relatório ausente, identidade divergente, digest incorreto, caminho ambíguo ou arquivo sem branches faz a verificação falhar fechada.

O relatório inclui contagens por arquivo, fluxo e módulo. Para aprovação, cada módulo precisa alcançar 90% sem arredondamento. O job também mantém o gate agregado existente de 70%, que é uma medição separada e não comprova os 90% do recorte crítico. Ambos os resultados, além dos relatórios HTML, ficam no artefato da execução por 30 dias conforme a retenção do workflow.

Para reproduzir localmente com relatórios V8 e Cobertura produzidos pela mesma execução de testes:

```bash
npm --prefix frontend ci
npm --prefix frontend run test -- --run --coverage

dotnet test backend/Tests/Tests.csproj -c Release   --collect:"XPlat Code Coverage"   --results-directory .tmp/coverage/backend/local/1
```

A coleta do backend na CI também passa o XML por ReportGenerator para os relatórios HTML. A chamada do verificador exige os arquivos detalhados e seus sidecars, além de SHA, run ID e tentativa correspondentes; o workflow é a referência reproduzível para essa junção entre jobs. Um resultado local não substitui a execução identificada da CI.

## Auditoria de acessibilidade

O job `auth-e2e` inicia uma stack descartável com dados sintéticos e roda `--project=ui`. `frontend/playwright.config.ts` inclui `design-system.spec.ts` e `design-pilots.spec.ts` nesse projeto. Esses testes verificam `button-name` e `color-contrast` nas telas e estados documentados em `axe.md`; uma violação reprova o job, que é exigido pelo `quality-gate`.

Para executar as superfícies de design localmente com o servidor de teste acessível em `E2E_BASE_URL`:

```bash
cd frontend
npm ci
npx --no-install playwright install chromium
npm run test:e2e -- --project=ui design-system.spec.ts design-pilots.spec.ts
```

A execução automatizada não substitui navegação manual por teclado e leitor de tela. Registre ambiente, perfil, viewport, tela, software assistivo e limitações observadas no aceite da tarefa; não descreva uma sessão não realizada como aprovada.
