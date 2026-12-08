<#
.SYNOPSIS
  Checks the Unity project for broken .meta files and script references.

.DESCRIPTION
  Runs check_unity_project.py (read-only) from the unity-csharp-scripting agent skill through uv.
  Findings under Assets/SyntyStudios are ignored: the licensed vendor art is local only, is not
  edited here and ships assets whose scripts it does not include.
  Exit code 0 means no errors in project files, 1 means errors, 2 means the check could not run.

.PARAMETER Checker
  Path to check_unity_project.py.
#>
param(
    [string]$Checker = (Join-Path $HOME '.claude/skills/unity-csharp-scripting/scripts/check_unity_project.py')
)

if (-not (Get-Command uv -ErrorAction SilentlyContinue)) { Write-Error 'uv is not installed.'; exit 2 }
if (-not (Test-Path $Checker)) { Write-Error "Checker not found: $Checker"; exit 2 }

$env:PYTHONIOENCODING = 'utf-8'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$project = Join-Path $PSScriptRoot '../DriftCircuit'
$json = & uv run --no-project $Checker $project --json --max-issues 0 | Out-String
try { $report = $json | ConvertFrom-Json -ErrorAction Stop }
catch { Write-Error "The checker did not return a report: $json"; exit 2 }

$vendor = 'Assets[\\/]+SyntyStudios[\\/]'
$errors = @($report.errors | Where-Object { ($_ | ConvertTo-Json -Compress) -notmatch $vendor })
$warnings = @($report.warnings | Where-Object { ($_ | ConvertTo-Json -Compress) -notmatch $vendor })
$errors | ForEach-Object { 'ERROR ' + ($_ | ConvertTo-Json -Compress) }
$warnings | ForEach-Object { 'WARNING ' + ($_ | ConvertTo-Json -Compress) }
"Project files: $($errors.Count) errors, $($warnings.Count) warnings ($($report.files_checked) files checked)."
if ($errors.Count -gt 0) { exit 1 }
exit 0
