# Especificação técnica — Importação e exportação de planilhas de materiais

- Status: pronto para execução
- PRD: [prd.md](prd.md)
- Atualizado em: 2026-12-03
- Validação de design: desnecessária após confirmação da atomicidade e análise dos contratos existentes.

## Resumo técnico

O frontend gera e lê XLSX com ExcelJS, já usado no projeto. A API recebe um lote de produtos da categoria da aba, valida todas as linhas e persiste o lote em uma única chamada a SaveChangesAsync. A exportação reaproveita as listagens paginadas por tipo.

## Estado atual

Adicionar Bens usa três formulários com campos próprios e apenas gravação individual. A lista usa o catálogo de produtos ativos e os DTOs resumidos. A API já tem projeções completas para químicos e vidrarias no endpoint por tipo, com as mesmas permissões de leitura da lista.

## Arquitetura proposta

Definir no frontend um catálogo de planilha com nome da aba, tipo da API, ID do tipo na listagem, chave de cada campo, cabeçalho e tipo de célula. Compartilhar esse catálogo na geração do modelo, na leitura, na exportação e na tradução de erros. Gerar o arquivo de exportação somente depois de obter as três categorias com sucesso.

### Colunas

- Químicos — Nome, Fórmula Química, Peso Molecular (g/mol), Marca, Quantidade, Quantidade Mínima, Localização do Produto, Grupo, Unidade de Medida, Data de Fabricação, Data de Validade.
- Vidrarias — Nome, Fornecedor/Marca, Quantidade (Un), Quantidade Mínima (Un), Capacidade (ml), Localização, Categoria, Material, Graduada.
- Outros — Nome, Fornecedor, Quantidade, Quantidade Mínima, Localização, Data de Fabricação, Data de Validade.
- Texto com formato de texto, inteiros com formato de inteiro, peso e capacidade como números decimais, datas civis como células de data com exibição dia/mês/ano e Graduada como Sim/Não. As células opcionais ausentes podem ficar vazias. Os modelos incluem orientações de valores aceitos para listas controladas.

## Fluxos e componentes

Adicionar ações reutilizáveis acima de cada formulário. A importação recebe somente um arquivo .xlsx de até 2 MiB, com a aba do modelo e no máximo 500 linhas de dados. Validar cabeçalhos e células preenchidas, ignorar linhas vazias e manter os números físicos das linhas. Rejeitar tipos de célula não suportados. Usar um único pedido por tentativa. Se a API retornar pedidos de confirmação de validade e nenhum erro de dados, mostrar as linhas e datas na tela antes de permitir nova tentativa com aquelas confirmações. Limpar o seletor de arquivo para permitir reenvio do mesmo arquivo corrigido. A lista de materiais oferece exportação do catálogo ativo, independentemente de filtro ou página visível.

## Contratos e APIs

- POST `/api/Produtos/importacao/{tipo}`, com `tipo` igual a Quimico, Vidraria ou Outro. Corpo `{ linhas: [{ linha, produto }] }`, com `produto` no contrato de criação existente, incluindo a categoria. Rejeitar tipo divergente. Retornar `201 { cadastrados }` para sucesso e `400 { erros: [{ linha, campo, mensagem }] }` para dados inválidos. Erros de lote sem linha usam ProblemDetails. Se a única pendência for validade de químicos, retornar `409 { confirmacoes: [{ linha, dataValidade }] }`. A segunda tentativa usa `dataValidadeConfirmada` e revalida o lote.
- GET `/api/Produtos/tipo/{id}`, paginado, para as três categorias. Aproveitar a paginação já usada pelo frontend e as projeções tipadas que preservam os atributos por categoria.

## Dados e migrações

Sem migração. Reusar as entidades e mapeamentos de criação. Executar a validação do DTO e do serviço de produto, complementando com as regras dos formulários de cada categoria na importação. Preparar entidades e só chamar o repositório após a validação integral. Um único SaveChangesAsync agrupa as inserções no PostgreSQL. Reusar a interpretação de datas civis do cadastro e a política de autorização administrativa.

