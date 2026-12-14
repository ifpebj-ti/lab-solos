# Capturas da T007 (Grafana e Portainer)

Gera os PNGs sanitizados pendentes da issue #558 em `.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T007/`:

1. `T007-01-grafana-regras-de-alerta.png`
2. `T007-02-grafana-loki-explore-trace-id.png`
3. `T007-03-grafana-tempo-trace.png`
4. `T007-04-portainer-containers.png`

## Pré-requisitos

- PowerShell 5.1 ou 7, `ssh`, `node` e OCI CLI no PATH; perfil OCI com permissão de editar a `labon-public-security-list`.
- Chave SSH do operador (padrão `~/.ssh/labon_oci_ed25519`, ou `LABON_SSH_KEY`), usuário `ubuntu` (`LABON_SSH_USER`) e host `labon.nmvr.me` (`LABON_SSH_HOST`). A chave do host precisa estar em `known_hosts` (a verificação fica ativa; não é desabilitada).
- Playwright do frontend:

```powershell
npm ci --prefix frontend
cd frontend; npx playwright install chromium; cd ..
```

## Passo a passo

```powershell
# 1. Abrir a janela SSH (/32 do IP atual). Guarda a cópia da lista fora do repositório.
#    Informe a lista por -SecurityListId ou -CompartmentId (ou LABON_OCI_SECURITY_LIST_ID / LABON_OCI_COMPARTMENT_ID).
.\infra\oci\scripts\Open-T007SshWindow.ps1 -ProfileName DEFAULT -CompartmentId <ocid-do-compartimento>

# 2. Senhas só na sessão (digite os valores; não grave em arquivo nem no histórico)
$env:GRAFANA_ADMIN_USER = '...'; $env:GRAFANA_ADMIN_PASSWORD = '...'
$env:PORTAINER_ADMIN_USER = '...'; $env:PORTAINER_ADMIN_PASSWORD = '...'

# 3. Capturar (abre o túnel, roda o Playwright e fecha o túnel). -TraceId é opcional.
.\infra\oci\scripts\Invoke-T007Captures.ps1

# 4. Fechar a janela SEMPRE, mesmo se o passo 3 falhar, e limpar as senhas
.\infra\oci\scripts\Close-T007SshWindow.ps1 -ProfileName DEFAULT
Remove-Item Env:GRAFANA_ADMIN_USER, Env:GRAFANA_ADMIN_PASSWORD, Env:PORTAINER_ADMIN_USER, Env:PORTAINER_ADMIN_PASSWORD
```

## Conferir

- O fechamento imprime `Regras de entrada: 4`, `Identica a copia salva: True` e `Porta 22 acessivel deste IP: False`; sai com erro se algo divergir. A lista final tem 443/UDP, 443/TCP, 80/TCP e 22/TCP só para o `admin_cidr`.
- Abra os 4 PNGs e confira que não mostram senha, token nem dados pessoais antes de commitar.

## Se algo falhar

- **Primeira conexão / `Host key verification failed`:** com a janela aberta, rode `ssh -i <chave> ubuntu@labon.nmvr.me` uma vez e confira a fingerprint antes de aceitar.
- **Timeout no SSH:** o IP mudou ou a regra não foi aplicada; rode Close e Open de novo (`-PublicIp` força um IP).
- **Porta local em uso:** use `-GrafanaLocalPort` / `-PortainerLocalPort`.
- **Grafana lento:** o script espera até 120 s por `/api/health`. Se o Grafana não responder, confira o contêiner no host.
- **Sem trace_id recente:** gere tráfego no site e rode de novo, ou passe `-TraceId <32 hex>`.
- **Erro de seletor do Playwright:** a falha mostra só a etapa e o seletor; ajuste o `.mjs` (a UI do Grafana/Portainer pode ter mudado).
- **O script travou ou foi interrompido:** o `finally` encerra o ssh; confira com `Get-Process ssh`. Sempre rode `Close-T007SshWindow.ps1` e confira a lista.
- **Close deu erro:** não deixe a regra aberta; repita o Close ou remova a regra pela console da OCI.
