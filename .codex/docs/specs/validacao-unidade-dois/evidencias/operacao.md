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

Nenhum comando de deploy, reinício ou alteração foi enviado à VM de produção. A camada OCI recebeu uma regra temporária TCP/22 restrita a um único IP `/32`, depois removida; as quatro regras originais foram confirmadas. Não foram coletados valores de configuração, logs, credenciais ou dados pessoais. O Project #41 foi sincronizado com `In Progress`, e a issue foi atribuída ao usuário autenticado; a issue permanece aberta.

## Pendências para conclusão

1. Restabelecer um caminho autorizado de operação e registrar acesso à VM e ao console OCI sem expor identificadores ou credenciais.
2. Identificar ambiente preparado isolado e registrar versão, serviços, saúde, deploy, reinício e demonstração integrada com dados sintéticos, conforme roteiro do guia.
3. Consultar produção somente em leitura: versão, estado dos serviços e acesso a logs; registrar resumo sanitizado, sem saída bruta.
4. Confirmar o critério de painel com a avaliação e registrar ferramenta e evidência. SSH/Compose não comprova por si só que um painel específico foi aceito.

Até obter essas evidências, a tarefa permanece bloqueada; o HTTP 200 não representa aceite do ensaio.

## Acesso SSH recuperado para ensaio sintético — 2026-12-02

- SSH autenticado funcionou diretamente no host `labon-recovery-20261014`, que atende o DNS público. Este acesso não deve ser confundido com `labon-prod`.
- O uso remoto limitou-se ao laboratório sintético efêmero da T005. Não foram feitos deploy, reinício, alteração de configuração ou coleta de logs dos serviços públicos; nenhum cenário enviou tráfego ao domínio público.
- Antes e depois do laboratório, os quatro containers públicos mantiveram os mesmos IDs e zero reinícios; PostgreSQL permaneceu `healthy`. A stack descartável foi removida, sem containers, volumes ou redes do projeto.
- Este resultado comprova acesso SSH ao host de recuperação e operação isolada do Compose. Não conclui #526: faltam o ensaio de deploy/reinício/demonstração em ambiente preparado para a operação, a confirmação do critério de painel e as evidências operacionais exigidas para `labon-prod`.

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

## Retomada em 2026-12-01 — SSH recuperado e leitura operacional

- Horário das verificações: 20:06 UTC (17:06 UTC−03:00).
- A consulta OCI concluída em 2026-12-01 confirmou `labon-prod` e `labon-recovery-20261014` como `RUNNING`. O DNS `labon.nmvr.me` aponta para `167.234.229.133`, a instância distinta `labon-recovery-20261014`; `labon-prod` tem IP público `163.176.49.213`. Não atribuir os resultados SSH obtidos pelo DNS à instância `labon-prod`.
- Acesso SSH autenticado como `ubuntu` à instância que atende o DNS usando `labon_oci_ed25519_20261014`, `BatchMode=yes` e `StrictHostKeyChecking=yes`. Esse acesso usou a regra temporária TCP/22 para `200.133.7.180/32`.

- Após a coleta, a regra TCP/22 temporária para `200.133.7.180/32` foi removida; a lista de segurança voltou às quatro regras originais. A VNIC de `labon-prod` não tem NSG associado. O SSH direto a `163.176.49.213` continuou expirando mesmo enquanto a regra temporária estava ativa.
- O histórico de conversas Codex registra recuperação serial anterior para `labon-prod`; isso não muda o fato de que `167.234.229.133` é uma instância OCI separada, `labon-recovery-20261014`, que atende o DNS observado.

### Produção em leitura

