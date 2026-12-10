#requires -Version 7.4
# Run in Windows Terminal:  pwsh -NoExit -File spike\interactive.ps1        (powerline glyph)
#                    or:    pwsh -NoExit -File spike\interactive.ps1 -Ascii (pure ASCII)
# Installs the spike prompt, then redraws it asynchronously and records, in
# $env:TEMP\w10k-spike-interactive.log, whether the redraw kept the cursor sane.
param([switch]$Ascii)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'artifacts\smoke\W10k.Core.dll'
if (-not (Test-Path $dll)) { dotnet build (Join-Path $root 'src/W10k.Core') -c Release -o (Join-Path $root 'artifacts/smoke') --nologo -v q | Out-Null }
Add-Type -Path $dll
Import-Module PSReadLine

$utf8 = [System.Text.UTF8Encoding]::new($false)
try { [Console]::OutputEncoding = $utf8 } catch { }
$env:W10K_SPIKE_ASCII = if ($Ascii) { '1' } else { '0' }

$log = Join-Path $env:TEMP 'w10k-spike-interactive.log'
Remove-Item $log -ErrorAction SilentlyContinue
function Write-Log([string]$s) { Add-Content -Path $log -Value $s }

[W10k.PromptEngine]::Git = $null
[W10k.PromptEngine]::LastDurationMs = 0
function global:prompt { [W10k.PromptEngine]::Render($?) }

$null = [W10k.PromptEngine]::Render($true)

Write-Log ("time            : " + (Get-Date -Format o))
Write-Log ("pwsh            : " + $PSVersionTable.PSVersion)
Write-Log ("interactive     : " + (-not [Console]::IsOutputRedirected))
Write-Log ("console-cp      : " + [Console]::OutputEncoding.CodePage + " (" + [Console]::OutputEncoding.WebName + ")")
Write-Log ("window-width    : " + [Console]::WindowWidth)
Write-Log ("ascii-mode      : " + $Ascii)
Write-Log ("expected-line1  : " + [W10k.PromptEngine]::LastLine1Visible)

$canned =
  '1' + [char]31 + '1' + [char]31 + (Get-Location).Path + [char]31 + 'deadbeef' + [char]31 + 'main' +
  [char]31 + 'origin/main' + [char]31 + 'origin' + [char]31 + 'https://example/x' + [char]31 + '' +
  [char]31 + '42' + [char]31 + '2' + [char]31 + '3' + [char]31 + '0' + [char]31 + '4' +
  [char]31 + '1' + [char]31 + '0' + [char]31 + '0' + [char]31 + 'v1.0' +
  [char]31 + '0' + [char]31 + '1' + [char]31 + '1' + [char]31 + 'origin' + [char]31 + 'https://example/x' +
  [char]31 + '0' + [char]31 + '0' + [char]31 + '0' + [char]31 + '0' + [char]31 + 'UTF-8' + [char]31 + 'spike' + [char]30

function Start-Update([string]$name, [int]$delayMs, [int]$times, [int]$gapMs) {
  Start-ThreadJob -ArgumentList $log, $canned, $name, $delayMs, $times, $gapMs -ScriptBlock {
    param($log, $raw, $name, $delayMs, $times, $gapMs)
    Import-Module PSReadLine
    Start-Sleep -Milliseconds $delayMs
    for ($i = 0; $i -lt $times; $i++) {
      [W10k.PromptEngine]::Git = [W10k.Git.GitStatusProtocol]::Parse($raw)
      $before = "$([Console]::CursorLeft),$([Console]::CursorTop)"
      try {
        [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null)
        $after = "$([Console]::CursorLeft),$([Console]::CursorTop)"
        Add-Content $log ("{0}#{1}:OK cursor {2} -> {3}" -f $name, $i, $before, $after)
      } catch {
        Add-Content $log ("{0}#{1}:FAIL {2} :: {3}" -f $name, $i, $_.Exception.GetType().Name, $_.Exception.Message)
      }
      Start-Sleep -Milliseconds $gapMs
    }
  } | Out-Null
}

function Start-Event([int]$delayMs) {
  $timer = [System.Timers.Timer]::new($delayMs)
  $timer.AutoReset = $false
  Register-ObjectEvent -InputObject $timer -EventName Elapsed -MessageData $canned -Action {
    $raw = $Event.MessageData
    [W10k.PromptEngine]::Git = [W10k.Git.GitStatusProtocol]::Parse($raw)
    try {
      [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null)
      Add-Content $log 'event:OK'
    } catch {
      Add-Content $log ('event:FAIL ' + $_.Exception.GetType().Name + ' :: ' + $_.Exception.Message)
    }
    $EventSubscriber | Unregister-Event
  } | Out-Null
  $timer.Start()
}

Write-Host ''
Write-Host '  w10k spike prompt installed.' -ForegroundColor Cyan
Write-Host '  1) type:  abcdefghij' -ForegroundColor Gray
Write-Host '  2) wait ~1.5s (the git segment should appear without moving your cursor)' -ForegroundColor Gray
Write-Host '  3) press Left/Right/Home/End/Backspace a few times' -ForegroundColor Gray
Write-Host '  4) then press Enter twice' -ForegroundColor Gray
Write-Host ''
Write-Host '  Firing: single(300ms), burst(5x every 150ms), event(500ms)' -ForegroundColor Gray
Write-Host "  Log: $log" -ForegroundColor Yellow
Write-Host ''

Start-Update 'single' 300 1 0
Start-Update 'burst'  400 5 150
Start-Event 500