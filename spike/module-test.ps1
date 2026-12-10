$ErrorActionPreference = 'Stop'
$out = 'C:\Users\jesus\proyectos\w10k\out\W10k'
Set-Location 'C:\Users\jesus\proyectos\w10k'
Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

$sw = [Diagnostics.Stopwatch]::StartNew()
Import-Module (Join-Path $out 'W10k.psd1') -Force
"import     : " + [int]$sw.Elapsed.TotalMilliseconds + " ms"
$e = (Get-Module W10k).Invoke({ $script:engine })
$p = prompt
"call1      : " + ($p -replace "`e\[[0-9;]*m", '')
"cold       : " + [int]$sw.Elapsed.TotalMilliseconds + " ms (has-git=" + ($p -match 'feat/w10k-v1') + ")"

Start-Sleep -Milliseconds 1800
$sw.Restart()
$p = prompt
"call2      : " + ($p -replace "`e\[[0-9;]*m", '')
"warm       : " + [int]$sw.Elapsed.TotalMilliseconds + " ms (has-git=" + ($p -match 'feat/w10k-v1') + " cache=" + $e.CacheCount + ")"

Set-Location $env:TEMP
Start-Sleep -Milliseconds 800
$p = prompt
"temp1      : " + ($p -replace "`e\[[0-9;]*m", '')
Start-Sleep -Milliseconds 800
$p = prompt
"temp2      : " + ($p -replace "`e\[[0-9;]*m", '') + " (leak=" + ($p -match 'feat/') + ")"

Remove-Module W10k -Force
Start-Sleep -Milliseconds 800
"after-rem  : " + ((Get-Process gitstatusd -ErrorAction SilentlyContinue | Measure-Object).Count) + " daemon(s)"