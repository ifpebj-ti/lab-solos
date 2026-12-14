<#
.SYNOPSIS
Coleta retroativa da analise de gargalos da T008 (CA-007, issue #560) no Grafana de producao.

.DESCRIPTION
Fluxo (so o Grafana; nao usa o Portainer):
  1. confere GRAFANA_ADMIN_USER e GRAFANA_ADMIN_PASSWORD no ambiente (nunca os imprime ou grava);
  2. descobre pelo SSH o IP interno do contentor do Grafana e abre um unico `ssh -N -L` ate ele;
  3. espera /api/health e roda t008-bottlenecks.mjs, que consulta Prometheus, Tempo e Loki pelo
     proxy de datasources do Grafana e salva so agregados (JSON) e dois PNG;
  4. no finally, SEMPRE encerra o processo ssh iniciado e limpa as variaveis do processo.

Requer a janela SSH aberta (Open-T007SshWindow.ps1), ssh e node no PATH, `npm ci` em frontend/ e
`npx playwright install chromium`. A chave do host ja deve estar em known_hosts.

Saida: .codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T008/
  t008-gargalos.json, T008-gargalos-dashboard-operacao.png, T008-gargalos-trace-mais-lento.png
Observacao: Prometheus, Tempo e Loki retem 7 dias; rode antes de 2026-12-21.
#>
[CmdletBinding()]
param(
    [string]$StartUtc = '2026-12-14T12:14:00Z',
    [string]$EndUtc = '2026-12-14T12:19:30Z',
    [string]$SshHost = $(if ($env:LABON_SSH_HOST) { $env:LABON_SSH_HOST } else { 'labon.nmvr.me' }),
    [string]$SshUser = $(if ($env:LABON_SSH_USER) { $env:LABON_SSH_USER } else { 'ubuntu' }),
    [string]$SshKeyPath = $(if ($env:LABON_SSH_KEY) { $env:LABON_SSH_KEY } else { (Join-Path $HOME '.ssh/labon_oci_ed25519') }),
    [ValidateRange(1024, 65535)][int]$GrafanaLocalPort = 13000,
    [ValidateRange(1, 65535)][int]$GrafanaRemotePort = 3000,
    [string]$GrafanaContainer = 'labon-grafana-1',
    [string]$OutputDir = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

foreach ($name in 'GRAFANA_ADMIN_USER', 'GRAFANA_ADMIN_PASSWORD') {
    if (-not [Environment]::GetEnvironmentVariable($name)) {
        throw "Defina a variavel de ambiente $name na sessao antes de executar."
    }
}
if ($SshHost -notmatch '^[A-Za-z0-9.-]+$') { throw 'SshHost invalido.' }
if ($SshUser -notmatch '^[a-z_][a-z0-9_-]*$') { throw 'SshUser invalido.' }
if ($GrafanaContainer -notmatch '^[A-Za-z0-9_.-]+$') { throw 'GrafanaContainer invalido.' }
foreach ($pair in @(@('StartUtc', $StartUtc), @('EndUtc', $EndUtc))) {
    if ($pair[1] -notmatch '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$') { throw "$($pair[0]) deve ser UTC no formato 2026-12-14T12:14:00Z." }
}
if ([DateTime]::Parse($EndUtc).ToUniversalTime() -le [DateTime]::Parse($StartUtc).ToUniversalTime()) { throw 'EndUtc deve ser maior que StartUtc.' }
if (-not (Test-Path -LiteralPath $SshKeyPath -PathType Leaf)) { throw "Chave SSH nao encontrada: $SshKeyPath" }
foreach ($tool in 'ssh', 'node') {
    if ($null -eq (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "Comando '$tool' nao encontrado no PATH." }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
if (-not $OutputDir) {
    $OutputDir = Join-Path $repoRoot '.codex/docs/specs/operacao-e-observabilidade-da-vm/evidencias/T008'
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
$errFile = Join-Path ([IO.Path]::GetTempPath()) ("t008-ssh-{0}.err" -f [guid]::NewGuid().ToString('N'))
try {
    $out = & ssh @sshCommon $target "docker inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' $GrafanaContainer"
    if ($LASTEXITCODE -ne 0) { throw "Falha ao consultar o IP de $GrafanaContainer por SSH (janela aberta? chave? known_hosts?)." }
    $grafanaIp = @("$out" -split '\s+' | Where-Object { $_ -match '^(\d{1,3}\.){3}\d{1,3}$' }) | Select-Object -First 1
    if (-not $grafanaIp) { throw "O host nao devolveu um IP valido para $GrafanaContainer." }

    if (Test-LocalPort -Port $GrafanaLocalPort) { throw "A porta local $GrafanaLocalPort ja esta em uso; escolha outra." }

    $tunnelArgs = @('-N', '-o', 'ExitOnForwardFailure=yes') + $sshCommon + @(
        '-L', "127.0.0.1:${GrafanaLocalPort}:${grafanaIp}:${GrafanaRemotePort}",
        $target)
    $tunnel = Start-Process -FilePath 'ssh' -ArgumentList $tunnelArgs -PassThru -WindowStyle Hidden -RedirectStandardError $errFile

    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        if ($tunnel.HasExited) { throw 'O tunel SSH encerrou antes de abrir a porta.' }
        if (Test-LocalPort -Port $GrafanaLocalPort) { break }
        Start-Sleep -Milliseconds 500
    }
    if (-not (Test-LocalPort -Port $GrafanaLocalPort)) { throw 'A porta local do tunel nao respondeu em 45 s.' }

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

    $env:T008_GRAFANA_URL = "http://127.0.0.1:$GrafanaLocalPort"
    $env:T008_OUTPUT_DIR = $OutputDir
    $env:T008_START_UTC = $StartUtc
    $env:T008_END_UTC = $EndUtc

    & node (Join-Path $PSScriptRoot 't008-bottlenecks.mjs')
    if ($LASTEXITCODE -ne 0) { throw "A coleta falhou (node saiu com $LASTEXITCODE)." }

    Write-Host "Saidas em: $OutputDir"
    Get-ChildItem -LiteralPath $OutputDir -Filter 't008-gargalos.json' | ForEach-Object { Write-Host (" - {0}" -f $_.Name) }
    Get-ChildItem -LiteralPath $OutputDir -Filter 'T008-gargalos-*.png' | ForEach-Object { Write-Host (" - {0}" -f $_.Name) }
}
finally {
    Remove-Item Env:T008_GRAFANA_URL, Env:T008_OUTPUT_DIR, Env:T008_START_UTC, Env:T008_END_UTC -ErrorAction SilentlyContinue
    if ($null -ne $tunnel -and -not $tunnel.HasExited) {
        Stop-Process -Id $tunnel.Id -Force -ErrorAction SilentlyContinue
        Write-Host 'Tunel SSH encerrado.'
    }
    Remove-Item -LiteralPath $errFile -Force -ErrorAction SilentlyContinue
}
