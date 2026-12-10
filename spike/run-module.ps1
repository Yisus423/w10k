#requires -Version 7.4
# Loads the REAL w10k module in this terminal so the prompt is live.
# 1) type a few chars, wait ~1.5s (git should appear), keep typing/moving.
# 2) press Enter, then send %TEMP%\w10k-trace.log
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$module = Join-Path $root 'out\W10k\W10k.psd1'
if (-not (Test-Path $module)) { throw 'Build first: pwsh -NoProfile -File scripts\build-module.ps1' }

try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }
$env:W10K_TRACE = '1'
$trace = Join-Path $env:TEMP 'w10k-trace.log'
Remove-Item $trace -ErrorAction SilentlyContinue

Import-Module $module -Force

Write-Host ''
Write-Host '  w10k module loaded (ONE-LINE layout).' -ForegroundColor Cyan
Write-Host '  1) type:  echo hola' -ForegroundColor Gray
Write-Host '  2) DO NOT press Enter yet: wait ~1.5s, the git segment should appear in place' -ForegroundColor Gray
Write-Host '  3) move with Left/Right/Home/End, then press Enter' -ForegroundColor Gray
Write-Host "  Trace: $trace" -ForegroundColor Yellow
Write-Host ''