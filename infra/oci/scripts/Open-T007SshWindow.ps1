<#
.SYNOPSIS
Abre a janela SSH temporaria (regra TCP/22 /32 do IP publico atual) na labon-public-security-list.

.DESCRIPTION
  1. confere o perfil OCI e le a security list;
  2. exige o estado esperado de 4 regras de entrada (443/UDP, 443/TCP, 80/TCP e 22/TCP so para um CIDR);
  3. grava a copia JSON da lista e um arquivo de estado FORA do repositorio;
  4. acrescenta uma regra 22/TCP para <IP publico atual>/32 (sem tocar nas regras de saida).
Feche depois com Close-T007SshWindow.ps1 (mesmos parametros).

Identificacao da lista: -SecurityListId (ou LABON_OCI_SECURITY_LIST_ID), ou -CompartmentId
(ou LABON_OCI_COMPARTMENT_ID) para buscar por nome (labon-public-security-list).
Nenhum OCID e gravado no repositorio.
#>
[CmdletBinding()]
param(
    [string]$ProfileName = $(if ($env:OCI_CLI_PROFILE) { $env:OCI_CLI_PROFILE } else { 'DEFAULT' }),
    [string]$ConfigFile = $env:OCI_CLI_CONFIG_FILE,
    [string]$SecurityListId = $env:LABON_OCI_SECURITY_LIST_ID,
    [string]$CompartmentId = $env:LABON_OCI_COMPARTMENT_ID,
    [string]$SecurityListName = 'labon-public-security-list',
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'LabOn/t007-ssh-window'),
    [string]$PublicIp = ''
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

if ($PublicIp) {
    if ($PublicIp -notmatch '^(\d{1,3}\.){3}\d{1,3}$') { throw 'PublicIp invalido.' }
}
else {
    foreach ($url in 'https://checkip.amazonaws.com', 'https://api.ipify.org') {
        try { $PublicIp = (Invoke-RestMethod -Uri $url -TimeoutSec 10).ToString().Trim(); break } catch { }
    }
    if ($PublicIp -notmatch '^(\d{1,3}\.){3}\d{1,3}$') { throw 'Nao foi possivel descobrir o IP publico; use -PublicIp.' }
}

if (-not $SecurityListId) {
    if (-not $CompartmentId) { throw 'Informe -SecurityListId ou -CompartmentId (ou as variaveis LABON_OCI_*).' }
    $found = Invoke-Oci @('network', 'security-list', 'list', '--compartment-id', $CompartmentId, '--display-name', $SecurityListName, '--all')
    $items = @($found.data)
    if ($items.Count -ne 1) { throw "Esperava 1 security list '$SecurityListName', encontrei $($items.Count)." }
    $SecurityListId = $items[0].id
}

$current = Invoke-Oci @('network', 'security-list', 'get', '--security-list-id', $SecurityListId)
$rules = @($current.data.'ingress-security-rules')
$keys = $rules | ForEach-Object { Get-RuleKey $_ }
$expectedOpen = @('6|0.0.0.0/0|443-443|False', '6|0.0.0.0/0|80-80|False', '17|0.0.0.0/0|443-443|False')
$ssh = @($rules | Where-Object { $_.protocol -eq '6' -and $_.'tcp-options' -and $_.'tcp-options'.'destination-port-range'.min -eq 22 })
$missing = $expectedOpen | Where-Object { $keys -notcontains $_ }
if ($rules.Count -ne 4 -or $missing -or $ssh.Count -ne 1 -or $ssh[0].source -eq '0.0.0.0/0') {
    throw 'A lista nao esta no estado esperado (4 regras: 443/UDP, 443/TCP, 80/TCP e 22/TCP so para admin_cidr). Nada foi alterado.'
}

$stateFile = Join-Path $StateDir 'state.json'
if (Test-Path -LiteralPath $stateFile) {
    $prev = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
    if ($prev.status -eq 'open') { throw "Ja existe uma janela aberta (estado em $stateFile). Rode Close-T007SshWindow.ps1 antes." }
}
New-Item -ItemType Directory -Force -Path $StateDir | Out-Null

$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$backupFile = Join-Path $StateDir "security-list-before-$stamp.json"
$utf8 = New-Object Text.UTF8Encoding($false)
[IO.File]::WriteAllText($backupFile, ($current | ConvertTo-Json -Depth 20), $utf8)

$cidr = "$PublicIp/32"
$added = $false
if ($ssh[0].source -eq $cidr) {
    Write-Host "O IP atual ($cidr) ja e o admin_cidr: nenhuma regra acrescentada."
}
else {
    $newRule = [ordered]@{
        description    = 'T007 temporary SSH window'
        'is-stateless' = $false
        protocol       = '6'
        source         = $cidr
        'source-type'  = 'CIDR_BLOCK'
        'tcp-options'  = @{ 'destination-port-range' = @{ min = 22; max = 22 } }
    }
    $rulesJson = Join-Path $StateDir "ingress-with-ssh-$stamp.json"
    $payload = @($current.data.'ingress-security-rules') + @($newRule)
    [IO.File]::WriteAllText($rulesJson, (ConvertTo-Json -InputObject $payload -Depth 20), $utf8)
    $uri = 'file://' + ($rulesJson -replace '\\', '/')
    Invoke-Oci @('network', 'security-list', 'update', '--security-list-id', $SecurityListId, '--ingress-security-rules', $uri, '--force') | Out-Null
    Remove-Item -LiteralPath $rulesJson -Force
    $added = $true
}

$state = [ordered]@{
    status        = 'open'
    openedAtUtc   = (Get-Date).ToUniversalTime().ToString('o')
    securityList  = $SecurityListId
    backupFile    = $backupFile
    addedRule     = $added
    sshCidr       = $cidr
    profile       = $ProfileName
}
[IO.File]::WriteAllText($stateFile, ($state | ConvertTo-Json), $utf8)

Write-Host "Janela SSH aberta para $cidr as $((Get-Date).ToUniversalTime().ToString('HH:mm:ss')) UTC."
Write-Host "Copia da lista: $backupFile"
Write-Host 'Feche ao terminar: .\infra\oci\scripts\Close-T007SshWindow.ps1 (mesmos parametros).'
