#requires -Version 7.4
# Headless probe: what is observable without an interactive console.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'src/W10k.Core/bin/Release/net9.0/W10k.Core.dll'
if (-not (Test-Path $dll)) {
  dotnet build (Join-Path $root 'src/W10k.Core') -c Release --nologo -v q | Out-Null
}
Add-Type -Path $dll
Import-Module PSReadLine -ErrorAction SilentlyContinue

$ok = [W10k.PromptEngine]::Render($true)
$width = -1
try { $width = [Console]::WindowWidth } catch { $width = -2 }
"rendered-len       : " + $ok.Length
"visible-len        : " + [W10k.Ansi]::VisibleLength($ok)
"has-ansi           : " + $ok.Contains([string][char]27 + '[')
"console-redirected : " + [Console]::IsOutputRedirected
"window-width       : " + $width

$t = [Microsoft.PowerShell.PSConsoleReadLine]
"invokePrompt-found : " + [bool]($t.GetMethod('InvokePrompt'))

$log = Join-Path $env:TEMP 'w10k-spike-probe.log'
Remove-Item $log -ErrorAction SilentlyContinue
$job = Start-ThreadJob -ArgumentList $log -ScriptBlock {
  param($log)
  Import-Module PSReadLine
  $lines = @()
  try { [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt($null, $null); $lines += 'threadjob:OK' }
  catch { $lines += ('threadjob:FAIL ' + $_.Exception.GetType().FullName + ' :: ' + $_.Exception.Message) }
  $lines | Set-Content $log
}
$null = Wait-Job $job
$null = Receive-Job $job
"--- background InvokePrompt ---"
Get-Content $log -ErrorAction SilentlyContinue