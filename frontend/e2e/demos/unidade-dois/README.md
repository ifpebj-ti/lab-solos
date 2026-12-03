# Demos integradas da Unidade 2

Este runner seleciona seis casos Playwright no projeto dedicado `unidade-dois-demo` e os executa uma vez, em série, contra uma pilha E2E Compose descartável com dados sintéticos. Ele não inicia nem encerra serviços Compose. Cada teste usa o seed E2E e o projeto Compose informado; por isso, o nome do projeto deve ser exclusivo da execução e a pilha precisa estar saudável antes do preflight.

O runner aceita apenas frontend, API e Mailpit em loopback HTTP, exige um projeto chamado `lab-solos-demo-*` e uma versão explícita, e recusa sobrescritas das credenciais sintéticas. Não use produção ou a stack pública. Coordene a execução integrada depois que qualquer outro ensaio Compose terminar.

O host precisa ter as dependências npm do frontend e Chromium do Playwright instalados. O runner não instala pacotes nem baixa navegador.

```powershell
Set-Location frontend
$env:E2E_COMPOSE_PROJECT = 'lab-solos-demo-t004-20261202'
$env:E2E_DEMO_VERSION = '2.9.0'
$env:E2E_BASE_URL = 'http://127.0.0.1:4173'
$env:E2E_API_URL = 'http://127.0.0.1:18080/api'
$env:E2E_SMTP_API_URL = 'http://127.0.0.1:18025'
$env:E2E_SEED_SSH_TARGET = 'ubuntu@192.0.2.10' # substitua pelo usuário/IP da VM de recuperação
$env:E2E_SEED_SSH_KEY = 'C:/caminho/seguro/id_ed25519' # substitua pelo caminho local absoluto da chave
$env:E2E_SEED_SSH_REPO = "/tmp/$env:E2E_COMPOSE_PROJECT"
node e2e/demos/unidade-dois/run.mjs
```

No Container CI, o job `Authentication E2E` sobe a mesma stack descartável com o projeto `lab-solos-demo-ci`, executa este runner depois da suíte `real`/`ui` e publica o manifesto e as capturas em um artefato privado do workflow com retenção de sete dias. O runner continua sem iniciar ou encerrar Compose; o job remove a stack no teardown, mesmo se a execução falhar.

O seed remoto é habilitado apenas quando os três `E2E_SEED_SSH_*` estão presentes. Substitua o endereço de exemplo `192.0.2.10` (faixa reservada para documentação) e o caminho de chave local pelos valores da VM de recuperação. `E2E_SEED_SSH_TARGET` exige `usuario@IPv4` (sem DNS), a chave precisa ser arquivo local absoluto, e `E2E_SEED_SSH_REPO` deve ser exatamente `/tmp/<E2E_COMPOSE_PROJECT>`. O helper envia ao host somente o projeto e cenário sintéticos, usa SSH com `BatchMode=yes` e `StrictHostKeyChecking=yes`, e executa o seed com o mesmo override Compose; a imagem precisa estar disponível no host.

Se as portas locais forem diferentes, ajuste `E2E_BASE_URL`, `E2E_API_URL` e `E2E_SMTP_API_URL`, sempre em loopback. O runner faz somente uma leitura `GET /` para health antes dos testes. Ele não derruba nem remove a pilha ao terminar; a limpeza do projeto descartável fica com o coordenador da execução.

As capturas Playwright são limitadas a screenshot e vídeo; traces e logs brutos não são exportados. O relatório JSON temporário é apagado. O manifesto final permite somente IDs de fluxo, perfis, SHA, versão, status e hashes/tamanhos de imagens/vídeos. Os artefatos gerados ficam em `artifacts/<execução>/` e são ignorados pelo Git até revisão visual e sanitização humana.

## Casos selecionados e limites

| Fluxo                     | Caso real selecionado                                        | Evidência possível                            | Limite conhecido                                                    |
| ------------------------- | ------------------------------------------------------------ | --------------------------------------------- | ------------------------------------------------------------------- |
| Acesso e cadastro         | Aprovação pela interface do Mentor responsável               | UI real, API e persistência; screenshot/vídeo | Um cenário de aprovação, não todo o fluxo de cadastro               |
| Empréstimo e devolução    | Devolução e consulta de autoria                              | UI real, API e persistência; screenshot/vídeo | Um cenário de devolução                                             |
| Materiais e estoque       | Inventário, alertas e acesso móvel                           | UI real, API e persistência; screenshot/vídeo | Não substitui todos os casos de integridade e validade              |
| Consulta e acompanhamento | Mentor abre o perfil do vínculo autorizado e consulta seu histórico | UI real, API e persistência; screenshot/vídeo | O seed não cria empréstimo; a evidência mostra o estado vazio real |
| Equipe e turma            | Mentor consulta sua turma e não vê mentorado de outro Mentor | UI real, API e persistência; screenshot/vídeo | Não cobre aprovação, desativação ou histórico completos             |
| Conta e credenciais       | Login válido e recusa de senha inválida                      | UI real, API e sessão; screenshot/vídeo       | Não demonstra recuperação de senha                                  |

Execute a validação do serializador sem stack com:

```powershell
node --test e2e/demos/unidade-dois/manifest.test.mjs
```

O código de saída zero do runner significa que os seis casos selecionados passaram. A demo de consulta e acompanhamento percorre Minha Turma até o perfil e o histórico do mentorado, com respostas reais da API sobre o vínculo e o histórico vazio do seed sintético. A execução de recuperação [Container CI 46948189290](https://github.com/ifpebj-ti/lab-solos/actions/runs/46948189290) passou os seis fluxos com app 2.9.0; as [capturas e o manifesto inspecionados e versionados](../../../../docs/entregas/unidade-2/evidencias/demo-t004-2026-12-02-ci-46948189290/README.md) estão disponíveis no índice de entrega. Arquivos gerados por execuções locais permanecem ignorados até sua revisão. O runner não inventa nem altera o registro histórico da review semanal de 25/11.
