<#
.SYNOPSIS
Tira as capturas sanitizadas da T007 (issue #558) do Grafana e do Portainer de producao.

.DESCRIPTION
Roteiro do mantenedor. Fluxo:
  1. confere as variaveis de ambiente com as credenciais (falha cedo; nunca as imprime ou grava);
  2. descobre pelo SSH o IP do contentor do Portainer na rede interna (ele nao publica porta);
  3. abre um unico tunel `ssh -N -L` com dois encaminhamentos: Grafana (127.0.0.1:3000 do host)
     e Portainer (IP interno:9443);
  4. espera as portas locais responderem e roda t007-captures.mjs (Playwright);
  5. no finally, SEMPRE encerra o processo ssh iniciado e limpa as variaveis do processo.

Variaveis de ambiente exigidas (defina na sessao; nunca em arquivo versionado):
  GRAFANA_ADMIN_USER, GRAFANA_ADMIN_PASSWORD, PORTAINER_ADMIN_USER, PORTAINER_ADMIN_PASSWORD
Opcionais: LABON_SSH_HOST, LABON_SSH_USER, LABON_SSH_KEY (padroes abaixo).

Requer a janela SSH aberta (Open-T007SshWindow.ps1), ssh e node no PATH, `npm ci` em frontend/ e
`npx playwright install chromium`. A chave do host ja deve estar em known_hosts (verificacao ativa).

Saida: PNGs em .codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T007/.
#>
[CmdletBinding()]
param(
    [string]$SshHost = $(if ($env:LABON_SSH_HOST) { $env:LABON_SSH_HOST } else { 'labon.nmvr.me' }),
    [string]$SshUser = $(if ($env:LABON_SSH_USER) { $env:LABON_SSH_USER } else { 'ubuntu' }),
    [string]$SshKeyPath = $(if ($env:LABON_SSH_KEY) { $env:LABON_SSH_KEY } else { (Join-Path $HOME '.ssh/labon_oci_ed25519') }),
    [ValidateRange(1024, 65535)][int]$GrafanaLocalPort = 13000,
    [ValidateRange(1024, 65535)][int]$PortainerLocalPort = 19443,
    [ValidateRange(1, 65535)][int]$GrafanaRemotePort = 3000,
    [string]$PortainerContainer = 'labon-portainer-1',
    [string]$GrafanaContainer = 'labon-grafana-1',
    [string]$TraceId = '',
    [string]$OutputDir = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

foreach ($name in 'GRAFANA_ADMIN_USER', 'GRAFANA_ADMIN_PASSWORD', 'PORTAINER_ADMIN_USER', 'PORTAINER_ADMIN_PASSWORD') {
    if (-not [Environment]::GetEnvironmentVariable($name)) {
        throw "Defina a variavel de ambiente $name na sessao antes de executar."
    }
}
if ($SshHost -notmatch '^[A-Za-z0-9.-]+$') { throw 'SshHost invalido.' }
if ($SshUser -notmatch '^[a-z_][a-z0-9_-]*$') { throw 'SshUser invalido.' }
if ($PortainerContainer -notmatch '^[A-Za-z0-9_.-]+$') { throw 'PortainerContainer invalido.' }
if ($TraceId -and $TraceId -notmatch '^[0-9a-fA-F]{32}$') { throw 'TraceId deve ter 32 caracteres hexadecimais.' }
if (-not (Test-Path -LiteralPath $SshKeyPath -PathType Leaf)) { throw "Chave SSH nao encontrada: $SshKeyPath" }
foreach ($tool in 'ssh', 'node') {
    if ($null -eq (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "Comando '$tool' nao encontrado no PATH." }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
if (-not $OutputDir) {
    $OutputDir = Join-Path $repoRoot '.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T007'
}
if (-not (Test-Path -LiteralPath (Join-Path $repoRoot 'frontend/node_modules/@playwright/test'))) {
    throw 'Playwright ausente. Rode `npm ci` em frontend/ e `npx playwright install chromium`.'
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$sshCommon = @(
    '-i', "`"$SshKeyPath`"",
    '-o', 'IdentitiesOnly=yes',
    '-o', 'BatchMode=yes',
    '-o', 'StrictHostKeyChecking=yes',
    '-o', 'ConnectTimeout=15',
    '-o', 'ServerAliveInterval=30'
)
$target = "$SshUser@$SshHost"

function Test-LocalPort {
    param([int]$Port)
    $client = New-Object Net.Sockets.TcpClient
    try {
        $async = $client.BeginConnect('127.0.0.1', $Port, $null, $null)
        return ($async.AsyncWaitHandle.WaitOne(1000) -and $client.Connected)
    }
    catch { return $false }
    finally { $client.Close() }
}

$tunnel = $null
$errFile = Join-Path ([IO.Path]::GetTempPath()) ("t007-ssh-{0}.err" -f [guid]::NewGuid().ToString('N'))
$exitCode = 1
try {
    # IPs internos dos contentores (mudam se forem recriados). Na VM o Grafana nao tem listener de host
    # em 127.0.0.1:3000 (infra/observability/README.md), entao o tunel vai direto ao IP do contentor.
    function Get-ContainerIp {
        param([string]$Name)
        if ($Name -notmatch '^[A-Za-z0-9_.-]+$') { throw "Nome de contentor invalido: $Name" }
        $out = & ssh @sshCommon $target "docker inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' $Name"
        if ($LASTEXITCODE -ne 0) { throw "Falha ao consultar o IP de $Name por SSH (janela aberta? chave? known_hosts?)." }
        $found = @("$out" -split '\s+' | Where-Object { $_ -match '^(\d{1,3}\.){3}\d{1,3}$' }) | Select-Object -First 1
        if (-not $found) { throw "O host nao devolveu um IP valido para $Name." }
        return $found
    }
    $ip = Get-ContainerIp -Name $PortainerContainer
    $grafanaIp = Get-ContainerIp -Name $GrafanaContainer

    foreach ($port in $GrafanaLocalPort, $PortainerLocalPort) {
        if (Test-LocalPort -Port $port) { throw "A porta local $port ja esta em uso; escolha outra." }
    }

    $tunnelArgs = @('-N', '-o', 'ExitOnForwardFailure=yes') + $sshCommon + @(
        '-L', "127.0.0.1:${GrafanaLocalPort}:${grafanaIp}:${GrafanaRemotePort}",
        '-L', "127.0.0.1:${PortainerLocalPort}:${ip}:9443",
        $target)
    $tunnel = Start-Process -FilePath 'ssh' -ArgumentList $tunnelArgs -PassThru -WindowStyle Hidden -RedirectStandardError $errFile

    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        if ($tunnel.HasExited) { throw 'O tunel SSH encerrou antes de abrir as portas.' }
        if ((Test-LocalPort -Port $GrafanaLocalPort) -and (Test-LocalPort -Port $PortainerLocalPort)) { break }
        Start-Sleep -Milliseconds 500
    }
    if (-not ((Test-LocalPort -Port $GrafanaLocalPort) -and (Test-LocalPort -Port $PortainerLocalPort))) {
        throw 'As portas locais do tunel nao responderam em 45 s.'
    }

    # Grafana pode demorar a iniciar: espera /api/health (sem credencial).
    $healthy = $false
    $deadline = (Get-Date).AddSeconds(120)
    while ((Get-Date) -lt $deadline -and -not $healthy) {
        try {
            $r = Invoke-WebRequest -Uri "http://127.0.0.1:$GrafanaLocalPort/api/health" -UseBasicParsing -TimeoutSec 5
            $healthy = ($r.StatusCode -eq 200)
        }
        catch { Start-Sleep -Seconds 3 }
    }
    if (-not $healthy) {
        if (Test-Path -LiteralPath $errFile) { Get-Content -LiteralPath $errFile | Select-Object -Last 5 | ForEach-Object { Write-Warning "ssh: $_" } }
        throw 'O Grafana nao respondeu /api/health em 120 s.'
    }

    # Configuracao nao secreta para o Node; as credenciais ja estao no ambiente e sao herdadas pelo processo filho.
    $env:T007_GRAFANA_URL = "http://127.0.0.1:$GrafanaLocalPort"
    $env:T007_PORTAINER_URL = "https://127.0.0.1:$PortainerLocalPort"
    $env:T007_OUTPUT_DIR = $OutputDir
    $env:T007_TRACE_ID = $TraceId

    & node (Join-Path $PSScriptRoot 't007-captures.mjs')
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) { throw "As capturas falharam (node saiu com $exitCode)." }

    Write-Host "Capturas salvas em: $OutputDir"
    Get-ChildItem -LiteralPath $OutputDir -Filter 'T007-*.png' | ForEach-Object { Write-Host (" - {0}" -f $_.Name) }
}
finally {
    Remove-Item Env:T007_GRAFANA_URL, Env:T007_PORTAINER_URL, Env:T007_OUTPUT_DIR, Env:T007_TRACE_ID -ErrorAction SilentlyContinue
    if ($null -ne $tunnel -and -not $tunnel.HasExited) {
        Stop-Process -Id $tunnel.Id -Force -ErrorAction SilentlyContinue
        Write-Host 'Tunel SSH encerrado.'
    }
    Remove-Item -LiteralPath $errFile -Force -ErrorAction SilentlyContinue
}