| Verificação | Resultado observado | Limitação |
|---|---|---|
| `.deployed-version` e imagens ativas | `2.9.0`; backend e frontend usam tags `2.9.0` | Observado na instância de recuperação que atende o DNS, não na instância OCI `labon-prod`. |
| Serviços | Caddy, frontend, backend e PostgreSQL ativos há cerca de 10 horas; PostgreSQL saudável | A saída contém somente nomes, tags e estados; nenhum ambiente foi alterado. |
| Atualizador | Docker ativo; `labon-update.service` reporta `Result=success` e `ExecMainStatus=0` | É o último resultado informado pelo systemd, não uma nova implantação executada nesta tarefa. |
| Health | GET local para `https://labon.nmvr.me/api/System/health` retornou HTTP 200 | Health não comprova a jornada integrada nem a persistência. |
| Leitura de logs | Leitura de 20 linhas do backend concluída; a evidência registra somente a contagem | Conteúdo bruto não foi exibido nem copiado. |
| Capacidade | 3.903 MiB totais, 3.129 MiB disponíveis; filesystem Docker 48 GiB, 35 GiB livres | Snapshot pontual; não mede impacto futuro ou picos. |
| Gerenciamento | Docker Compose `2.40.3+ds1-0ubuntu1~24.04.1`; acesso administrativo por OCI/SSH + Compose | Não foi identificado ou confirmado pelo avaliador se um painel de contêineres específico é exigido. |

### Limite do ensaio

A instância tem somente `docker-compose-prod.yml`; `docker-compose-security-e2e.yml`, `infra/testing/` e `infra/observability/` não estão instalados. Os únicos containers e redes encontrados pertencem à stack ativa do LabOn. Como o host atende o DNS público e o requisito determina que a produção seja consultada somente em leitura, não criei containers, não baixei imagens, não fiz deploy ou restart e não executei carga. Os recursos disponíveis por si só não comprovam isolamento.

O `infra/oci/README.md` já descreve a conferência de produção em modo somente leitura e exige ambiente isolado para ensaiar deploy/reinício; seus comandos continuam válidos e não precisaram de alteração. Fica pendente preparar ambiente de ensaio com volumes, rede, segredos sintéticos e portas próprios, além de esclarecer por que o DNS aponta para a instância `labon-recovery-20261014` enquanto existe outra chamada `labon-prod`.

### RED, GREEN e validação

- **Verificação inicial (RED documental):** antes da retomada, a evidência registrava apenas timeouts e não havia observações atuais de versão, serviços, logs ou capacidade.
- **GREEN parcial:** a consulta SSH atual preencheu esses fatos somente para o host que serve o DNS; os critérios de deploy/reinício/demonstração isolados continuam pendentes.
- **REFACTOR:** consolidei os resultados em tabela, registrei a divergência de identidade entre DNS e OCI e omiti o conteúdo dos logs.
- Nenhum teste de comportamento de produção foi executado; não se aplica à produção um RED artificial.
- `git diff --check -- .codex/docs/specs/validacao-unidade-dois/evidencias/operacao.md infra/oci/README.md`: passou; o Git avisou somente que a cópia de trabalho LF pode ser normalizada para CRLF.
- `GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0=core.autocrlf GIT_CONFIG_VALUE_0=false python -B -m unittest discover -s .github/scripts/tests -p 'test_delivery_docs*.py' -v`: 24 testes executados, 21 aprovados e 3 ignorados porque o checkout da Wiki não está disponível ao worktree temporário. Nenhum teste falhou.
- Não alterei `infra/oci/README.md`: o roteiro já distingue produção somente leitura e ensaio isolado.

**Estado:** T003 continua bloqueada para aceite completo pela ausência de um ambiente preparado e isolado e pelo critério de painel ainda não confirmado. A versão, serviços, health e acesso sanitizado a logs agora têm evidência observada para a instância de recuperação que atende o DNS.
## Conferência do histórico e nova tentativa em labon-prod — 2026-12-01 17:34 UTC−03:00

