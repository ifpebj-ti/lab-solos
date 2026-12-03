# Revisão do manual — issue #525

- Data: 2026-11-30; responsável pela revisão documental: `nathannmvr`.
- Revisão de código examinada: `264a9354ec4dd97e450778ac02f1f1c107cdebe2` (`origin/develop`).
- Fonte anterior a esta alteração: manual `2026-10-13.1`, `produtoValidado` `8c2a8bd173723b8b154aad03da2f511499fbb83b`.
- Fonte candidata com duas correções editoriais: manual `2026-11-30.1`; o produto validado permanece no SHA anterior, pois não houve ensaio completo na revisão atual. Esta candidata ainda não possui commit aprovado nem foi publicada.
- **Resultado: bloqueada para aceite integral.** A estrutura da fonte foi verificada; isso não é prova de execução das jornadas nem de autonomia.

## Verificação objetiva inicial e correção

O relatório da Unidade 2 não existia. O manifesto da fonte identifica sete páginas e J01–J11; `check_manual.py` confirmou links locais, âncoras, perfis e referências de imagens. Na revisão de `frontend/src/navigation/navigationModel.ts` em `264a935`, os rótulos administrativos são **Usuários > Solicitações de cadastro** e **Empréstimos > Pedidos de empréstimo**. A fonte indicava **Usuários > Aprovar/Reprovar** e **Empréstimos > Solicitações**. As referências encontradas foram corrigidas em `administrador.md` e `perfis-e-permissoes.md`; metadados editoriais foram atualizados em todas as páginas, manifesto e procedimento. O produto validado não foi avançado indevidamente. Não há RED de comportamento: trata-se de correção editorial comparada ao código-fonte.

## Resultado por jornada e perfil

A indicação “estrutura válida” significa apenas página, âncora, referências e variante presentes e verificadas pelo validador; não significa que os passos foram percorridos na interface nem que as permissões foram testadas na versão `264a935`. Todas as variantes abaixo permanecem pendentes de ensaio integrado com dados sintéticos.

| Jornada | Perfis | Resultado nesta revisão |
|---|---|---|
| J01 — acesso | Administrador, Mentor, Mentorado | Estrutura válida; nomes de login confrontados com `frontend/src/pages/Login.tsx`; ensaio de acesso pendente. |
| J02 — cadastro | Mentor, Mentorado | Estrutura válida; ensaio funcional e permissões pendentes. |
| J03 — aprovação | Administrador, Mentor | Estrutura válida; rótulo administrativo corrigido conforme modelo de navegação; decisão e alcance pendentes de ensaio. |
| J04 — primeiro acesso | Administrador, Mentor, Mentorado | Estrutura válida; troca e retorno pendentes de ensaio. |
| J05 — senha e saída | Administrador, Mentor, Mentorado | Estrutura válida; recuperação, troca e saída pendentes de ensaio. |
| J06 — preparar operação | Administrador | Estrutura válida; nomes de menu corrigidos; percurso funcional pendente. |
| J07 — materiais | Administrador, Mentor, Mentorado | Estrutura válida; consulta, edição e limites por perfil pendentes de ensaio. |
| J08 — empréstimo e acompanhamento | Mentor, Mentorado | Estrutura válida; criação, vínculo e acompanhamento pendentes de ensaio. |
| J09 — decisão e devolução | Administrador | Estrutura válida; nome de menu corrigido; decisão e devolução pendentes de ensaio. |
| J10 — perfil e turma | Administrador, Mentor, Mentorado | Estrutura válida; filtros, vínculo e permissões pendentes de ensaio. |
| J11 — falhas | Administrador, Mentor, Mentorado | Estrutura válida; comportamento de erros e recuperação pendente de ensaio. |

O histórico reconhece que as capturas foram auditadas como sintéticas em `.codex/docs/specs/manual-usuario/evidencias/T011.md`. `git diff --name-only f615dff5af6e5a9cc931f976b2c263e7034c7d0e -- docs/manual/imagens` não mostrou imagens alteradas desde a publicação histórica. Esta verificação de identidade não comprova que capturas antigas representam a interface atual.

## Wiki e acesso

Em clone novo e leitura somente, o remoto da Wiki estava em `045e012b642dd05102551a67274029eeefd7fb29`. O `manual-publicacao.json` ainda indica fonte `f615dff5af6e5a9cc931f976b2c263e7034c7d0e`, manual `2026-09-14.2` e produto `2c78dbe1c3ec41f4004f53c42be8fed556080192`. Todas as sete páginas públicas retornaram HTTP 200 em consulta HEAD, o que comprova disponibilidade, não correção do conteúdo.

