<#
.SYNOPSIS
Starts the racing API with the settings in .env.

.DESCRIPTION
Django reads only environment variables, so this loads each NAME=value line of the .env file into
this process, then runs "manage.py serve" (which applies migrations first). Only non-secret
database settings are printed.

.PARAMETER EnvFile
The settings file. Defaults to .env in the repository root.

.PARAMETER CheckOnly
Load and report the settings without starting the server.
#>
param(
    [string]$EnvFile = (Join-Path $PSScriptRoot '..\.env'),
    [switch]$CheckOnly
)
$ErrorActionPreference = 'Stop'

if (-not (Test-Path $EnvFile)) {
    throw "No settings file at $EnvFile. Copy .env.example to .env and fill it in."
}
foreach ($line in Get-Content $EnvFile) {
    if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=(.*)$') {
        $name = $Matches[1]
        # Surrounding quotes belong to the file format, not to the value.
        $value = $Matches[2].Trim() -replace '^"(.*)"$', '$1' -replace "^'(.*)'$", '$1'
        Set-Item -Path "Env:$name" -Value $value
    }
}
# The game's default address is port 8001.
if (-not $env:PORT) { $env:PORT = '8001' }

Write-Host "Database: $($env:DB_USER)@$($env:DB_HOST):$($env:DB_PORT)/$($env:DB_NAME)"
Write-Host "API port: $($env:PORT)"
Write-Host "Epic client ID set: $([bool]$env:EPIC_CLIENT_ID)"
if ($CheckOnly) { return }

$backend = Join-Path $PSScriptRoot '..\backend'
& (Join-Path $backend '.venv\Scripts\python.exe') (Join-Path $backend 'manage.py') serve