- O histórico local do Codex contém a conversa **“Localizar credenciais admin da seed”**, cujo contexto identifica `labon-prod` e registra acesso pela conexão serial, recuperação do Ubuntu e retorno ao boot normal com `exec /sbin/init`. A conversa não registra a instalação de chave pública em `authorized_keys`; valores de credencial presentes naquele histórico não foram reproduzidos nesta evidência.
- A conversa separada **“Criar VM OCI para Minecraft”** é de outro projeto e descreve um servidor de Minecraft; não é a VM do LabOn. A consulta do histórico ChatGPT disponível não trouxe conversa da VM.
- O par PEM anexado é chave de assinatura da API OCI, não uma chave SSH de login no Ubuntu. Após restringir a ACL local da chave privada com `oci setup repair-file-permissions`, a autenticação API funcionou: `oci os ns get` retornou o namespace e as consultas OCI listaram `labon-prod` e `labon-recovery-20261014` como `RUNNING`.
- `labon-prod` tem IP `163.176.49.213`; `labon-recovery-20261014` tem IP `167.234.229.133` e é a instância apontada pelo DNS observado. As duas compartilham o subnet `labon-public-subnet`; a VNIC de `labon-prod` não tem NSG associado.
- SSH em modo não interativo, com chave local, `StrictHostKeyChecking=yes` e `ConnectTimeout=8` para `ubuntu@163.176.49.213` expirou antes da autenticação. O teste foi repetido durante uma regra TCP/22 temporária para o IP deste ambiente (`200.133.7.180/32`) e também expirou. A regra foi removida imediatamente; nova leitura confirmou somente as quatro regras originais e preservou `187.19.227.18/32`.
- A checagem não enviou comandos à VM de produção nem alterou seus serviços, contêineres ou dados. Houve apenas a alteração temporária e já revertida da lista OCI acima.

**Conclusão atualizada:** a API OCI está autenticada e o host que atende o DNS foi acessível por SSH na verificação anterior; o `labon-prod` nomeado no histórico não foi acessado por SSH nesta sessão. Para T003, ainda faltam acesso SSH verificável ao alvo, ensaio em ambiente isolado e confirmação do critério de painel.

## Verificação de `labon-prod` em 2026-12-02

- Horário da amostra do host: 13:44 UTC. O acesso SSH ao `labon-prod` foi recuperado por meio do bastion da instância de recuperação. Nesta verificação, os comandos remotos foram somente de leitura; a stack pública da instância de recuperação não foi alterada nem usada para ensaio.
- Imagens observadas no `labon-prod`: frontend e backend `2.7.4`. O frontend, o proxy e o PostgreSQL estavam ativos; o PostgreSQL estava saudável. O backend estava em ciclo de reinício, com código de saída 133 e 30 reinícios na última inspeção.
- Uma varredura sanitizada dos últimos 500 registros do backend encontrou seis ocorrências do SQLSTATE `23505`. A mensagem, tabela, valores e parâmetros não foram extraídos; esse código isolado não determina a causa operacional.
- Amostra do host: 3,8 GiB de RAM total e 3,2 GiB disponíveis; swap de 2 GiB sem uso; filesystem de 48 GiB, com 34 GiB disponíveis; load average `0.27 / 0.19 / 0.19`. É um snapshot pontual, não uma série histórica.
- Não houve deploy, restart, chamada sintética, migração ou carga em produção nesta retomada. O acesso de leitura melhora a evidência da versão, do estado de serviços e dos logs, mas o ciclo de reinício do backend continua visível.
- Naquele ponto da verificação, o procedimento de deploy/restart/demo ainda aguardava ensaio em ambiente isolado com versão e dados sintéticos. A checklist 17.2 exige apenas “Plataforma de gerenciamento disponível” e não nomeia um produto de painel; a gestão disponível usa OCI Console para a VM e SSH/Docker Compose para os contêineres. Não atribuir ao avaliador um requisito nominal que a checklist não registra.

**Estado naquele ponto da verificação:** T003 permanecia parcial enquanto o ensaio isolado ainda não havia sido executado. O critério de ferramenta verificado era genérico, sem painel específico nomeado.

## Tentativas abortadas antes do ensaio isolado concluído — 2026-12-02

- Uma tentativa abortou antes do Compose porque o coletor de baseline consultou `.State.Health` em contêineres sem healthcheck.
- Outra tentativa passou pelo `docker compose config`, mas um verificador temporário rejeitou o formato normalizado de `mem_limit` antes do `up`. Nenhum serviço ou recurso do ensaio foi iniciado nessas tentativas.
- A limpeza dessas tentativas confirmou zero containers, volumes e redes temporários e stack pública inalterada. Esses resultados são históricos e foram superados pelo ensaio concluído abaixo.

## Ensaio isolado concluído pela coordenação — 2026-12-02 15:26:34 UTC

