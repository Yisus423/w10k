#Requires -Version 7.4
# Builds the binary core and assembles a loadable module.
# -OutDir lets dev builds use a fresh folder while another shell holds the previous DLL loaded.
[CmdletBinding()]
param(
    [string]$OutDir,
    [switch]$SkipDaemon
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'out\W10k' }
$out = [IO.Path]::GetFullPath($OutDir)

New-Item -ItemType Directory -Force -Path $out | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $out 'gitstatusd') | Out-Null

Write-Host "building W10k.Core -> $out" -ForegroundColor Cyan
dotnet build (Join-Path $root 'src/W10k.Core') -c Release -o $out --nologo -v q | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed' }

Copy-Item -Force (Join-Path $root 'src/W10k.Module/W10k.psd1') $out
Copy-Item -Force (Join-Path $root 'src/W10k.Module/W10k.psm1') $out
Copy-Item -Force (Join-Path $root 'src/W10k.Module/StartupDiscovery.ps1') $out

if (-not $SkipDaemon) {
    $srcDaemon = Join-Path $root 'bin\gitstatusd'
    if (Test-Path $srcDaemon) {
        Copy-Item -Recurse -Force (Join-Path $srcDaemon '*') (Join-Path $out 'gitstatusd')
    } else {
        Write-Warning 'bin/gitstatusd missing; run scripts/fetch-gitstatusd.ps1'
    }
}
"module ready: $out"