$ErrorActionPreference = 'Stop'
$out = 'C:\Users\jesus\proyectos\w10k\out\W10k-test'

Import-Module PSReadLine -ErrorAction SilentlyContinue
Add-Type -Path (Join-Path $out 'W10k.Core.dll')
"CanRedraw(psrl loaded) : " + [W10k.Engine]::CanRedraw

"--- daemon layout ---"
Get-ChildItem -Recurse (Join-Path $out 'gitstatusd') -File | ForEach-Object { $_.FullName.Substring($out.Length + 1) }

Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Set-Location 'C:\Users\jesus\proyectos\w10k'
Import-Module (Join-Path $out 'W10k.psd1') -Force
$e = (Get-Module W10k).Invoke({ $script:engine })
$p = prompt
Start-Sleep -Milliseconds 3000
$p = prompt
"has-git   : " + ($p -match 'feat/w10k-v1')
"cache     : " + $e.CacheCount + " completed=" + $e.RefreshCompleted + " step=" + $e.LastStep
"ensureErr : " + ($e.LastEnsureError ?? '-')
"refreshErr: " + ($e.LastRefreshError ?? '-')
"rendered  : " + ($p -replace "`e\[[0-9;]*m", '')
Remove-Module W10k -Force