# Operação: preparação e retomada de releases

- Issue: [#523](https://github.com/ifpebj-ti/lab-solos/issues/523).
- Revisão do procedimento: 2026-11-30.
- Fontes: [PRD](prd.md), [especificação técnica](techspec.md), [diagnóstico da release 2.8.1](evidencias/T001.md), `.github/workflows/container-release.yml` e os scripts de preparação e publicação.

## Pré-condições e limites

A `Container Release` inicia após merge de PR em `main` ou por `workflow_dispatch`, e serializa as publicações. O fluxo de contribuição do projeto passa por PR para `develop`; a integração posterior com `main` define a revisão de publicação. O acionamento e a retomada exigem acesso autorizado a Actions, ao repositório e ao GHCR. No workflow, `prepare` lê conteúdo e Actions; `finalize-release` lê Actions e escreve conteúdo e pacotes. Não copie tokens, variáveis secretas ou saídas de autenticação para evidências.

Confira a versão, o SHA selecionado, a revisão de conteúdo, permissões e o estado dos canais antes de iniciar. Não mova nem regrave tags existentes. Uma reversão do workflow pelo Git não desfaz tags, releases ou imagens já publicadas. Execute testes em ambiente isolado e não use uma versão real como ensaio sem verificar seus efeitos externos.

## Preparar e revisar o changelog

1. Em uma branch de contribuição baseada em `develop`, escreva as entradas de `## Não publicado` em `CHANGELOG.md`, incluindo referências reais às issues e aos PRs. Escolha a versão SemVer canônica e a data ISO da entrega.
2. Após substituir os valores do exemplo por uma versão e data apropriadas, execute na raiz do repositório:

   ```bash
   python .github/scripts/prepare_release_changelog.py --changelog CHANGELOG.md --version 3.0.0 --date 2026-11-30
   git diff -- CHANGELOG.md
   ```

   O script altera o arquivo local de forma atômica: preserva as entradas e referências na seção versionada, deixa `Não publicado` disponível e recusa versão duplicada, data ou versão inválida, seção inexistente, duplicada ou vazia. Uma segunda execução para a mesma versão falha sem alterar o arquivo; não a trate como instrução para remover o cabeçalho existente.
3. Revise as entradas, data, links e diff em PR para `develop`; registre o resultado da revisão real. Integre o changelog na revisão que será publicada **antes** da criação de tag e release. Não crie commit de changelog após a publicação para representar o mesmo SHA.
4. Após a revisão estar integrada ao commit de publicação, o validador também pode ser executado com a versão e o SHA completos reais. Para examinar um commit sem alterar o checkout, extraia seu `CHANGELOG.md` para um arquivo temporário e aponte `--changelog` para ele:

   ```bash
   git show <SHA_COMPLETO>:CHANGELOG.md > /tmp/labon-release-changelog.md
   python .github/scripts/check_release_changelog.py --version <VERSAO> --sha <SHA_COMPLETO> --changelog /tmp/labon-release-changelog.md
   ```

   Substitua os marcadores sem os sinais `<` e `>`; use somente arquivo temporário que não contenha informação sensível. A validação local de cabeçalho não publica uma versão nem demonstra que todos os canais externos coincidem.

## Primeira execução

1. Confirme que a revisão efetivamente destinada a `main` contém o changelog revisado e as alterações do workflow; verifique a versão e o tipo de mudança conforme a descrição do PR. No despacho manual, a entrada `version` é obrigatória e precisa ser SemVer canônica. Consulte as pré-condições e restrições do próprio workflow antes de acioná-lo.
2. Acompanhe o run e guarde seu ID e tentativa, evento, versão e SHA. Verifique `prepare`, construção e varredura, promoção e `finalize-release`. Consulte o sumário e os artefatos de intenção e prova; confirme revisão e digests dos componentes, tag e release. Inspeção de sucesso dos jobs não substitui essa conferência de identidade.
3. Registre links, resultados e limitações sem dados sensíveis. Uma publicação real e uma retomada real da implementação corrigida ainda exigem evidências próprias; os testes locais simulam contratos e não comprovam uma publicação externa.

## Falha e retomada

Para inspecionar uma execução sem alterá-la, substitua `RUN_ID` e `TENTATIVA` por números reais:

```bash
gh run view RUN_ID --attempt TENTATIVA
gh run view RUN_ID --attempt TENTATIVA --log-failed
gh api repos/ifpebj-ti/lab-solos/actions/runs/RUN_ID/artifacts --paginate
```

Compare nome, ID, expiração e tentativa dos artefatos `release-intent-N` e `release-proof-N` do mesmo run; confira a identidade da intenção e prova com os outputs de `prepare` e o SHA/versão esperados. A recuperação implementada busca por run, seleciona o artefato retido de tentativa disponível mais recente até a tentativa atual e recusa duplicidade, expiração, arquivo ausente ou identidade divergente. Se o produtor não foi reexecutado, seu artefato pode pertencer a uma tentativa anterior à do consumidor. A reexecução completa restaura a intenção anterior e a prova quando disponível; a retomada parcial pode reutilizar os jobs bem-sucedidos e suas saídas. A validação de prova e dos canais ocorre antes de novas escritas.

Antes de retomar, investigue o primeiro passo que falhou e se há publicação parcial. Se a intenção/prova estiver ausente, expirada, ambígua ou divergente, ou se uma consulta for inconclusiva, interrompa a operação e preserve os registros. Não fabrique intenção nem interprete 404 ou erro de permissão como autorização para criar release. Tags ou digests conflitantes exigem investigação; não regrave tags para forçar uma retomada.

Quando as pré-condições estiverem satisfeitas e o operador estiver autorizado, use a interface do Actions ou `gh run rerun RUN_ID --failed` para reexecutar somente jobs falhos; para reexecutar o conjunto inteiro, a interface ou `gh run rerun RUN_ID` executa uma nova tentativa. Confirme primeiro qual revisão do workflow pertence ao run: reexecutar uma execução antiga usa sua configuração histórica e não aplica automaticamente alterações posteriores. Monitore a nova tentativa e confira novamente todos os canais. Reexecução não deve ser usada como substituto de diagnóstico ou como meio de alterar uma tag existente.

## Diagnóstico conhecido de 2.8.1

No [run 46497768142](https://github.com/ifpebj-ti/lab-solos/actions/runs/46497768142), a primeira tentativa falhou com HTTP 404 na verificação/publicação do rascunho; o log não identifica com segurança qual chamada ou causa. Na segunda, o consumidor procurou `release-intent-2`, enquanto os produtores bem-sucedidos haviam persistido `release-intent-1` e `release-proof-1`. A consulta posterior à release publicada não demonstra quem a publicou nem comprova a verificação final da primeira tentativa. Detalhes, horários e comandos estão em [T001](evidencias/T001.md). Não afirmar que a correção da origem do artefato resolveu o 404: ele ainda requer reprodução e diagnóstico próprios.

## Verificações antes de integrar

Na raiz do repositório:

```bash
python .github/scripts/prepare_release_changelog.py --help
python -m unittest discover -s .github/scripts/tests -p 'test_prepare_release_changelog.py' -v
python -m unittest discover -s .github/scripts/tests -p 'test_release_publication_sequence.py' -v
python -m unittest discover -s .github/scripts/tests -p 'test_container_release_workflow.py' -v
python -m unittest discover -s .github/scripts/tests -p 'test_*.py' -v
actionlint .github/workflows/container-ci.yml .github/workflows/container-release.yml
```

As suítes de workflow requerem as dependências Python usadas na CI, incluindo PyYAML; `actionlint` precisa estar instalado. A `Container CI` executa a descoberta Python e o actionlint em PR para `develop`. A `Container Release` efetiva ocorre após merge em `main` ou despacho, portanto não é um gate de publicação real pré-merge. Se uma ferramenta ou dependência local estiver ausente, registre a lacuna e consulte a execução correspondente da CI; não declare a validação remota aprovada sem observá-la.
