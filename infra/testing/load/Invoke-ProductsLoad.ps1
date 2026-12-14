<#
.SYNOPSIS
Executa o cenario "products" (k6) contra o ambiente publicado com conta sintetica de Mentorado.

.DESCRIPTION
Roteiro do mantenedor da T008. Fluxo:
  1. autentica o Administrador (credenciais somente em variaveis de ambiente da sessao);
  2. cria a conta sintetica de Mentorado (POST /api/Usuarios, responsavel = Administrador);
  3. aprova a conta (PATCH /api/Usuarios/{id}/aprovar) e obtem o token (POST /api/Auth/login);
  4. roda o cenario products com 1, 3 e 5 VUs por 60 s cada;
  5. imprime uma linha JSON agregada por execucao (sem URL, token, senha ou corpo);
  6. no finally, SEMPRE remove a conta (DELETE /api/Usuarios/{id}), confere a remocao e limpa o ambiente.

Variaveis de ambiente exigidas (defina na sessao; nunca em arquivo versionado):
  LABON_ADMIN_EMAIL     e-mail do Administrador
  LABON_ADMIN_PASSWORD  senha do Administrador

Interrompe as execucoes seguintes se error_rate passar de 0,05 (o proprio k6 tambem aborta).
Requer k6 no PATH ou Docker (imagem grafana/k6).
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'https://labon.nmvr.me',
    [int[]]$Vus = @(1, 3, 5),
    [ValidateRange(15, 120)][int]$DurationSeconds = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

foreach ($name in 'LABON_ADMIN_EMAIL', 'LABON_ADMIN_PASSWORD') {
    if (-not [Environment]::GetEnvironmentVariable($name)) {
        throw "Defina a variavel de ambiente $name na sessao antes de executar."
    }
}
if ($BaseUrl -notmatch '^https://[A-Za-z0-9.-]+(:[0-9]{1,5})?$') {
    throw 'BaseUrl deve ser uma origem HTTPS sem caminho.'
}
foreach ($v in $Vus) { if ($v -lt 1 -or $v -gt 5) { throw 'Cada valor de Vus deve ficar entre 1 e 5.' } }

$loadDir = $PSScriptRoot
$useDocker = $null -eq (Get-Command k6 -ErrorAction SilentlyContinue)
if ($useDocker -and $null -eq (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Instale o k6 ou o Docker para executar o cenario.'
}

function Invoke-Api {
    param([string]$Method, [string]$Path, $Body, [string]$Token)
    $headers = @{}
    if ($Token) { $headers['Authorization'] = "Bearer $Token" }
    $params = @{ Method = $Method; Uri = "$BaseUrl$Path"; Headers = $headers; TimeoutSec = 30; MaximumRedirection = 0 }
    if ($null -ne $Body) {
        $params['Body'] = ($Body | ConvertTo-Json -Compress)
        $params['ContentType'] = 'application/json'
    }
    try {
        Invoke-RestMethod @params
    }
    catch {
        # Nunca ecoar corpo da resposta nem cabecalhos: somente metodo, rota logica e status.
        $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 'sem resposta' }
        throw "Falha em $Method $($Path -replace '/[0-9]+', '/{id}'): HTTP $status"
    }
}

function New-RandomSecret {
    $chars = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'.ToCharArray()
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    (($bytes | ForEach-Object { $chars[$_ % $chars.Length] }) -join '') + '!9a'
}

$adminToken = $null
$accountId = $null
$removed = $false
try {
    $login = Invoke-Api -Method POST -Path '/api/Auth/login' -Body @{
        email = $env:LABON_ADMIN_EMAIL; password = $env:LABON_ADMIN_PASSWORD }
    $adminToken = $login.token
    if (-not $adminToken) { throw 'Login do Administrador nao devolveu token.' }

    $syntheticEmail = "carga.sintetica.$([guid]::NewGuid().ToString('N').Substring(0, 12))@example.com"
    $syntheticPassword = New-RandomSecret
    $created = Invoke-Api -Method POST -Path '/api/Usuarios' -Body @{
        nomeCompleto = 'Conta Sintetica de Carga'; email = $syntheticEmail; senha = $syntheticPassword
        responsavelEmail = $env:LABON_ADMIN_EMAIL; nivelUsuario = 'Mentorado'; tipoUsuario = 'Academico'
        instituicao = 'Sintetica'; cidade = 'Sintetica'; curso = 'Sintetico' }
    $accountId = [int]$created.id

    Invoke-Api -Method PATCH -Path "/api/Usuarios/$accountId/aprovar" -Token $adminToken | Out-Null

    $mentee = Invoke-Api -Method POST -Path '/api/Auth/login' -Body @{
        email = $syntheticEmail; password = $syntheticPassword }
    if (-not $mentee.token) { throw 'Login da conta sintetica nao devolveu token.' }
    $env:TOKEN = $mentee.token

    foreach ($vusCount in $Vus) {
        $start = [DateTime]::UtcNow
        $k6Args = @('run', '--quiet',
            '-e', "BASE_URL=$BaseUrl", '-e', 'ALLOW_REMOTE=yes', '-e', 'SCENARIO=products',
            '-e', "VUS=$vusCount", '-e', "DURATION_SECONDS=$DurationSeconds")
        $previous = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            if ($useDocker) {
                $out = & docker run --rm -e TOKEN -v "${loadDir}:/load:ro" grafana/k6 @k6Args /load/scenarios.js 2>$null
            }
            else {
                $out = & k6 @k6Args (Join-Path $loadDir 'scenarios.js') 2>$null
            }
        }
        finally { $ErrorActionPreference = $previous }
        $end = [DateTime]::UtcNow

        $line = @($out | Where-Object { $_ -match '^\{.*\}$' }) | Select-Object -Last 1
        if (-not $line) { throw "Execucao com $vusCount VUs sem linha JSON agregada." }
        $summary = $line | ConvertFrom-Json
        [ordered]@{
            cenario = 'products'; vus = $vusCount; duracao_s = $DurationSeconds
            inicio_utc = $start.ToString('o'); fim_utc = $end.ToString('o')
            requests = $summary.requests; p95_ms = $summary.p95_ms; p99_ms = $summary.p99_ms
            error_rate = $summary.error_rate
        } | ConvertTo-Json -Compress

        if ($null -eq $summary.error_rate -or [double]$summary.error_rate -gt 0.05) {
            Write-Warning 'error_rate acima de 5% (ou sem amostra): interrompendo as demais execucoes.'
            break
        }
    }
}
finally {
    Remove-Item Env:TOKEN -ErrorAction SilentlyContinue
    if ($null -ne $accountId) {
        try {
            if (-not $adminToken) { throw 'sem token de Administrador' }
            Invoke-Api -Method DELETE -Path "/api/Usuarios/$accountId" -Token $adminToken | Out-Null
            $removed = $true
        }
        catch { Write-Warning "Remocao da conta sintetica FALHOU ($($_.Exception.Message)). Remova-a manualmente pelo Administrador." }
        if ($removed) {
            try {
                Invoke-Api -Method GET -Path "/api/Usuarios/$accountId" -Token $adminToken | Out-Null
                Write-Warning 'A conta sintetica ainda existe apos o DELETE.'
            }
            catch { Write-Host 'Conta sintetica removida e confirmada (consulta devolve 404).' }
        }
    }
    if ($adminToken) {
        try { Invoke-Api -Method POST -Path '/api/Auth/logout' -Token $adminToken | Out-Null } catch { }
    }
}
