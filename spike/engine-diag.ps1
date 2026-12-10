$ErrorActionPreference = 'Stop'
$out = 'C:\Users\jesus\proyectos\w10k\out\W10k'
Set-Location 'C:\Users\jesus\proyectos\w10k'
Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

Import-Module (Join-Path $out 'W10k.psd1') -Force
$e = (Get-Module W10k).Invoke({ $script:engine })
$null = prompt
foreach ($ms in 200, 600, 1200, 2400) {
  Start-Sleep -Milliseconds $ms
  "{0,5}ms attempts={1} completed={2} cache={3} step={4} ensureErr={5} refreshErr={6}" -f `
    $ms, $e.RefreshAttempts, $e.RefreshCompleted, $e.CacheCount, $e.LastStep,
    ($e.LastEnsureError ?? '-'), ($e.LastRefreshError ?? '-')
}
"daemons    : " + ((Get-Process gitstatusd -ErrorAction SilentlyContinue | Measure-Object).Count)
Remove-Module W10k -Force