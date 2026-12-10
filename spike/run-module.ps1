#requires -Version 7.4
# Loads the REAL w10k module in this terminal so the prompt is live.
# git status is fetched with a short bounded wait, so it never blocks the cursor.
# A fresh shell may show no git on the very first prompt until gitstatusd warms
# up (~1s); every prompt after a command shows the current state.
param([string]$ModuleDir)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $ModuleDir) { $ModuleDir = Join-Path $root 'out\W10k' }
$module = Join-Path $ModuleDir 'W10k.psd1'
if (-not (Test-Path $module)) { throw 'Build first: pwsh -NoProfile -File scripts\build-module.ps1' }

try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }

Import-Module $module -Force

Write-Host ''
Write-Host '  w10k module loaded (ONE-LINE layout).' -ForegroundColor Cyan
Write-Host '  Run any command; the next prompt shows current git state.' -ForegroundColor Gray
Write-Host '  Try: echo hola   then   cd $env:TEMP   then   cd -' -ForegroundColor Gray
Write-Host ''
