<#
.SYNOPSIS
  Bring up the full local TaskFlow environment (SQL Server + Mailpit + API + UI) with Docker Compose.

.DESCRIPTION
  - Fetches the backend at the verified commit (unless TASKFLOW_SOURCE is set).
  - On first run only, generates local secrets (SQL password, RS256 JWT key pair, local CA and
    per-service certificates) into .secrets/ and .env (both git-ignored). Secrets are never printed.
  - Later runs reuse .secrets/ and .env; secrets are not regenerated.
  - Requires: git, Docker with Compose v2, and openssl (Git for Windows bundles one).
#>
param(
    [switch]$NoUp
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$secretsDir = Join-Path $repoRoot '.secrets'
$certsDir = Join-Path $secretsDir 'certs'
$envFile = Join-Path $repoRoot '.env'

function Find-OpenSsl {
    $cmd = Get-Command openssl -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $gitOpenSsl = Join-Path $env:ProgramFiles 'Git\usr\bin\openssl.exe'
    if (Test-Path -LiteralPath $gitOpenSsl) { return $gitOpenSsl }
    throw 'openssl was not found. Install OpenSSL or Git for Windows and retry.'
}

function New-RandomBase64Url([int]$bytes) {
    $buffer = New-Object byte[] $bytes
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($buffer) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($buffer).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function Invoke-OpenSsl([string]$openssl, [string[]]$arguments) {
    & $openssl @arguments
    if ($LASTEXITCODE -ne 0) { throw "openssl failed: $($arguments -join ' ')" }
}

function New-Certificate([string]$openssl, [string]$name) {
    $key = Join-Path $certsDir "$name.key"
    $csr = Join-Path $certsDir "$name.csr"
    $crt = Join-Path $certsDir "$name.crt"
    $ext = Join-Path $certsDir "$name.ext"
    Set-Content -LiteralPath $ext -Value "subjectAltName=DNS:$name,DNS:localhost" -Encoding ascii
    Invoke-OpenSsl $openssl @('req', '-newkey', 'rsa:2048', '-nodes', '-keyout', $key, '-out', $csr, '-subj', "/CN=$name")
    Invoke-OpenSsl $openssl @(
        'x509', '-req', '-in', $csr, '-CA', (Join-Path $certsDir 'ca.crt'),
        '-CAkey', (Join-Path $certsDir 'ca.key'), '-CAcreateserial',
        '-out', $crt, '-days', '825', '-extfile', $ext)
    Remove-Item -LiteralPath $csr, $ext -ErrorAction SilentlyContinue
    return $crt
}

function Initialize-Secrets {
    if (Test-Path -LiteralPath $envFile) {
        Write-Host 'Using existing .env and .secrets (not regenerating secrets).'
        return
    }

    $openssl = Find-OpenSsl
    New-Item -ItemType Directory -Force -Path $certsDir | Out-Null
    Write-Host 'Generating local secrets and certificates (first run only)...'

    $sqlPassword = (New-RandomBase64Url 24) + 'Aa1!'
    $apiCertPassword = New-RandomBase64Url 18
    $uiCertPassword = New-RandomBase64Url 18

    $jwtPrivate = Join-Path $secretsDir 'jwt_private.pem'
    $jwtPublic = Join-Path $secretsDir 'jwt_public.pem'
    Invoke-OpenSsl $openssl @('genpkey', '-algorithm', 'RSA', '-pkeyopt', 'rsa_keygen_bits:2048', '-out', $jwtPrivate)
    Invoke-OpenSsl $openssl @('pkey', '-in', $jwtPrivate, '-pubout', '-out', $jwtPublic)

    Invoke-OpenSsl $openssl @(
        'req', '-x509', '-newkey', 'rsa:2048', '-nodes',
        '-keyout', (Join-Path $certsDir 'ca.key'),
        '-out', (Join-Path $certsDir 'ca.crt'),
        '-days', '825', '-subj', '/CN=TaskFlow Local Dev CA')

    New-Certificate $openssl 'api' | Out-Null
    New-Certificate $openssl 'ui' | Out-Null
    New-Certificate $openssl 'mailpit' | Out-Null

    Invoke-OpenSsl $openssl @(
        'pkcs12', '-export', '-out', (Join-Path $certsDir 'api.pfx'),
        '-inkey', (Join-Path $certsDir 'api.key'), '-in', (Join-Path $certsDir 'api.crt'),
        '-certfile', (Join-Path $certsDir 'ca.crt'), '-passout', "pass:$apiCertPassword")
    Invoke-OpenSsl $openssl @(
        'pkcs12', '-export', '-out', (Join-Path $certsDir 'ui.pfx'),
        '-inkey', (Join-Path $certsDir 'ui.key'), '-in', (Join-Path $certsDir 'ui.crt'),
        '-certfile', (Join-Path $certsDir 'ca.crt'), '-passout', "pass:$uiCertPassword")

    $privatePem = ((Get-Content -Raw -LiteralPath $jwtPrivate) -replace "`r`n", "`n").Trim() -replace "`n", '\n'
    $publicPem = ((Get-Content -Raw -LiteralPath $jwtPublic) -replace "`r`n", "`n").Trim() -replace "`n", '\n'

    $lines = @(
        'SQL_SA_PASSWORD=' + $sqlPassword
        'JWT_ACTIVE_KEY_ID=taskflow-local-1'
        "JWT_PRIVATE_KEY_PEM='$privatePem'"
        "JWT_PUBLIC_KEY_PEM='$publicPem'"
        'API_CERT_PASSWORD=' + $apiCertPassword
        'UI_CERT_PASSWORD=' + $uiCertPassword
        'TASKFLOW_TIMEZONE=Asia/Tehran'
    )
    Set-Content -LiteralPath $envFile -Value $lines -Encoding ascii
    Write-Host 'Secrets written to .secrets/ and .env (git-ignored). They will not be printed.'
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Docker is required. Install Docker Desktop (Compose v2) and retry.'
}

& (Join-Path $PSScriptRoot 'fetch-backend.ps1')
if ($LASTEXITCODE -ne 0) { throw 'fetch-backend.ps1 failed.' }

Initialize-Secrets

if ($NoUp) {
    Write-Host 'Secrets ready. Skipping compose up because -NoUp was given.'
    exit 0
}

Push-Location $repoRoot
try {
    & docker compose -f compose.full.yaml --env-file .env up -d --build
    if ($LASTEXITCODE -ne 0) { throw 'docker compose up failed.' }
}
finally {
    Pop-Location
}

Write-Host ''
Write-Host 'TaskFlow local environment is starting:'
Write-Host '  UI (HTTPS):      https://localhost:8443'
Write-Host '  Mailpit (HTTP):  http://localhost:8025'
Write-Host '  API is internal only (not published to the host).'
Write-Host ''
Write-Host 'The UI and API use a local CA at .secrets/certs/ca.crt.'
Write-Host 'Trust that CA manually if you want a clean HTTPS browser session (the scripts never add it for you).'
Write-Host 'First login: register an account, confirm email via Mailpit, then run the one-time bootstrap:'
Write-Host '  docker compose -f compose.full.yaml exec api dotnet TaskFlow.API.dll --bootstrap-superadmin <verified-email>'
