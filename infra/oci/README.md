# Infraestrutura OCI do LabOn

Este diretório descreve o compartimento dedicado, a rede pública, as regras mínimas de firewall e a VM ARM do LabOn. O Terraform foi reconciliado com o ambiente publicado em 2026-12-14 (#579): os recursos existentes são importados no estado, não recriados. Veja a seção "Divergência entre o Terraform e o host publicado". A operação da aplicação usa o `docker-compose-prod.yml`; o guia canônico de configuração, diagnóstico e backup fica na [Wiki](https://github.com/ifpebj-ti/lab-solos/wiki/Guia-de-Execução-e-Configuração-com-Docker-e-Docker-Compose).

Referência de infraestrutura: `790ee6bd8a1a32ff7e5519d591b73931f537657b` · 2026-09-22. Revisão operacional T028: 2026-10-13.

## Provisionamento

Configuração padrão:

- região `sa-saopaulo-1`;
- shape `VM.Standard.A2.Flex`;
- 1 OCPU e 4 GB de RAM;
- Ubuntu 24.04 ARM;
- volume de boot de 50 GB;
- portas públicas 80/443 e SSH restrito ao `admin_cidr`.

O estado Terraform, planos e `terraform.tfvars` são locais e não devem ser versionados. Não há backend remoto: mantenha o estado fora do repositório (por exemplo em `~/.labon/oci.tfstate`) e guarde-o com a mesma proteção de uma credencial, pois ele contém OCIDs e metadados da instância.

Ambiente novo (nenhum recurso existe):

```powershell
$env:TF_VAR_tenancy_ocid = "ocid1.tenancy.oc1..substitua"
$env:TF_VAR_admin_cidr = "203.0.113.10/32"
terraform -chdir=infra/oci init
terraform -chdir=infra/oci plan -state=$HOME/.labon/oci.tfstate -out=$HOME/.labon/labon.tfplan
terraform -chdir=infra/oci apply -state=$HOME/.labon/oci.tfstate $HOME/.labon/labon.tfplan
```

Após o `apply`, use o output `dns_record` para preparar o DNS. Não registre valores de tenancy, chaves ou credenciais em evidências.

### Ambiente publicado: importar em vez de criar

Quem opera a produção ainda não tem estado se nunca importou os recursos. Faça isso uma vez, com os mesmos `-state` e variáveis do `plan`. Os OCIDs vêm da console ou de `oci network ... list`; não os grave no repositório, em issues ou em PRs.

```bash
S="-state=$HOME/.labon/oci.tfstate"
terraform -chdir=infra/oci import $S oci_identity_compartment.labon  <ocid-do-compartimento>
terraform -chdir=infra/oci import $S oci_core_vcn.labon              <ocid-da-vcn>
terraform -chdir=infra/oci import $S oci_core_internet_gateway.labon <ocid-do-gateway>
terraform -chdir=infra/oci import $S oci_core_route_table.public     <ocid-da-labon-public-routes>
terraform -chdir=infra/oci import $S oci_core_security_list.public   <ocid-da-labon-public-security-list>
terraform -chdir=infra/oci import $S oci_core_subnet.public          <ocid-da-labon-public-subnet>
terraform -chdir=infra/oci import $S oci_core_instance.labon         <ocid-da-labon-recovery-20261014>
terraform -chdir=infra/oci plan -state=$HOME/.labon/oci.tfstate
```

Defina `TF_VAR_admin_cidr` com o `/32` que a regra SSH do operador tem hoje na `labon-public-security-list` (leia na console ou com `oci network security-list get`) e `TF_VAR_ssh_public_key_path` com um arquivo de chave pública existente (só é lido para montar o `metadata`, ignorado pelo plano). O resultado esperado é `No changes`. Qualquer `-/+`, `must be replaced` ou `forces replacement` significa que o código divergiu do ambiente: não aplique, corrija o código ou o estado.

`terraform apply` não liga nem desliga a VM e não toca nas agendas do Resource Scheduler.

## Pré-requisitos da aplicação

Na VM, o diretório de implantação é `/opt/labon`. O `.env` desse diretório deve ser criado pelo responsável com `APP_DOMAIN`, `LABON_IMAGE_VERSION`, os repositórios de imagens se necessário, conexão PostgreSQL, SMTP, JWT e seed. Use o [bloco de produção da Wiki](https://github.com/ifpebj-ti/lab-solos/wiki/Guia-de-Execu%C3%A7%C3%A3o-e-Configura%C3%A7%C3%A3o-com-Docker-e-Docker-Compose) somente como contrato de nomes e estrutura; os valores publicados são fictícios.

Antes de iniciar uma release, confira no host:

```bash
cd /opt/labon
docker info
docker compose version
docker compose --env-file .env -f docker-compose-prod.yml config --quiet
```

Produção publica somente Caddy em 80/443. Frontend, backend e PostgreSQL ficam nas redes internas; `pg_data`, `caddy_data` e `caddy_config` são persistentes. `config --quiet` não valida DNS/TLS, login, migrações, SMTP ou existência das imagens.

Configure `PUBLIC_NETWORK_DYNAMIC_RANGE` como uma sub-rede dentro de `PUBLIC_NETWORK_SUBNET`, excluindo `CADDY_PROXY_IP`. Isso impede que a alocação dinâmica entregue ao frontend ou backend o endereço fixo do proxy antes de o Caddy iniciar. O exemplo usa `172.29.240.0/24`, faixa dinâmica `172.29.240.128/25` e proxy `172.29.240.2`. Confira conflitos com as redes existentes no host. Alterar o IPAM de uma rede existente exige recriar os contêineres ligados a essa rede e a própria rede, preservando os volumes.

O Compose também monta `infra/proxy/security-headers.caddy` no caminho relativo importado pelo Caddyfile. Copie esse arquivo junto com o Compose e o Caddyfile para a implantação.

## Segredos e proteção da autenticação

O `.env` aponta para dois arquivos no host: `AUTHENTICATION_THROTTLE_KEY_FILE` contém pelo menos 32 bytes aleatórios em formato binário; `RECOVERY_ENCRYPTION_KEYS_FILE` contém um JSON de até 65.536 bytes com `activeKeyId` e um mapa `keys`, cada chave decodificada com exatamente 32 bytes. O exemplo de produção usa `./secrets/authentication-throttle-key` e `./secrets/recovery-encryption-keys.json`, relativos a `/opt/labon`. A API os monta somente para leitura em `/run/secrets/` e roda como o usuário não root `app`.

Gere as chaves no host, nunca em uma imagem, no Git ou na linha de comando de um processo da aplicação. No Ubuntu, execute o bloco como operador autorizado com `sudo`; não habilite `set -x` e não imprima o conteúdo dos arquivos. A imagem ASP.NET 8 usa o usuário não root `app` com UID 1654; o diretório e os arquivos abaixo são legíveis por esse grupo, mas não por outros usuários do host. Consulte a [documentação Microsoft sobre o usuário não root `app`](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-8/containers#non-root-user).

```bash
cd /opt/labon
sudo install -d -o root -g 1654 -m 0750 /opt/labon/secrets
sudo sh -c 'umask 077; \
  openssl rand -out /opt/labon/secrets/authentication-throttle-key 32; \
  recovery_key=$(openssl rand -base64 32 | tr -d "\n"); \
  printf "{\"activeKeyId\":\"v1\",\"keys\":{\"v1\":\"%s\"}}\n" "$recovery_key" > /opt/labon/secrets/recovery-encryption-keys.json; \
  unset recovery_key; \
  chown root:1654 /opt/labon/secrets/authentication-throttle-key /opt/labon/secrets/recovery-encryption-keys.json; \
  chmod 0440 /opt/labon/secrets/authentication-throttle-key /opt/labon/secrets/recovery-encryption-keys.json'
```

Execute esse bloco somente na configuração inicial e depois de confirmar que os dois arquivos de destino ainda não existem: os comandos sobrescrevem arquivos existentes. Em uma instalação que já usa essas chaves, não gere valores novos por este procedimento; siga a rotação coordenada abaixo.

Antes de iniciar ou atualizar, confirme que `.env` aponta para esses arquivos, sem copiar os valores para o terminal ou para tickets. `docker compose ... config --quiet` valida a estrutura do Compose e os caminhos declarados, mas não valida o conteúdo das chaves nem a leitura por `app`. A inicialização da API faz a validação autoritativa: se faltar arquivo, permissão, formato ou chave ativa, a API não entra em operação. Após iniciar, confira a saúde e os logs sanitizados do serviço; não grave saídas de `docker inspect`/`config` sem `--quiet`, pois variáveis de ambiente contêm outros segredos.

Todas as instâncias conectadas ao mesmo banco devem usar os mesmos valores de política e bytes idênticos nos arquivos. O startup registra uma impressão da configuração e recusa uma instância que divirja de outra ativa. No Compose OCI atual há um serviço `backend`; rotação requer janela coordenada, atualizar o arquivo e recriar todas as instâncias, não apenas reiniciar uma delas. Mantenha cópia protegida dos dois arquivos junto ao backup de banco. Uma restauração de fila sem a chave de recuperação correspondente não consegue descriptografar pedidos.

### Rotação

**Chave de recuperação:** acrescente uma chave aleatória de 32 bytes ao mapa e a torne `activeKeyId`, conservando as chaves antigas. Atualize o arquivo de forma coordenada em todas as instâncias, recrie os serviços e confirme que ficaram saudáveis. Os trabalhos ativos guardam o identificador da chave usada; consulte apenas contagens por identificador e estado, sem ler destinatários ou payload:

```sql
SELECT "EncryptionKeyId", "Status", COUNT(*) AS active_jobs
FROM "PasswordRecoveryJobs"
WHERE "Status" IN ('Pending', 'Processing')
  AND "ExpiresAt" > clock_timestamp()
GROUP BY "EncryptionKeyId", "Status"
ORDER BY "EncryptionKeyId", "Status";
```

Retenha uma chave antiga até a consulta não retornar trabalho ativo que a utilize. Só então remova-a, atualize todas as instâncias e recrie os serviços novamente. A validação de inicialização interrompe o start se algum pedido ativo depender de uma chave ausente.

**Chave HMAC das cotas:** ela não é intercambiável durante janelas ativas; uma chave diferente produz hashes que não encontram as linhas anteriores. Não a substitua para “limpar” limites. Planeje janela sem tentativas, espere pelo menos a maior janela/cooldown configurada após a última tentativa com a chave antiga e confirme que o trabalhador removeu buckets expirados; então atualize o arquivo e recrie todas as instâncias juntas. Os valores padrão têm janelas de até uma hora e o validador permite até 24 horas, portanto use a configuração efetiva, não um prazo fixo presumido. Não apague `AuthenticationThrottleBuckets` para acelerar a rotação.

## Limites, NAT e saturação

Os valores de produção atuais são os padrões de `AuthenticationProtectionOptions`, pois o Compose não os substitui:

| Fluxo | Cota por destinatário/conta | Cota por IP | Janela/intervalo |
| --- | ---: | ---: | --- |
| Login | 5 falhas por conta | 30 falhas | Janela fixa de 15 min |
| Pedido de recuperação | 3 pedidos admitidos por destinatário | 20 pedidos | Janela fixa de 1 h; no mínimo 60 s entre emissões efetivas |
| Validação de código de recuperação | 5 falhas por destinatário | 30 falhas | Janela fixa de 15 min |

As cotas são transacionais e compartilhadas pelo PostgreSQL entre instâncias. A janela começa na primeira falha/pedido admitido e não desliza por tentativas recusadas; sucesso de login não zera uma cota ativa. Email é normalizado por `Trim` e minúsculas somente para calcular a cota. A identidade e a entrega continuam usando igualdade exata; pontos e sufixos `+` não são removidos. Os IPs são interpretados após `ForwardedHeaders`: somente o IP exato do Caddy e `ForwardLimit=1` são confiáveis. A borda não aceita o `X-Forwarded-For` fornecido pelo cliente como origem. Vários usuários atrás de NAT compartilham a cota de IP e podem atingir o limite juntos; não aumente o limite preventivamente sem evidência de uso e revisão do risco.

A configuração inicial permite até 10.000 buckets por espaço de cota e 5.000 pedidos ativos; o processo de limpeza verifica até 100 buckets por lote a cada 30 segundos. Esses são tetos compartilhados no banco, não uma promessa de throughput. Consulte capacidade e filas somente com agregações:

```sql
SELECT "Scope", "Allocated" FROM "AuthenticationProtectionCapacity" ORDER BY "Scope";
SELECT "Scope", COUNT(*) AS buckets FROM "AuthenticationThrottleBuckets" GROUP BY "Scope" ORDER BY "Scope";
SELECT "Status", COUNT(*) AS jobs, MIN("CreatedAt") AS oldest_created_at
FROM "PasswordRecoveryJobs" GROUP BY "Status" ORDER BY "Status";
```

Ao encontrar saturação, confirme conectividade PostgreSQL, estado agregado da fila e logs locais do trabalhador SMTP. Preserve as contagens e horários; não remova buckets, zere contadores nem exclua pedidos para recuperar disponibilidade. Login e validação de código falham fechados com 503 quando o banco/proteção não pode responder; a solicitação pública de recuperação mantém sua resposta neutra 202 e pode não gerar uma mensagem. A resposta neutra não prova entrega. Se a saturação persistir, use o procedimento de incidente e uma mudança revisada de capacidade/configuração; não amplie CORS nem relaxe a CSP como contorno.

O transporte SMTP é externo à transação do banco. Se a conexão cair depois de o servidor de email aceitar uma mensagem, a repetição limitada pode entregar o mesmo código mais de uma vez. O sistema limita a três tentativas, mas não garante “exatamente uma entrega”. O serviço não consulta se a conta existe na resposta pública. Para diagnosticar, compare contagens agregadas e o estado do transporte; não copie email, código, token, payload ou logs integrais para tickets.

Produção mantém frontend e API na mesma origem através do Caddy. `CORS` não autoriza origens externas; não adicione `AllowAll` ou `AllowCredentials`. A CSP efetiva é aplicada ao ramo frontend pelo snippet `infra/proxy/security-headers.caddy`; o ramo `/api/*` não recebe a política do frontend. O backend confia somente no IP de proxy configurado em `CADDY_PROXY_IP`; a sub-rede ilustrativa em `.env.prod.example` precisa ser conferida contra redes existentes no host antes do uso. No Compose de desenvolvimento, as origens exatas são montadas a partir de `FRONTEND_PORT`; o `.env.example` define `http://localhost:8081` e `http://127.0.0.1:8081`. Esses valores não configuram CORS em produção.

Consulte o [runbook completo de proteção e autenticação](../../.codex/docs/specs/protecao-acesso-autenticacao/operacao.md) para os passos antes/depois de uma release, diagnóstico e reversão segura.

## Atualização automática por release

O Compose usa imagens multi-arquitetura publicadas no GHCR com tag SemVer. A VM consulta a release estável mais recente, baixa frontend/backend, recria os serviços e só registra a nova versão após o health check. Em caso de falha, o script tenta restaurar a versão de imagem anterior.

Instalação ou atualização do timer na VM:

```bash
cd /opt/labon
sudo ./infra/oci/scripts/install-auto-update.sh
```

Deploy manual de uma versão específica:

```bash
cd /opt/labon
bash ./infra/oci/scripts/deploy-release.sh 2.7.2
```

O argumento deve ser uma versão SemVer existente no GHCR. O script usa o `.env`, valida a configuração, verifica as imagens, executa `docker compose pull` e `up`, consulta `http://backend:8080/api/System/health` a partir do proxy e grava `.deployed-version` somente após sucesso.

O health check do script, nesta referência, envia `Host: labon.nmvr.me`. Portanto, uma instalação com outro `APP_DOMAIN` precisa ser conferida antes de depender do deploy automático; alterar esse comportamento exige uma mudança separada no script, fora deste README. O endpoint retorna um sinal HTTP simples e não comprova a integridade dos dados nem a entrega de e-mail.

### Sincronização de `infra/observability` e `infra/management`

Antes de recriar os serviços, o `deploy-release.sh` baixa o arquivo da tag implantada (`https://github.com/<repositório>/archive/refs/tags/<versão>.tar.gz`) e sincroniza só `infra/observability` e `infra/management` em `/opt/labon/infra/`:

1. o conteúdo atual dessas pastas vai para `/opt/labon/.infra-backups/<UTC>-<versão>/` (modo 0700; guarda as últimas 5 cópias, ajustável por `LABON_INFRA_BACKUPS_KEEP`);
2. os arquivos da tag são copiados por cima, mantendo as permissões da tag;
3. nenhum `.env` é sobrescrito, arquivos que só existem no host são mantidos e nada que a tag removeu é apagado;
4. o Compose é validado de novo com os arquivos sincronizados; se a validação falhar, o backup é restaurado e o deploy termina antes de tocar nos contêineres;
5. se a imagem nova falhar no health check, o rollback também restaura os arquivos do backup.

Uma pasta ausente da tag (releases antigas) é ignorada e a do host fica como está. Falha de download ou de extração cancela o deploy sem alterar contêineres nem arquivos. Para um deploy de emergência sem acesso ao GitHub, use `LABON_SYNC_INFRA=0 bash ./infra/oci/scripts/deploy-release.sh <versão>`.

A sincronização só substitui arquivos. Ela não recria os serviços do overlay de observabilidade nem os de gerenciamento: depois de uma release que muda esses Compose, aplique-os com `docker compose` (os três `--env-file` e os três `-f`) numa janela combinada. `infra/oci` (scripts e unidades systemd) não é sincronizado, porque o script em execução não pode se sobrescrever: a versão nova do `deploy-release.sh` precisa ser copiada para `/opt/labon/infra/oci/scripts/` uma única vez; as releases seguintes passam a sincronizar as duas pastas sozinhas.

## Diagnóstico do atualizador

```bash
systemctl status labon-update.timer
systemctl show labon-update.service -p Result -p ExecMainStatus
journalctl -u labon-update.service --since today
cat /opt/labon/.deployed-version
docker compose --env-file /opt/labon/.env -f /opt/labon/docker-compose-prod.yml ps
```

O serviço systemd usa `DOCKER_CONFIG=/var/lib/labon-docker`, `ProtectHome=true`, `PrivateTmp=true` e permissões de leitura do projeto. Os registros devem ser inspecionados localmente; não copie `.env`, tokens ou logs completos para tickets.

## Roteiro de conferência e ensaio

Registre a data, a revisão do guia, o ambiente e a versão efetivamente observada. Na produção, a conferência abaixo é somente leitura; não publique saída bruta que contenha segredos, dados pessoais ou endereços de clientes. A leitura do arquivo de versão informa o último deploy registrado pelo script, não substitui a confirmação das imagens em execução:

```bash
cd /opt/labon
cat .deployed-version
docker compose --env-file .env -f docker-compose-prod.yml ps
systemctl show labon-update.service -p Result -p ExecMainStatus
journalctl -u labon-update.service --since today --no-pager
```

Revise os logs localmente e registre apenas resumo sanitizado. Para a saúde pública, consulte `https://<domínio>/api/System/health` e registre o código HTTP. Essa resposta não comprova login, persistência nem entrega de e-mail. Confira as imagens por nome e digest de cada serviço, sem registrar variáveis de ambiente nem a saída completa de `docker inspect`.

Para ensaiar deploy, reinício e demonstração, prepare um ambiente isolado e identificado com dados sintéticos, configuração e volumes próprios. Após conferir backup e pré-condições, execute o deploy da versão existente conforme a seção anterior. No ambiente de ensaio, execute `docker compose --env-file .env -f docker-compose-prod.yml restart` e repita `ps`, health e a jornada integrada; anote versão, data, perfis e resultado. O comando de reinício não aplica mudanças de configuração de contêiner. Não execute o ensaio ou reinício na produção como parte desta conferência.

O gerenciamento descrito usa console OCI para a VM e Docker Compose por SSH para a stack; confirme separadamente se a avaliação exige um painel de contêineres específico. Antes do ensaio, valide o perfil OCI com uma chamada somente de leitura e teste a conectividade SSH em modo não interativo, com verificação de host habilitada e limite de tempo. Se algum pré-requisito falhar, registre a saída sanitizada na evidência específica, mantenha a produção em modo somente leitura e não deduza versão, serviços ou logs a partir do health público. Não desabilite a verificação de host para contornar problemas de conexão. Registre falhas e acesso indisponível sem tratá-los como aprovação.

## Rollback e banco de dados

O rollback automático é limitado: se uma release falhar no health check e houver versão anterior válida, o script restaura somente as imagens frontend/backend e repete o percurso de saúde. Ele não restaura PostgreSQL, não desfaz `Database.Migrate()` e não reverte migrações. Sem versão anterior válida, a operação termina com erro e exige decisão do operador.

Antes de uma release que altere o esquema:

1. interrompa escritas conforme a janela aprovada;
2. crie e teste um backup em formato nativo, sem conversão textual;
3. compare o esquema com a baseline e revise o script de migração;
4. faça a atualização e valide `__EFMigrationsHistory`, contagens sanitizadas e acesso;
5. se houver falha, prefira roll-forward compatível ou restaure o backup em banco isolado; não execute rollback destrutivo diretamente em produção.

Siga o [procedimento de migrações](../../backend/LabSolos-Server-DotNet8/Data/Migrations/README.md) e o roteiro de [backup/restauração da Wiki](https://github.com/ifpebj-ti/lab-solos/wiki/Guia-de-Execu%C3%A7%C3%A3o-e-Configura%C3%A7%C3%A3o-com-Docker-e-Docker-Compose). Não marque uma baseline sem conferir o esquema completo.

## Configuração do Docker no serviço

O atualizador mantém `ProtectHome=true` e usa `DOCKER_CONFIG=/var/lib/labon-docker`. O systemd cria esse diretório com `StateDirectory=labon-docker`, dono `ubuntu` e permissão `0700`, permitindo ao serviço encontrar o plugin Compose sem acessar `/home/ubuntu/.docker`. As imagens públicas do GHCR não exigem copiar credenciais do usuário.

## Rotação de logs dos contêineres

Os quatro serviços de produção usam `json-file`, com `max-size: "10m"` e `max-file: "3"`: aproximadamente 30 MB por serviço, 120 MB no conjunto. Os limites são definidos no Compose, sem alterar o daemon Docker para outros contêineres. A configuração entra em vigor ao recriar os serviços; `docker restart` isolado não a aplica aos contêineres existentes.

```bash
docker inspect labon-backend-1 labon-frontend-1 labon-db-1 labon-proxy-1 \
  --format '{{.Name}} {{json .HostConfig.LogConfig}}'
```

## Bancos legados e seed

O bootstrap atual usa `SEED_ADMIN_EMAIL` e `SEED_ADMIN_PASSWORD` somente quando não há usuários. Em um banco que já contém usuários, não troque as credenciais existentes nem tente recriar o administrador alterando o `.env`; use o fluxo de recuperação aprovado pelo responsável.

Uma instalação criada por `EnsureCreated` precisa seguir o procedimento de migração antes da primeira release com migrações EF. Faça backup, teste a restauração e compare o esquema completo com a baseline. Nunca trate o rollback de imagem como rollback de banco.

## Divergência entre o Terraform e o host publicado

Reconciliado em 2026-12-14 (#579), a partir da conferência de 2026-12-13 (T007 de `operacao-e-observabilidade-da-vm`). O estado é local, fora do repositório; o `terraform plan` contra a produção resultou em `No changes`.

| Recurso | Situação |
|---|---|
| Compartimento `labon-prod`, VCN `labon-vcn`, `labon-internet-gateway`, `labon-public-routes`, `labon-public-subnet`, `labon-public-security-list` | Importados; sem diferença |
| Instância `labon-recovery-20261014` | Importada (`instance_name`); sem diferença |
| SSH na `labon-public-security-list` | Uma regra para `admin_cidr`; a regra para `10.42.1.156/32` foi removida (veja abaixo) |
| 80/443 TCP e 443 UDP | Abertas para `0.0.0.0/0`, no código e no ambiente |
| Bastion gerenciado | Não existe; não adotado (veja abaixo) |
| `/opt/labon/infra/observability` e `/opt/labon/infra/management` | Sincronizados pelo atualizador a partir da release; ver "Sincronização" |
| `/opt/labon/infra/oci` | Copiado manualmente; o atualizador não o sincroniza |

A VM `labon-prod` do código antigo deixou de existir: o `main.tf` descreve a instância de recuperação, que é a que atende o domínio.

### Atributos ignorados no plano

`lifecycle.ignore_changes` da instância cobre três atributos. `source_details` e `metadata` forçariam a recriação da VM de produção se o código tentasse impor um valor; `defined_tags` geraria uma diferença permanente.

| Atributo | Motivo |
|---|---|
| `source_details` | A VM foi recriada a partir de um volume de boot (`source_type = "bootVolume"`) na recuperação de 2026-10-14. O bloco no código só descreve como criar uma VM nova por imagem Ubuntu 24.04 e não vale para a existente. |
| `metadata` | O host de recuperação não tem `user_data` e as chaves SSH autorizadas vivem no metadata do host; o cloud-init só roda no primeiro boot e diferenças de quebra de linha recriariam a VM. |
| `defined_tags` | As tags `Oracle-Tags` (`CreatedBy`, `CreatedOn`) são aplicadas pela plataforma. |

Para coincidir com o ambiente, `freeform_tags` ficou fora do código (a instância não tem tags livres), o nome e o hostname vêm de `instance_name` e o código não define mais a política nem as agendas abaixo.

### Fora do Terraform

- **OCI Resource Scheduler.** As agendas `labon-stop-2300` (`STOP_RESOURCE`, `0 2 * * *`, 02:00 UTC, 23:00 em São Paulo) e `labon-start-0700` (`START_RESOURCE`, `0 10 * * *`, 10:00 UTC, 07:00 em São Paulo) desligam e ligam a VM todos os dias, e a política `labon-resource-scheduler` (na tenancy) autoriza só essas duas agendas a agir sobre a instância. Elas existem no ambiente, são intencionais e ficam sem gestão do Terraform; o `scheduling.tf` antigo foi removido porque um `apply` tentaria criá-las de novo. A VM fica fora do ar entre 02:00 e 10:00 UTC: confira isso antes de diagnosticar "indisponibilidade" nesse intervalo, e não ligue ou desligue a VM à mão sem avisar quem opera as agendas.
- Tabela de rotas `labon-original-isolated-20261014` (vazia, sem sub-rede associada), a tabela de rotas, a security list e as opções DHCP padrão da VCN, o volume de boot e a VNIC da instância: criados pela plataforma ou pela recuperação, sem alteração planejada.

### Decisão sobre a regra `10.42.1.156/32`

Removida pelo Terraform, em alteração in-place da security list (a lista não foi recriada). Evidência colhida com consultas da OCI em 2026-12-14:

- `10.42.1.156` é o IP privado primário da VNIC da própria `labon-recovery-20261014`, a única VNIC anexada na VCN. A regra liberava SSH do host para ele mesmo; tráfego de uma VM para o próprio IP não passa pela security list.
- Não há nenhuma outra instância no compartimento, nenhuma outra sub-rede e nenhum outro IP privado na `labon-public-subnet`.
- Não existe Bastion OCI no compartimento, apesar da descrição "SSH to production via recovery bastion".

Ou seja: sem uso comprovado, sem dono e com superfície de acesso maior. A conferência da lista depois da mudança mostra só 80/443 TCP, 443 UDP e o SSH do operador.

### Acesso SSH do operador

A regra do operador é a única de SSH e é modelada por `admin_cidr`, sempre um `/32` (ou outro CIDR curto), nunca `0.0.0.0/0`. Quando o IP mudar:

1. leia o `admin_cidr` atual no estado e defina o novo em `TF_VAR_admin_cidr`;
2. rode `terraform plan`: deve haver uma única alteração in-place da `labon-public-security-list` (trocar a origem da regra 22) e nada na instância;
3. salve o plano em arquivo, revise-o e aplique esse arquivo.

Não edite a security list à mão nem acrescente regras temporárias fora do Terraform: o próximo `plan` as removeria. Para um acesso curto de outra origem, troque `admin_cidr`, aplique e volte ao valor anterior no fim. Um Bastion gerenciado da OCI foi avaliado e fica adiado: exige criar o recurso e sessões com validade, e o acesso atual por `/32` já é estável e revisável em PR.

## Limpeza

Não execute `docker system prune`, `docker volume prune` nem remoção global de volumes na VM. Encerramento normal deve preservar os volumes. Qualquer descarte com `down --volumes` é exclusivo de um projeto de teste identificado e revisado; não é procedimento de operação OCI nem de recuperação.
