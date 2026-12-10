$ErrorActionPreference = 'Stop'
$out = 'C:\Users\jesus\proyectos\w10k\out\W10k'
Add-Type -Path (Join-Path $out 'W10k.Core.dll')
$exe = Join-Path $out 'gitstatusd\usr\bin\gitstatusd.exe'
$repo = 'C:\Users\jesus\proyectos\w10k'

for ($run = 1; $run -le 3; $run++) {
  Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 200
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $c = [W10k.Git.GitStatusClient]::Start($exe)
  $tStart = $sw.Elapsed.TotalMilliseconds
  $t = $c.GetStatusAsync($repo)
  $null = $t.Wait(8000)
  $first = $sw.Elapsed.TotalMilliseconds - $tStart
  $times = @()
  for ($i = 0; $i -lt 4; $i++) {
    $s2 = [Diagnostics.Stopwatch]::StartNew()
    $null = $c.GetStatusAsync($repo).Wait(8000)
    $times += [math]::Round($s2.Elapsed.TotalMilliseconds, 1)
  }
  "run{0}: start={1,7:N1}ms first={2,7:N1}ms  warm=[{3}]" -f $run, $tStart, $first, ($times -join ', ')
  try { $c.DisposeAsync().AsTask().Wait(2000) | Out-Null } catch { }
}
Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue