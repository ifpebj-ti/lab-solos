# Tarefas — Importação e exportação de planilhas de materiais

- Status: concluído
- PRD: [prd.md](prd.md)
- Especificação técnica: [techspec.md](techspec.md)
- Atualizado em: 2026-12-04
- Issue de todas as tarefas: [#532](https://github.com/ifpebj-ti/lab-solos/issues/532)

## Ondas de execução

| Onda | Tarefas | Motivo de segurança do paralelismo |
|---|---|---|
| 1 | T001, T002 | A API e o mecanismo de XLSX ocupam projetos distintos. O contrato da especificação está definido. |
| 2 | T003, T004 | As duas telas consomem o mecanismo de XLSX e alteram componentes e integrações distintos. |

## T001 — Persistência e validação atômica do lote

- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-002, RF-003, RNF-001, RNF-002, CA-002, CA-003, CA-006
- Caminhos sob responsabilidade: `backend/LabSolos-Server-DotNet8/Controllers/ProdutosController.cs`, `backend/LabSolos-Server-DotNet8/Controllers/ProdutosController.Importacao.cs`, `backend/LabSolos-Server-DotNet8/DTOs/Produtos/ImportacaoProdutosDTO.cs`, `backend/Tests/Integration/MaterialSpreadsheetImportTests.cs`.

### Escopo e critérios de conclusão

Implementar o contrato da API de importação, com política administrativa e validação por categoria. Uma linha inválida ou uma confirmação pendente impede todas as gravações. O lote válido grava todas as linhas em uma única persistência. As regras existentes de mapeamento e confirmação devem ser preservadas.

### Plano TDD

- RED — solicitar o endpoint e verificar a falha na criação esperada. Exercitar três categorias, controle de acesso, linha inválida depois de uma válida, categoria divergente, limites e confirmação de validade.
- GREEN — aplicar a validação e persistir o lote mediante sucesso integral.
- REFACTOR — reaproveitar mapeamentos e manter as regras da importação legíveis.

### Validação

- `dotnet test backend/Tests/Tests.csproj --filter FullyQualifiedName~MaterialSpreadsheetImportTests`
- `dotnet test backend/Tests/Tests.csproj`

## T002 — Modelos, leitura e escrita do XLSX

- Status: concluída
- Dependências: nenhuma
- Paralela: sim
- Requisitos: RF-001, RF-003, RF-004, RNF-002, CA-001, CA-003, CA-004, CA-005
- Caminhos sob responsabilidade: `frontend/src/features/material-spreadsheets/**`.

### Escopo e critérios de conclusão

Definir os campos e formatos da especificação e reutilizá-los para modelo, importação e exportação. Conferir arquivo, estrutura e valores, mantendo a numeração de linhas do Excel. Exportar exatamente três abas na ordem prevista, incluindo categorias vazias.

### Plano TDD

- RED — demonstrar a ausência dos modelos compatíveis e da leitura/exportação pelos testes com arquivos reais.
- GREEN — gerar e ler XLSX com ExcelJS e mapear os campos para o contrato definido.
- REFACTOR — compartilhar os metadados, formatos e conversões necessários entre os três fluxos.

### Validação

- Em frontend, `npm run test -- --run src/features/material-spreadsheets`
- Em frontend, `npm run lint` e `npm run build`

## T003 — Importação nas três abas de Adicionar Bens

- Status: concluída
- Dependências: T001, T002
- Paralela: sim
- Requisitos: RF-001, RF-002, RF-003, RNF-002, CA-001, CA-002, CA-003
- Caminhos sob responsabilidade: `frontend/src/pages/insert/Register.tsx`, `frontend/src/pages/insert/Register.test.tsx`, `frontend/src/pages/insert/MaterialSpreadsheetActions.tsx`, `frontend/src/pages/insert/MaterialSpreadsheetActions.test.tsx`, `frontend/src/integration/MaterialSpreadsheetImport.ts`, `frontend/e2e/feature-visibility.spec.ts`.

### Escopo e critérios de conclusão

Adicionar controles acessíveis em cada aba, sem afetar os formulários individuais. Exibir feedback de processamento e resultado, erro por linha e campo e confirmação explícita para vencidos. Não enviar arquivo com erro de leitura e permitir novo envio de um arquivo corrigido.

### Plano TDD

- RED — provar a ausência dos controles no fluxo e testar o envio dos dados, erros e confirmação.
- GREEN — integrar o catálogo XLSX com o endpoint em lote e os controles da tela.
- REFACTOR — manter o mesmo componente e a identificação correta da aba para as três categorias.

### Validação

- Em frontend, `npm run test -- --run src/pages/insert`
- Em frontend, `npm run lint` e `npm run build`

## T004 — Exportação consolidada na lista de materiais

- Status: concluída
- Dependências: T002
- Paralela: sim
- Requisitos: RF-004, RNF-001, CA-004, CA-005, CA-006
- Caminhos sob responsabilidade: `frontend/src/components/screens/SearchMaterialComponent.tsx`, `frontend/src/components/screens/SearchMaterialComponent.test.tsx`, `frontend/src/integration/Product.ts`, `frontend/src/integration/Product.spreadsheet.test.ts`, `CHANGELOG.md`, `docs/manual/**`.

### Escopo e critérios de conclusão

Disponibilizar o botão na lista autenticada e obter todas as páginas por categoria. Gerar um único download independente dos filtros da tela. Exibir falha da API sem download parcial. Registrar as ações no manual de materiais e a entrega na seção Não publicado do changelog.

### Plano TDD

- RED — provar ausência da ação e cobertura de paginação, download consolidado e falha de uma categoria.
- GREEN — integrar exportação à lista de materiais e reaproveitar a consulta paginada.
- REFACTOR — manter estado e erros da ação no fluxo existente da lista.

### Validação

- Em frontend, `npm run test -- --run src/components/screens/SearchMaterialComponent.test.tsx src/integration/Product.spreadsheet.test.ts`
- Em frontend, `npm run lint` e `npm run build`

## Log de execução

| Data | Tarefa | Resultado | Testes/evidências | Observações |
|---|---|---|---|---|

| 2026-12-03 | T001 | Concluída | RED com 10 respostas 404 na rota ausente. GREEN e REFACTOR com 23 testes em Release e 1.297 testes na suíte completa. | Testes HTTP com PostgreSQL real, incluindo três categorias, autorização, validação, confirmação e atomicidade. |
| 2026-12-03 | T002 | Concluída | Sete falhas comportamentais no RED, 18 testes verdes, lint e build concluídos. | Planilhas reabertas para conferir cabeçalhos, tipos, formatos e leitura por categoria. |
| 2026-12-04 | T003 | Concluída | RED com oito falhas pelos controles ausentes. GREEN e REFACTOR com 72 testes Vitest, três testes Chromium e ESLint direcionado. | No navegador, o modelo real baixado foi preenchido, recusado na aba incompatível e enviado na categoria correta com API simulada. |
| 2026-12-04 | T004 | Concluída | RED com quatro falhas pela ação ausente. GREEN e REFACTOR com 48 testes, ESLint direcionado e TypeScript. | Exportação autenticada nos três perfis, com paginação completa e sem download parcial em caso de erro. |
| 2026-12-04 | Integração final | Validada | 1.297 testes de backend, 1.226 testes de frontend com cobertura, 28 cenários Playwright, lint, build, manual e contratos de release. | Navegador com API simulada e backend com PostgreSQL real foram validados separadamente. |
