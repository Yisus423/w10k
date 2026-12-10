$ErrorActionPreference = 'Stop'
$base = 'C:\Users\jesus\proyectos\w10k'
Add-Type -Path (Join-Path $base 'artifacts\smoke\W10k.Core.dll')
$exe = Join-Path $base 'bin\gitstatusd\usr\bin\gitstatusd.exe'
$c = [W10k.Git.GitStatusClient]::Start($exe, 1)
"pid        : " + $c.ProcessId
"handshake  : " + $c.HandshakeAsync().GetAwaiter().GetResult()
$r = $c.GetStatusAsync($base).GetAwaiter().GetResult()
"hasRepo    : " + $r.HasRepo
"branch     : " + $r.LocalBranch
"head       : " + $r.HeadOid
"index      : " + $r.IndexSize
"staged     : " + $r.NumStaged
"unstaged   : " + $r.NumUnstaged
"untracked  : " + $r.NumUntracked
"summary    : " + $r.CommitSummary
$n = $c.GetStatusAsync($env:TEMP).GetAwaiter().GetResult()
"nonRepo    : " + (-not $n.HasRepo) + " id=" + $n.RequestId
$times = New-Object System.Collections.Generic.List[double]
for ($i = 0; $i -lt 20; $i++) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $null = $c.GetStatusAsync($base).GetAwaiter().GetResult()
  $sw.Stop(); $times.Add($sw.Elapsed.TotalMilliseconds)
}
"hot-ms     : min={0:N2} avg={1:N2} max={2:N2}" -f ($times | Measure-Object -Minimum).Minimum, ($times | Measure-Object -Average).Average, ($times | Measure-Object -Maximum).Maximum
$c.DisposeAsync().AsTask().GetAwaiter().GetResult()
"disposed   : true"