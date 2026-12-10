#requires -Version 7.4
# One run, two phases:
#   A) ONE-LINE prompt  -> async redraw at 400ms
#   B) TWO-LINE prompt  -> async redraw 400ms after switching
# Type a few chars immediately and do NOT press Enter until told.
param([switch]$Ascii)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'artifacts\smoke\W10k.Core.dll'
if (-not (Test-Path $dll)) { dotnet build (Join-Path $root 'src/W10k.Core') -c Release -o (Join-Path $root 'artifacts/smoke') --nologo -v q | Out-Null }
Add-Type -Path $dll
Import-Module PSReadLine

try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }
$env:W10K_SPIKE_ASCII = if ($Ascii) { '1' } else { '0' }

$log = Join-Path $env:TEMP 'w10k-spike-interactive.log'
Remove-Item $log -ErrorAction SilentlyContinue
function Write-Log([string]$s) { Add-Content -Path $log -Value $s }

[W10k.PromptEngine]::Git = $null
[W10k.PromptEngine]::LastDurationMs = 0
function global:prompt { [W10k.PromptEngine]::Render($?) }

$null = [W10k.PromptEngine]::Render($true)
Write-Log ("time           : " + (Get-Date -Format o))
Write-Log ("pwsh           : " + $PSVersionTable.PSVersion)
Write-Log ("interactive    : " + (-not [Console]::IsOutputRedirected))
Write-Log ("console-cp     : " + [Console]::OutputEncoding.CodePage)
Write-Log ("window-width   : " + [Console]::WindowWidth)
Write-Log ("ascii-mode     : " + $Ascii)
Write-Log ("start-cwd      : " + (Get-Location).Path)

$canned =
  '1' + [char]31 + '1' + [char]31 + (Get-Location).Path + [char]31 + 'deadbeef' + [char]31 + 'main' +
  [char]31 + 'origin/main' + [char]31 + 'origin' + [char]31 + 'https://example/x' + [char]31 + '' +
  [char]31 + '42' + [char]31 + '2' + [char]31 + '3' + [char]31 + '0' + [char]31 + '4' +
  [char]31 + '1' + [char]31 + '0' + [char]31 + '0' + [char]31 + 'v1.0' +
  [char]31 + '0' + [char]31 + '1' + [char]31 + '1' + [char]31 + 'origin' + [char]31 + 'https://example/x' +
  [char]31 + '0' + [char]31 + '0' + [char]31 + '0' + [char]31 + '0' + [char]31 + 'UTF-8' + [char]31 + 'spike' + [char]30

function Start-Update([string]$name, [int]$delayMs, [string]$single) {
  Start-ThreadJob -ArgumentList $log, $canned, $name, $delayMs, $single -ScriptBlock {
    param($log, $raw, $name, $delayMs, $single)
    Import-Module PSReadLine
    [Environment]::SetEnvironmentVariable('W10K_SPIKE_SINGLE', $single, 'Process')
    Start-Sleep -Milliseconds $delayMs
    [W10k.PromptEngine]::Git = [W10k.Git.GitStatusProtocol]::Parse($raw)
    $before = "$([Console]::CursorLeft),$([Console]::CursorTop)"
    try {
      [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null)
      $after = "$([Console]::CursorLeft),$([Console]::CursorTop)"
      Add-Content $log ("{0}:OK cursor {1} -> {2} (lines={3}, line1width={4})" -f $name, $before, $after, [W10k.PromptEngine]::LastLineCount, [W10k.PromptEngine]::LastLine1Visible)
    } catch {
      Add-Content $log ("{0}:FAIL {1} :: {2}" -f $name, $_.Exception.GetType().Name, $_.Exception.Message)
    }
  } | Out-Null
}

Write-Host ''
Write-Host '  Type "abcde" NOW and then just wait ~4 seconds. Do not press Enter.' -ForegroundColor Cyan
Write-Host '  Phase A = one-line prompt, Phase B = two-line prompt.' -ForegroundColor Gray
Write-Host ''
[Environment]::SetEnvironmentVariable('W10K_SPIKE_SINGLE', '1', 'Process')
Start-Update 'A-single' 1200 '1'
Start-Update 'B-two'    3200 '0'
Start-Sleep -Milliseconds 4200
Write-Host ''
Write-Host '  Now press Enter to finish, then send the log.' -ForegroundColor Yellow
Write-Host "  Log: $log" -ForegroundColor Yellow
Write-Host ''