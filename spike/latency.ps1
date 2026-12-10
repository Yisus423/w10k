$ErrorActionPreference = 'Stop'
$base = 'C:\Users\jesus\proyectos\w10k'
Add-Type -Path (Join-Path $base 'artifacts\smoke\W10k.Core.dll')
$exe = Join-Path $base 'bin\gitstatusd\usr\bin\gitstatusd.exe'
$c = [W10k.Git.GitStatusClient]::Start($exe, 1)
$null = $c.HandshakeAsync().GetAwaiter().GetResult()

function Measure-Dir([string]$dir, [int]$n) {
  $list = New-Object System.Collections.Generic.List[double]
  for ($i = 0; $i -lt $n; $i++) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = $c.GetStatusAsync($dir).GetAwaiter().GetResult()
    $sw.Stop(); $list.Add($sw.Elapsed.TotalMilliseconds)
  }
  $m = $list | Measure-Object -Minimum -Average -Maximum
  "{0,-28} repo={1,-5} min={2,7:N2} avg={3,7:N2} max={4,7:N2} ms" -f (Split-Path $dir -Leaf), $r.HasRepo, $m.Minimum, $m.Average, $m.Maximum
}
Measure-Dir $env:TEMP 12
Measure-Dir (Join-Path $base '..\powerlevel10k') 12
Measure-Dir $base 20
$c.DisposeAsync().AsTask().GetAwaiter().GetResult()

# baseline: git itself
foreach ($d in @($env:TEMP, (Join-Path $base '..\powerlevel10k'), $base)) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $null = & git -C $d status --porcelain=v2 2>$null
  $sw.Stop()
  "git-status {0,-28} {1,7:N2} ms" -f (Split-Path $d -Leaf), $sw.Elapsed.TotalMilliseconds
}