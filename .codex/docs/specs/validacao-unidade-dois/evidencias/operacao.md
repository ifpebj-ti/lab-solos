# Evidência operacional — issue #526, tarefa T003

- Data: 2026-11-30, verificações repetidas até 21:12 UTC−03:00.
- Operador: `nathannmvr`; revisão documental do repositório em `264a9354ec4dd97e450778ac02f1f1c107cdebe2`.
- Resultado: **parcial; critérios de ensaio e evidência de operação não atendidos**.

## Verificação inicial

O arquivo desta evidência não existia. O guia `infra/oci/README.md` continha comandos de deploy e diagnóstico, mas o ensaio da Unidade 2, o estado dos serviços e a leitura de logs não estavam comprovados por este levantamento. Trata-se de verificação documental, não de teste de comportamento com RED/GREEN.

## Verificações realizadas

| Verificação | Resultado | Limitação |
|---|---|---|
| `curl.exe -sS -o NUL -w "HTTP %{http_code}\n" --max-time 15 https://labon.nmvr.me/api/System/health` | HTTP 200 | Resposta pública não identifica release, instância, banco ou resultado funcional. |
| Mesmo comando para `https://labon.nmvr.me/` | HTTP 200 | Resposta HTTP não comprova jornada integrada. |
| SSH com chave local e verificação de host para `ubuntu@labon.nmvr.me`, limite de conexão de 12 s | Tempo de conexão esgotado na porta 22 | Não foi possível consultar versão, serviços ou logs; não se conclui que a VM esteja indisponível. |
| `docker info --format '{{.ServerVersion}}'` | Não conectou ao daemon Docker Desktop local | Nenhum ambiente de ensaio preparado foi identificado; não houve deploy ou reinício. |
| `oci --version` | 3.94.0 | CLI disponível não equivale a acesso operacional validado. |
| Configuração do perfil OCI e arquivo de chave | O perfil `[DEFAULT]` aponta para uma chave privada existente e criptografada, mas não define `pass_phrase`; não há variável `OCI_CLI_*` nem agente SSH ativo | Sem a frase secreta não foi possível comprovar autenticação pela CLI; nenhum comando de alteração foi enviado. |
| `oci os ns get --connection-timeout 5 --read-timeout 5 --no-retry` e `oci iam region list` com limites de tempo | Não retornaram resultado utilizável | Não confirma falha da API OCI nem acesso ao console. |
| `ssh -o BatchMode=yes -o ConnectTimeout=8 ubuntu@labon.nmvr.me true` | Tempo esgotado na porta 22 | Não foi possível consultar a VM; não se conclui que esteja indisponível. |
| `ssh -i ~/.ssh/labon_oci_ed25519_20261014 -o BatchMode=yes -o ConnectTimeout=8 -o StrictHostKeyChecking=yes ubuntu@labon.nmvr.me true` | Tempo esgotado na porta 22 antes da autenticação | A chave dedicada foi selecionada explicitamente; não foi possível consultar a VM. |

Nenhum comando de alteração foi enviado à produção. Não foram coletados valores de configuração, logs, credenciais ou dados pessoais. O Project #41 foi sincronizado com `In Progress`, e a issue foi atribuída ao usuário autenticado; a issue permanece aberta.

## Pendências para conclusão

1. Restabelecer um caminho autorizado de operação e registrar acesso à VM e ao console OCI sem expor identificadores ou credenciais.
2. Identificar ambiente preparado isolado e registrar versão, serviços, saúde, deploy, reinício e demonstração integrada com dados sintéticos, conforme roteiro do guia.
3. Consultar produção somente em leitura: versão, estado dos serviços e acesso a logs; registrar resumo sanitizado, sem saída bruta.
4. Confirmar o critério de painel com a avaliação e registrar ferramenta e evidência. SSH/Compose não comprova por si só que um painel específico foi aceito.

Até obter essas evidências, a tarefa permanece bloqueada; o HTTP 200 não representa aceite do ensaio.

## Validação documental

- `git diff --check -- infra/oci/README.md`: passou.
- `python -m unittest discover -s .github/scripts/tests -p "test_delivery_docs*.py" -v`: 24 testes, 11 erros ao executar `git init` em repositórios temporários e um teste ignorado por daemon Docker indisponível. A falha ocorreu na preparação das fixtures; não comprova regressão no guia. O workflow `documentation-quality.yml` é acionado em pull requests para `develop`.

