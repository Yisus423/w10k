#requires -Version 7.4
# Run THIS in Windows Terminal:  pwsh -NoExit -File spike\interactive.ps1
# It installs the spike prompt, then simulates an async git update 300 ms later
# and reports, on screen and in $env:TEMP\w10k-spike-interactive.log, whether
# InvokePrompt can redraw the line from a background context.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'src/W10k.Core/bin/Release/net9.0/W10k.Core.dll'
if (-not (Test-Path $dll)) { dotnet build (Join-Path $root 'src/W10k.Core') -c Release --nologo -v q | Out-Null }
Add-Type -Path $dll
Import-Module PSReadLine

$log = Join-Path $env:TEMP 'w10k-spike-interactive.log'
Remove-Item $log -ErrorAction SilentlyContinue
function Write-Log([string]$s) { Add-Content -Path $log -Value $s }

[W10k.PromptEngine]::Git = $null
[W10k.PromptEngine]::LastDurationMs = 0
function global:prompt { [W10k.PromptEngine]::Render($?) }

$canned =
  "1" + [char]31 + "1" + [char]31 + (Get-Location).Path + [char]31 + "deadbeef" + [char]31 + "main" +
  [char]31 + "origin/main" + [char]31 + "origin" + [char]31 + "https://example/x" + [char]31 + "" +
  [char]31 + "42" + [char]31 + "2" + [char]31 + "3" + [char]31 + "0" + [char]31 + "4" +
  [char]31 + "1" + [char]31 + "0" + [char]31 + "0" + [char]31 + "v1.0" +
  [char]31 + "0" + [char]31 + "1" + [char]31 + "1" + [char]31 + "origin" + [char]31 + "https://example/x" +
  [char]31 + "0" + [char]31 + "0" + [char]31 + "0" + [char]31 + "0" + [char]31 + "UTF-8" + [char]31 + "spike" + [char]30

Write-Log ("interactive: " + (-not [Console]::IsOutputRedirected))
Write-Log ("width: " + [Console]::WindowWidth)

function Start-AsyncGitUpdate([string]$variant) {
  switch ($variant) {
    'threadjob' {
      Start-ThreadJob -ArgumentList $log, $canned -ScriptBlock {
        param($log, $raw)
        Import-Module PSReadLine
        Start-Sleep -Milliseconds 300
        [W10k.PromptEngine]::Git = [W10k.Git.GitStatusProtocol]::Parse($raw)
        try { [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null); Add-Content $log 'threadjob:OK' }
        catch { Add-Content $log ('threadjob:FAIL ' + $_.Exception.GetType().FullName + ' :: ' + $_.Exception.Message) }
      } | Out-Null
    }
    'task' {
      [System.Threading.Tasks.Task]::Run([Action]{
        Start-Sleep -Milliseconds 300
        [W10k.PromptEngine]::Git = [W10k.Git.GitStatusProtocol]::Parse($canned)
        try { [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null); Add-Content $log 'task:OK' }
        catch { Add-Content $log ('task:FAIL ' + $_.Exception.GetType().FullName + ' :: ' + $_.Exception.Message) }
      }) | Out-Null
    }
    'event' {
      $timer = [System.Timers.Timer]::new(300)
      $timer.AutoReset = $false
      Register-ObjectEvent -InputObject $timer -EventName Elapsed -MessageData $canned -Action {
        $raw = $Event.MessageData
        [W10k.PromptEngine]::Git = [W10k.Git.GitStatusProtocol]::Parse($raw)
        try { [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null); Add-Content $log 'event:OK' }
        catch { Add-Content $log ('event:FAIL ' + $_.Exception.GetType().FullName + ' :: ' + $_.Exception.Message) }
        $EventSubscriber | Unregister-Event
      } | Out-Null
      $timer.Start()
    }
  }
}

Write-Host ""
Write-Host "w10k spike prompt installed." -ForegroundColor Cyan
Write-Host "Type some text, press Backspace/Left/Right, then check the log." -ForegroundColor Gray
Write-Host "Firing all three async variants now (thread-job, Task.Run, PS event)..." -ForegroundColor Gray
Start-AsyncGitUpdate 'threadjob'
Start-AsyncGitUpdate 'task'
Start-AsyncGitUpdate 'event'
Write-Host "Log: $log" -ForegroundColor Yellow
Write-Host ""