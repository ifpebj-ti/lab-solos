# PRD — Importação e exportação de planilhas de materiais

- Status: aprovado para especificação
- Responsável: Nathan Maciel
- Atualizado em: 2026-12-03
- Validação de descoberta: confirmada
- Issue: [#532](https://github.com/ifpebj-ti/lab-solos/issues/532)

## Contexto e problema

O LabOn cadastra químicos, vidrarias e outros materiais em abas próprias. Quem mantém os dados em planilhas precisa digitá-los novamente, item por item. A lista de materiais precisa disponibilizar um arquivo único para a consulta do catálogo com os campos de cada categoria.

## Objetivo e métricas de sucesso

Permitir que um administrador cadastre vários materiais da mesma categoria em uma operação. Disponibilizar a quem consulta o catálogo um arquivo com as três categorias. Os seis critérios da issue serão medidos pelo conteúdo dos arquivos, pelos registros gravados e pelas mensagens apresentadas ao usuário.

## Usuários e jornadas

- Administrador baixa o modelo da aba, preenche o arquivo e importa pela mesma aba de Adicionar Bens.
- Usuário autenticado que pode consultar o catálogo baixa a planilha na lista de materiais, independentemente dos filtros em uso.

## Escopo

### Incluído

Modelos preenchíveis em XLSX, importação integral por categoria e exportação do catálogo ativo em um único XLSX.

### Fora de escopo

Edição ou deduplicação de materiais por planilha, importação simultânea de várias categorias, importação de CSV ou XLS, exportação de histórico de empréstimos e de materiais desativados.

## Requisitos funcionais

- RF-001 — Cada aba de Adicionar Bens oferece **Baixar planilha modelo**, com as colunas, a ordem e formatos do respectivo cadastro.
- RF-002 — Cada aba oferece **Importar planilha**. Um modelo válido cadastra todos os materiais na categoria correspondente e respeita as regras do cadastro, inclusive a confirmação de validade vencida de químicos.
- RF-003 — Uma planilha incompatível ou uma linha inválida impede a gravação do lote inteiro. Erros de dados identificam a linha e a coluna a corrigir.
- RF-004 — **Exportar para planilha** baixa o catálogo ativo em um XLSX com as abas Químicos, Vidrarias e Outros, nessa ordem. Todas as abas mantêm os cabeçalhos, a ordem das colunas e os formatos dos modelos, inclusive quando vazias.

## Requisitos não funcionais

- RNF-001 — A importação exige a mesma permissão administrativa do cadastro. A exportação exige acesso à lista de materiais.
- RNF-002 — A importação apresenta o resultado na tela e informa quando o arquivo ou o lote excede o limite aceito.

## Critérios de aceitação

### CA-001 — Modelo por categoria (RF-001)

- Dado o cadastro aberto em uma das três abas
- Quando a pessoa baixa o modelo
- Então recebe um XLSX preenchível com o nome da categoria, cabeçalhos e formatos próprios do cadastro.

### CA-002 — Importação válida (RF-002, RNF-002)

- Dado um modelo preenchido com materiais válidos
- Quando um administrador o importa na aba correspondente
- Então a tela confirma o total criado e todos os materiais aparecem no catálogo na categoria correta.

### CA-003 — Rejeição integral com diagnóstico (RF-002, RF-003, RNF-002)

- Dado um arquivo incompatível, um modelo de outra categoria, um lote acima do limite ou um modelo com dados inválidos
- Quando o administrador o importa
- Então a tela explica o problema, informa linha e campo para cada erro de dados e o catálogo permanece sem itens desse lote.
- Dado um químico vencido
- Quando a data registrada ainda precisa de confirmação
- Então a tela identifica a linha e a data, solicita confirmação explícita e grava o lote inteiro somente se a validação final passar.

### CA-004 — Exportação consolidada (RF-004)

- Dado um catálogo com materiais em várias categorias
- Quando a pessoa escolhe **Exportar para planilha**, com ou sem filtro ativo
- Então baixa um único XLSX com exatamente as abas Químicos, Vidrarias e Outros, nessa ordem, com os registros das categorias correspondentes.

### CA-005 — Equivalência dos formatos e abas vazias (RF-001, RF-004)

- Dado que uma categoria do catálogo está vazia
- Quando a planilha é exportada
- Então a aba continua no arquivo com os cabeçalhos, a ordem e os formatos do respectivo modelo. Nas categorias preenchidas, números e datas são gravados como valores do Excel e campos de texto preservam o conteúdo.

### CA-006 — Permissões (RNF-001)

- Dado um visitante ou uma pessoa sem permissão de cadastro
- Quando tenta importar
- Então o sistema recusa a operação. O usuário autenticado com acesso ao catálogo pode exportar.

## Estratégia de validação

Testar a leitura dos três modelos, valores inválidos, incompatibilidade de categoria, importação atômica, confirmação de validade, autorização e a estrutura da exportação por reabertura do XLSX. Testar também os botões e as mensagens nas telas do fluxo.

## Dependências e riscos

A importação depende das regras vigentes do cadastro. Arquivos corrompidos e colunas reordenadas podem gerar erros de leitura. A interface orienta o uso do modelo correspondente.

## Suposições

A exportação tem o mesmo escopo do catálogo ativo e inclui todas as páginas de cada categoria. Um arquivo de exportação fornece a mesma estrutura de colunas que o modelo. A reimportação continua sujeita às regras atuais do cadastro.

## Perguntas abertas

Nenhuma.

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta confirmada | Impacto |
|---|---|---|---|
| Tratamento de lote com linha inválida | Rejeitar o lote inteiro e indicar linha e campo | Rejeitar o lote inteiro e indicar linha e campo | A pessoa corrige o arquivo e repete a operação sem precisar reconciliar registros já inseridos. |