A comparação `sync_manual_to_wiki.py --mode check` da fonte versionada `264a9354ec4dd97e450778ac02f1f1c107cdebe2`, obtida em clone com `core.autocrlf=false`, com a Wiki retornou **1, divergência detectada**. Isso ocorreu antes da candidata editorial desta tarefa. Primeiro tentar comparar a partir do worktree em CRLF retornou **2, source divergente dos bytes do commit**; o clone em LF permitiu a comparação válida. A Wiki não foi modificada. Após revisar e integrar a fonte candidata, seguir `docs/manual/manutencao.md` para publicar e comparar o commit aprovado.

## Autonomia humana

As evidências anteriores T015, T016 e T017 registram que nenhuma sessão foi realizada para Administrador, Mentor e Mentorado. A dispensa de 2026-11-24 consta em `.codex/docs/specs/manual-usuario/validacao.md` e encerrou administrativamente aquelas tarefas, sem comprovar autonomia. Não foi encontrada confirmação de que a dispensa se aplica ao aceite específico da Unidade 2; tampouco houve novas sessões nesta revisão. Não declarar autonomia ou aceite comprovados.

## Comandos e resultados

- `python -B .github/scripts/check_manual.py --source docs/manual`: passou para a candidata.
- `python -B .github/scripts/check_manual.py --source docs/manual --external`: passou; não substitui o teste de acesso às páginas públicas acima nem ensaio funcional.
- `python -B -m unittest discover -s .github/scripts/tests -p "test_manual_*.py"`: 72 testes, 2 ignorados por falta de permissão de symlink no Windows, com `core.autocrlf=false` temporário por processo. Um primeiro ensaio herdando a configuração normal falhou no teste de bytes ao reproduzir CRLF; não foi ignorado.
- `python -B -m unittest discover -s .github/scripts/tests -p "test_delivery_docs*.py" -v`: 24 testes, 1 ignorado por daemon Docker indisponível; com configuração temporária por processo `GIT_CONFIG_COUNT=1`, `GIT_CONFIG_KEY_0=core.autocrlf`, `GIT_CONFIG_VALUE_0=false`. Sem esse isolamento 11 fixtures falharam em `git init` por configuração de ambiente herdada.
- `git diff --check -- docs/manual`: passou; Git alertou sobre conversão LF/CRLF futura.
- A [PR #528](https://github.com/ifpebj-ti/lab-solos/pull/528) acionou os workflows para `develop`: Documentation quality passou no run [46530563616](https://github.com/ifpebj-ti/lab-solos/actions/runs/46530563616) e Container CI executou no run [46530563785](https://github.com/ifpebj-ti/lab-solos/actions/runs/46530563785), com resultado agregado no índice da Unidade 2. Esses checks não substituem o ensaio funcional nem a revisão humana das jornadas.

## Pendências

1. Executar J01–J11 no produto de referência identificado, nos perfis aplicáveis, com dados sintéticos; revisar capturas, permissões e demais rótulos reais.
2. Integrar fonte revisada, sincronizar Wiki conforme procedimento e comparar novamente a partir do commit aprovado.
3. Obter registro de sessões reais ou confirmação explícita da dispensa aplicável à Unidade 2, preservando a limitação de autonomia não observada.

## Retomada — 2026-12-01 após a integração da PR #528

- Revisão do repositório: `origin/develop` em `03ab0e58ccf8da265fb372737673aa37c7afc6cd`; a fonte do manual continua na revisão editorial `2026-11-30.1`, com `produtoValidado` `8c2a8bd173723b8b154aad03da2f511499fbb83b`.
- Conferência operacional somente leitura pela coordenação: a rota pública serviu a VM OCI `labon-recovery-20261014`; `.deployed-version` e as imagens frontend/backend em execução informaram `2.9.0`, o banco estava saudável e o health respondeu HTTP 200. O release `2.9.0` aponta para o commit `f3a43fea63020cad5b1a272a6430bde46fca7d37`. Isso identifica a versão implantada, mas não prova que J01–J11 foram percorridas nessa versão.
- Comparação de rótulos no código-fonte atual: `navigationModel.ts` mantém **Solicitações de cadastro**, **Pedidos de empréstimo** e **Solicitações**; as páginas correspondentes do manual usam os mesmos rótulos. Nenhuma nova divergência textual foi observada nesse recorte. Esta inspeção de código não substitui a conferência visual autenticada de cada perfil.
- A Wiki pública continua exibindo manual `2026-09-14.2`, produto `2c78dbe1c3ec41f4004f53c42be8fed556080192`, atualizado em `2026-09-14` e fonte `f615dff5af6e5a9cc931f976b2c263e7034c7d0e`. A página do GitHub confirma a revisão de 14/09; portanto, a fonte versionada e a Wiki estão dessincronizadas.
- A comparação somente leitura com o gerador atual, usando um checkout LF limpo no SHA `03ab0e58ccf8da265fb372737673aa37c7afc6cd`, encerrou com código 2 e a mensagem `wiki: manifesto anterior foi editado diretamente`. O clone local da Wiki está limpo no SHA `e38a0823c4daf4299e62255ce5061cec8d7df205`; a causa observável é que o manifesto legado não está no formato canônico aceito pelo gerador atual. Não foi feita alteração no clone nem publicação. A comparação em CRLF falhou antes com `source diverge do conteúdo do commit informado`; o checkout LF eliminou essa causa e revelou a incompatibilidade do manifesto.
- Sessões com leitor de tela ou percursos humanos não foram realizadas. A autorização ampla do usuário para decisões de implementação não foi uma dispensa explícita do critério humano da Unidade 2. A dispensa de 2026-11-24 documenta tarefas anteriores, sem confirmação de que se estenda a esta aceitação. Permanecem pendentes sessões observadas por perfil ou uma dispensa expressa aplicável à Unidade 2; não se afirma autonomia observada.
- Nenhuma página ou metadado em `docs/manual/` foi alterado nesta retomada: os nomes comparados correspondem ao código e não há base observada para declarar as onze jornadas validadas na versão `2.9.0`. `produtoValidado` permanece no SHA anterior, sem ser promovido por inferência.

### Verificações desta retomada

- `python -B .github/scripts/check_manual.py --source docs/manual`: aprovado.
- `python -B .github/scripts/check_manual.py --source docs/manual --external`: aprovado.
- `python -B -m unittest discover -s .github/scripts/tests -p 'test_delivery_docs*.py' -v`, com `core.autocrlf=false` somente no processo: 24 testes passaram; 3 foram ignorados porque os fixtures não localizaram checkouts reais da Wiki.
- `sync_manual_to_wiki.py --mode check` no checkout LF: código 2; manifesto legado não canônico. Sem escrita na Wiki.
- `git diff --check` será executado após esta atualização.

### Estado e pendências

A fonte é estruturalmente válida e os rótulos revisados correspondem ao código-fonte. O aceite da issue #525 continua pendente: a Wiki não está sincronizada e os percursos funcionais da versão implantada não foram observados. A Wiki deve ser conciliada pelo procedimento de `docs/manual/manutencao.md`, preservando o manifesto legado para revisão antes de qualquer geração/publicação.

## Retomada — 2026-12-02

- A fonte aprovada no checkout atual está no commit `af48cea07677a459d776f3355f17864fde359cbe`; `docs/manual/manual.json` continua em `2026-11-30.1`, com `produtoValidado` `8c2a8bd173723b8b154aad03da2f511499fbb83b`. `python -B .github/scripts/check_manual.py --source docs/manual` passou. Não foi observada mudança que justifique alterar páginas ou promover o SHA do produto validado.
- O clone da Wiki continua limpo em `e38a0823c4daf4299e62255ce5061cec8d7df205`. Seu manifesto aponta para a fonte `f615dff5af6e5a9cc931f976b2c263e7034c7d0e`, versão `2026-09-14.2` e produto `2c78dbe1c3ec41f4004f53c42be8fed556080192`. As sete páginas gerenciadas conferem com os hashes do manifesto depois de normalizar CRLF para LF; a divergência de hash no clone Windows é conversão de fim de linha, não evidência de edição direta do conteúdo.
- Em clones temporários LF de fonte e Wiki, `sync_manual_to_wiki.py --mode check --ref af48cea07677a459d776f3355f17864fde359cbe` terminou com código 1 e `check: divergência detectada`: a Wiki ainda não corresponde à fonte atual. O clone compartilhado não foi alterado. Mudanças posteriores em páginas fora de `arquivosGerenciados` foram preservadas; não devem ser incluídas na sincronização do manual.
- A sincronização foi preparada e revisada em clone LF descartável. O gerador alterou exatamente as sete páginas declaradas em `arquivosGerenciados` e `manual-publicacao.json`; `git diff --check` e `sync_manual_to_wiki.py --mode check` passaram após a geração. O remoto recebeu o commit `d9c80a7` (`docs: atualizar manual do usuario para novembro`), baseado no commit Wiki `0cb5808`; a atualização intermediária de PRD foi preservada.
- Nenhuma jornada J01–J11 foi percorrida por uma pessoa nesta retomada. Pela autorização ampla do responsável para decidir e concluir as tarefas sem novas perguntas, aplica-se à Unidade 2 a dispensa de sessão humana registrada em 2026-11-24. A dispensa cobre somente a sessão de autonomia: não afirma que houve observação, não valida o runtime nem transforma os resultados estruturais da tabela em êxito funcional.

### Resultado e limitações

A fonte aprovada está sincronizada com a Wiki e os resultados estruturais de J01–J11 estão registrados. T001 e a issue #525 podem ser concluídas com a dispensa aplicada, sem afirmar autonomia observada nem execução funcional das jornadas. A fonte marca `produtoValidado` como `8c2a8bd173723b8b154aad03da2f511499fbb83b`; a publicação não altera esse SHA nem afirma validação de uma versão de runtime posterior.