## Segurança, privacidade e permissões

A API de escrita exige a política ApenasAdministradores. A API recebe JSON limitado e o navegador lê o XLSX localmente. O frontend rejeita fórmulas e outros valores compostos na importação e escreve texto exportado como texto. Os erros usam nomes de campos e mensagens controladas. O limite de tamanho do arquivo e de linhas é comunicado no fluxo.

## Falhas, observabilidade e operação

Rejeições de leitura ou validação deixam o catálogo intacto. A interface apresenta erro acionável por linha e campo, mantém a identidade da categoria e evita envios concorrentes pela interface. Falhas de rede e de geração de arquivo são apresentadas pelos mecanismos de erro da aplicação. Os registros são criados apenas após confirmação explícita quando aplicável.

## Compatibilidade, disponibilização e reversão

A rota individual e as listagens existentes mantêm seus contratos. O catálogo pode conter registros antigos com colunas opcionais vazias, e a exportação os representa. A reversão da versão remove as ações e o endpoint novo. Os materiais cadastrados permanecem no banco.

## Estratégia TDD e pirâmide de testes

### RED

Escrever testes de contrato para gravação integral, permissão e erros por linha. Escrever testes de workbook para cada categoria, comparação de formatos da exportação, rejeição de modelos incompatíveis e numeração de linhas. Nas telas, provar que os botões acionam o fluxo real e exibem o resultado.

### GREEN

Implementar a rota de importação, o catálogo de colunas e os controles React necessários para passar nos testes.

### REFACTOR

Reusar o mapeamento de criação, o metadado de planilhas, as projeções da API e as funções de paginação. Rodar novamente os testes e as verificações de integração.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Backend | `dotnet test backend/Tests/Tests.csproj` | Container CI em PR para develop | Executar o csproj de testes explicitamente. |
| Frontend | `npm run test -- --run`, `npm run lint`, `npm run build` em frontend | Container CI em PR para develop | Reusar Vitest e a infraestrutura instalada. |
| Promoção | Verificar checks da PR e versão resultante | Container Release após merge na main | A release exige tipo de mudança e seção da versão calculada no changelog. |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001, CA-001 | Catálogo XLSX e Adicionar Bens | Workbook e integração de tela | T002, T003 |
| RF-002, CA-002 | API de lote e controle de importação | Contrato de API e integração de tela | T001, T003 |
| RF-003, CA-003 | Leitura, validação e persistência integral | Workbook, contrato de API e tela | T001, T002, T003 |
| RF-004, CA-004, CA-005 | Listagens por tipo, escritor XLSX e tela da lista | Workbook e integração de tela | T002, T004 |
| RNF-001, CA-006 | Política administrativa e leitura autenticada | Contrato de API | T001, T004 |
| RNF-002, CA-002, CA-003 | Limites, diagnóstico e estado UI | Workbook e integração de tela | T001, T002, T003 |

## Alternativas e decisões

| Decisão | Alternativas | Escolha | Consequências |
|---|---|---|---|
| Gravação | Requisições individuais ou endpoint em lote | Endpoint em lote | A atomicidade fica garantida no servidor. |
| Processamento do XLSX | Navegador ou upload binário | Navegador com ExcelJS | Reaproveita dependência e limita a API a JSON. |
| Leitura da exportação | Endpoint novo ou listagem por tipo | Reuso da listagem | Inclui atributos de cada categoria sem ampliar permissões. |

## Riscos e mitigação

Arquivos que divergem do modelo geram rejeição antes do envio. O formato numérico e as datas usam valores nativos do Excel, com conversão explícita para datas civis. Proteger o contrato de atomicidade com teste que coloca uma linha inválida depois de uma válida.

## Perguntas abertas

Nenhuma.