## Retomada da verificação em 2026-12-01

- Horário: verificações complementares até 04:46 UTC−03:00.
- Repositório: `ifpebj-ti/lab-solos`; revisão local de trabalho da PR #528.
- Verificação objetiva inicial: o registro anterior cobria somente 30/11; não havia evidência de uma nova tentativa em 01/12. Os critérios operacionais continuavam sem confirmação atual.
- Project #41: item #526 encontrado como `In Progress`, atribuído a `nathannmvr`; status persistido antes da verificação.

| Verificação somente de leitura | Resultado atual | Limitação |
|---|---|---|
| `oci --version` | OCI CLI 3.94.0 | Presença do executável não comprova autenticação ou alcance da API. |
| `oci os ns get --profile DEFAULT --connection-timeout 5 --read-timeout 5 --no-retry` | No PowerShell, falhou no preflight local ao carregar `Get-Acl` de `Microsoft.PowerShell.Security`; não houve resposta com namespace. O processo permaneceu ativo por mais de 35 s e foi interrompido. Após `Import-Module Microsoft.PowerShell.Security`, a chamada ficou sem saída por mais de 20 s e foi interrompida. Em `cmd.exe`, também ficou sem saída por mais de 20 s e foi interrompida com código 1. | As falhas ocorreram antes de confirmar autenticação ou conectividade da API; não são evidência de indisponibilidade OCI. Nenhum comando de alteração foi enviado. |
| SSH em modo não interativo com chave local, `StrictHostKeyChecking=yes` e `ConnectTimeout=8` para `ubuntu@labon.nmvr.me` | Conexão expirou na porta 22 (exit 255). | Não chegou à autenticação da chave; não permite concluir que a VM esteja indisponível. |
| SSH em PowerShell com perfil carregado, `BatchMode=yes`, `StrictHostKeyChecking=yes` e `ConnectTimeout=8` para `ubuntu@labon.nmvr.me` | Exit 255; não houve conexão. | A consulta não chegou à autenticação, e nenhuma ação remota foi executada. |
| `docker version --format '{{.Server.Version}}'` | Não conectou ao daemon Docker Desktop local; o endpoint `npipe://./pipe/dockerDesktopLinuxEngine` não existe. | Nenhum ambiente controlado de ensaio foi identificado; deploy e reinício não foram executados. |
| GET de `https://labon.nmvr.me/api/System/health`, limite de 15 s, corpo descartado | Timeout após 15 s (HTTP 000; curl 28). | O HTTP 200 observado em 30/11 não foi confirmado nesta tentativa; nenhum status de produção pode ser inferido. |

Nenhum deploy, reinício ou alteração de produção foi realizado. Não foram coletados valores de configuração, saídas brutas, segredos, logs ou dados pessoais. A tarefa permanece bloqueada por dois pré-requisitos acionáveis: corrigir o preflight local de ACL/configuração da CLI OCI e restaurar um caminho SSH verificável; depois, identificar um ambiente isolado com daemon disponível para o ensaio. A versão implantada, serviços, leitura de logs e critério de painel continuam sem evidência.

### Validação documental desta retomada

- `git diff --check -- infra/oci/README.md .codex/docs/specs/validacao-unidade-dois/evidencias/operacao.md`: passou.
- Primeira execução de `python -B -m unittest discover -s .github/scripts/tests -p 'test_delivery_docs*.py' -v`, sem ajuste de configuração Git: 24 testes, 11 erros em `git init` das fixtures e 1 skip por daemon Docker indisponível.
- Reexecução com configuração temporária apenas para o processo (`GIT_CONFIG_COUNT=1`, `GIT_CONFIG_KEY_0=core.autocrlf`, `GIT_CONFIG_VALUE_0=false`): 24 testes executados, 23 aprovados e 1 skip por daemon Docker indisponível.
- `git diff --check -- infra/oci/README.md .codex/docs/specs/validacao-unidade-dois/evidencias/operacao.md .codex/docs/specs/validacao-unidade-dois/tasks.md`: passou.
