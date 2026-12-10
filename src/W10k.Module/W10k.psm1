#Requires -Version 7.4
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$dll = Join-Path $PSScriptRoot 'W10k.Core.dll'
if (-not (Test-Path $dll)) {
    throw "W10k.Core.dll is missing next to W10k.psm1. Run scripts/build-module.ps1."
}

# Loaded from an already-built file so the module stays dependency-free.
Add-Type -Path $dll

$script:engine = [W10k.Engine]::Start($PSScriptRoot)
$script:engine.TwoLine = $false
$script:engine.Ascii   = $false

# PowerShell's location is the source of truth; Environment.CurrentDirectory can diverge.
function global:prompt {
    $script:engine.Render($?, $PWD.ProviderPath)
}

try { $script:engine.WarmUp($PWD.ProviderPath) } catch { }

$ExecutionContext.SessionState.Module.OnRemove = {
    try { $script:engine.Dispose() } catch { }
}
