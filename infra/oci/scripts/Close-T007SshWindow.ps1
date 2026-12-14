<#
.SYNOPSIS
Fecha a janela SSH temporaria aberta por Open-T007SshWindow.ps1 e confere o resultado.

.DESCRIPTION
Restaura as regras de entrada da copia salva (sem tocar nas de saida), le a lista de novo e
compara regra a regra com a copia. Falha (codigo != 0) se houver diferenca ou se a lista nao
tiver exatamente 4 regras de entrada. Opcionalmente testa se a porta 22 do host voltou a ficar filtrada.
Pode ser rodado de novo com seguranca (idempotente).
#>
[CmdletBinding()]
param(
    [string]$ProfileName = $(if ($env:OCI_CLI_PROFILE) { $env:OCI_CLI_PROFILE } else { 'DEFAULT' }),
    [string]$ConfigFile = $env:OCI_CLI_CONFIG_FILE,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'LabOn/t007-ssh-window'),
    [string]$SshHost = $(if ($env:LABON_SSH_HOST) { $env:LABON_SSH_HOST } else { 'labon.nmvr.me' })
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($null -eq (Get-Command oci -ErrorAction SilentlyContinue)) { throw 'OCI CLI (oci) nao encontrado no PATH.' }

function Invoke-Oci {
    param([string[]]$OciArgs)
    $common = @('--profile', $ProfileName)
    if ($ConfigFile) { $common += @('--config-file', $ConfigFile) }
    $out = & oci @OciArgs @common
    if ($LASTEXITCODE -ne 0) { throw "oci $($OciArgs[0..2] -join ' ') falhou (codigo $LASTEXITCODE)." }
    if ($out) { ($out -join "`n") | ConvertFrom-Json }
}

function Get-RuleKey {
    param($Rule)
    $tcp = $Rule.'tcp-options'
    $udp = $Rule.'udp-options'
    $opt = if ($tcp) { $tcp } elseif ($udp) { $udp } else { $null }
    $range = if ($opt -and $opt.'destination-port-range') { "$($opt.'destination-port-range'.min)-$($opt.'destination-port-range'.max)" } else { 'any' }
    "{0}|{1}|{2}|{3}" -f $Rule.protocol, $Rule.source, $range, $Rule.'is-stateless'
}

$stateFile = Join-Path $StateDir 'state.json'
if (-not (Test-Path -LiteralPath $stateFile)) { throw "Estado nao encontrado em $stateFile; nada a fechar." }
$state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
$backup = Get-Content -LiteralPath $state.backupFile -Raw | ConvertFrom-Json
$original = @($backup.data.'ingress-security-rules')

$utf8 = New-Object Text.UTF8Encoding($false)
$rulesJson = Join-Path $StateDir 'ingress-restore.json'
[IO.File]::WriteAllText($rulesJson, (ConvertTo-Json -InputObject $original -Depth 20), $utf8)
try {
    $uri = 'file://' + ($rulesJson -replace '\\', '/')
    Invoke-Oci @('network', 'security-list', 'update', '--security-list-id', $state.securityList, '--ingress-security-rules', $uri, '--force') | Out-Null
}
finally { Remove-Item -LiteralPath $rulesJson -Force -ErrorAction SilentlyContinue }

$after = Invoke-Oci @('network', 'security-list', 'get', '--security-list-id', $state.securityList)
$now = @($after.data.'ingress-security-rules' | ForEach-Object { Get-RuleKey $_ } | Sort-Object)
$was = @($original | ForEach-Object { Get-RuleKey $_ } | Sort-Object)
$identical = (($now -join "`n") -eq ($was -join "`n"))
$egressSame = ((@($after.data.'egress-security-rules').Count) -eq (@($backup.data.'egress-security-rules').Count))
$ok = $identical -and $egressSame -and $now.Count -eq 4

Write-Host ("Regras de entrada: {0} (esperado 4)" -f $now.Count)
Write-Host ("Identica a copia salva: {0}" -f $identical)
Write-Host ("Regras de saida inalteradas (contagem): {0}" -f $egressSame)

# Porta 22 deve voltar a ficar filtrada (so conta se o IP atual nao e o admin_cidr).
$client = New-Object Net.Sockets.TcpClient
try {
    $async = $client.BeginConnect($SshHost, 22, $null, $null)
    $reachable = ($async.AsyncWaitHandle.WaitOne(8000) -and $client.Connected)
}
catch { $reachable = $false }
finally { $client.Close() }
Write-Host ("Porta 22 acessivel deste IP: {0} (esperado False, salvo se este IP for o admin_cidr)" -f $reachable)

$state.status = if ($ok) { 'closed' } else { 'open' }
[IO.File]::WriteAllText($stateFile, ($state | ConvertTo-Json), $utf8)

if (-not $ok) {
    Write-Error 'A lista NAO voltou ao estado salvo. Confira na console da OCI e repita este script.'
    exit 1
}
Write-Host 'Janela SSH fechada e lista conferida.'
