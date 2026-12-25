<#
.SYNOPSIS
  Reproducibly fetch the TaskFlow backend into .deps/TaskFlow (outside Git and build context).

.DESCRIPTION
  - If TASKFLOW_SOURCE is set, that path is used read-only and nothing is cloned.
  - Otherwise TaskFlow is cloned at TASKFLOW_REF (default: the verified baseline commit).
  - An existing checkout is never reset, cleaned or switched; if it is at a different commit
    the script stops and explains what to do.
#>
param(
    [string]$Destination,
    [string]$Ref
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Destination) { $Destination = Join-Path $repoRoot '.deps\TaskFlow' }
if (-not $Ref) { $Ref = if ($env:TASKFLOW_REF) { $env:TASKFLOW_REF } else { '4719b4bbe6a1cfff28fbd4e00d8bd1a8e9fb0df2' } }
$repoUrl = 'https://github.com/mousaamiri/TaskFlow.git'

if ($env:TASKFLOW_SOURCE) {
    if (-not (Test-Path -LiteralPath $env:TASKFLOW_SOURCE)) {
        Write-Error "TASKFLOW_SOURCE was set but does not exist: $($env:TASKFLOW_SOURCE)"
    }
    Write-Host "Using TASKFLOW_SOURCE read-only: $($env:TASKFLOW_SOURCE)"
    Write-Host "No clone, reset or checkout was performed."
    exit 0
}

function Get-HeadCommit([string]$path) {
    $out = & git -c "safe.directory=$path" -C $path rev-parse HEAD 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return $out.Trim()
}

if (Test-Path -LiteralPath $Destination) {
    if (-not (Test-Path -LiteralPath (Join-Path $Destination '.git'))) {
        Write-Error "Destination exists but is not a git checkout: $Destination. Refusing to overwrite."
    }
    $head = Get-HeadCommit $Destination
    if ($head -eq $Ref) {
        Write-Host "TaskFlow already present at $Ref in $Destination."
        exit 0
    }
    Write-Error @"
Existing checkout at $Destination is at '$head', expected '$Ref'.
This script will not reset, clean or switch an existing checkout.
Either set TASKFLOW_REF=$head, or remove that folder yourself and re-run.
"@
}

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    Write-Error 'git is required to fetch the TaskFlow backend.'
}

Write-Host "Cloning $repoUrl into $Destination ..."
& git clone --no-checkout $repoUrl $Destination
if ($LASTEXITCODE -ne 0) { Write-Error 'git clone failed (network access required).' }
& git -c "safe.directory=$Destination" -C $Destination fetch --depth 1 origin $Ref
if ($LASTEXITCODE -ne 0) { Write-Error "git fetch of $Ref failed." }
& git -c "safe.directory=$Destination" -C $Destination checkout --detach $Ref
if ($LASTEXITCODE -ne 0) { Write-Error "git checkout of $Ref failed." }

$head = Get-HeadCommit $Destination
if ($head -ne $Ref) { Write-Error "Checkout ended at '$head', expected '$Ref'." }
Write-Host "TaskFlow backend ready at $Ref in $Destination."