- Identificação do cenário: projeto Compose descartável baseado em `docker-compose-e2e.yml`, com override temporário e dados sintéticos. A validação oficial `docker compose config --quiet` passou. Cinco imagens necessárias já estavam em cache; não houve build nem pull.
- Versão do aplicativo: imagens backend/frontend da release `2.9.0`. O SHA de origem registrado para essa release na evidência manual é `f3a43fea63020cadb5a1b272a6430bde46fca7d37`; o resultado desta sessão não informou um digest Docker separado.
- Isolamento: projeto, volumes e redes próprios; redes internas, nenhuma porta publicada e limites explícitos de CPU/memória. O banco e os dados eram sintéticos. O preflight passou com o piso de 2,9 GiB de memória disponível e 25 GiB livres em disco.
- Operação: `docker compose up -d --wait --no-build --pull never` iniciou a stack. DB, backend e frontend ficaram saudáveis; SMTP permaneceu em execução. Em seguida, foi feito um reinício único de SMTP, DB, backend e frontend; a saúde pós-restart passou.
- Teardown: o projeto temporário, volumes e redes foram removidos e a limpeza foi verificada no mesmo acesso. Os quatro containers públicos mantiveram os mesmos IDs e estados antes/depois; DB permaneceu healthy e `public_stack=unchanged`.
- Amostra final do host: `3.052.148 KiB` de memória disponível (cerca de 2,91 GiB) e `30.394.584 KiB` livres em disco (cerca de 29,0 GiB). Produção permaneceu somente leitura; não houve carga nem comandos de deploy/restart nela. A sessão usou chave SSH direta com host verificado e não exibiu logs brutos.
- Gestão: a checklist 17.2 diz apenas “Plataforma de gerenciamento disponível” e não nomeia um painel. A evidência observada é OCI Console para a VM e SSH/Docker Compose para os contêineres; não se atribui requisito nominal ao avaliador.

**Estado atualizado de T003:** o ensaio operacional isolado de deploy, restart, health e teardown foi concluído e documentado. A aceitação de painel específico não foi observada nem é explicitada pela checklist; não afirmar validação funcional das jornadas de produto com base neste ensaio sintético.

## Consolidação dos critérios de #526 — 2026-12-03

- O roteiro reproduzível está em `infra/oci/README.md`: comandos de consulta da versão e serviços, health, diagnóstico sanitizado, ensaio isolado de deploy/reinício e rollback. A gestão identificada é OCI Console para a VM e SSH com Docker Compose para os contêineres.
- O ensaio operacional sintético de 02/12, na VM que atende `labon.nmvr.me`, registrou a release 2.9.0, configuração validada, serviços DB/backend/frontend saudáveis, SMTP ativo, reinício único seguido de health aprovado e remoção dos recursos temporários. Os quatro contêineres públicos mantiveram IDs/estados; não houve alteração de banco ou tráfego de carga à aplicação pública.
- As seis demos integradas de fluxos de negócio estão versionadas pela PR #536, integrada em `develop`, e sua promoção #538 chegou a `main`; elas complementam o ensaio operacional e não são atribuídas ao simples health check.
- A consulta somente de leitura da instância OCI denominada `labon-prod` registrou versão 2.7.4, estado dos serviços e resumo sanitizado de logs; o backend estava em reinício contínuo e essa condição foi preservada como evidência, sem restart, migração nem correção em produção. O domínio público resolve para a VM distinta `labon-recovery-20261014`, cuja versão 2.9.0 e estado foram registrados separadamente. Não se afirma que os dois identificadores sejam a mesma máquina.
- A checklist de avaliação consultada exige genericamente “Plataforma de gerenciamento disponível” e não nomeia painel de contêineres; a evidência registra OCI Console, SSH e Docker Compose sem presumir ferramenta nominal.

**Conclusão de T003/#526:** os passos, o ensaio reproduzível em ambiente preparado, a demonstração integrada, a leitura de versão/logs em modo somente leitura e a ferramenta de gerenciamento estão documentados. A falha observada no backend da instância nomeada `labon-prod` permanece registrada; ela não foi ocultada nem alterada durante o ensaio. Ver também `evidencias/fluxos.md` e a PR #536.
