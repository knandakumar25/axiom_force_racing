<#
.SYNOPSIS
One-shot Unity player export for Drift Circuit, run locally with the installed Unity Editor.
.DESCRIPTION
Run only after the owner names a target:  ./export.ps1 <linux|windows|web|android>
Inert by default: with no target (or "help") it prints usage and exits 0. It refuses
GitHub Actions. It builds through DriftCircuit.Editor.BuildScript.PerformBuild using the Editor
named by the UNITY_EDITOR environment variable (full path to Unity.exe), which needs the build
module for the chosen target. iOS and macOS need a native Mac workflow and are refused.
Output goes to ../Builds/<target>/.
.PARAMETER Target
One of linux, windows, web, android.
#>
param([string]$Target = 'help')
$ErrorActionPreference = 'Stop'

switch ($Target) {
    { $_ -in 'help', '-h', '--help' } { Write-Output 'After owner authorization: ./export.ps1 <linux|windows|web|android>'; exit 0 }
    'linux'   { $buildTarget = 'Linux64'; $output = 'AxiomForceRacing.x86_64' }
    'windows' { $buildTarget = 'Win64';   $output = 'AxiomForceRacing.exe' }
    'web'     { $buildTarget = 'WebGL';   $output = 'site' }
    'android' { $buildTarget = 'Android'; $output = 'AxiomForceRacing.aab' }
    { $_ -in 'ios', 'macos' } { Write-Error 'iOS and macOS signing require a native Mac workflow.'; exit 2 }
    default   { Write-Error 'Select one supported target: linux, windows, web, android.'; exit 2 }
}
if ($env:GITHUB_ACTIONS -eq 'true') { Write-Error 'Use a local invocation.'; exit 2 }

$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'DriftCircuit'
if (-not (Test-Path (Join-Path $project 'ProjectSettings\ProjectVersion.txt'))) { Write-Error "Unity project not found at $project."; exit 2 }
if (-not $env:UNITY_EDITOR -or -not (Test-Path $env:UNITY_EDITOR)) { Write-Error 'Set UNITY_EDITOR to the full path of Unity.exe.'; exit 2 }

$destination = Join-Path $root "Builds\$Target\$output"
New-Item -ItemType Directory -Force (Split-Path $destination) | Out-Null
& $env:UNITY_EDITOR -quit -batchmode -nographics -projectPath $project -buildTarget $buildTarget `
    -executeMethod DriftCircuit.Editor.BuildScript.PerformBuild -buildOutput $destination -logFile -
exit $LASTEXITCODE
