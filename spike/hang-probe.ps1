$ErrorActionPreference = 'Stop'
$out = 'C:\Users\jesus\proyectos\w10k\out\W10k'
Add-Type -Path (Join-Path $out 'W10k.Core.dll')
$exe = Join-Path $out 'gitstatusd\usr\bin\gitstatusd.exe'
Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

"--- A: status WITHOUT handshake, 3s cap ---"
$c = [W10k.Git.GitStatusClient]::Start($exe)
$t = $c.GetStatusAsync('C:\Users\jesus\proyectos\w10k')
$done = $t.Wait(3000)
"completed  : $done"
if ($done) { "repo       : " + $t.Result.HasRepo; "branch     : " + $t.Result.LocalBranch }
"daemon-alive: " + (-not (Get-Process -Id $c.ProcessId -ErrorAction SilentlyContinue).HasExited)
try { $c.DisposeAsync().AsTask().Wait(2000) | Out-Null } catch { }
Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

"--- B: handshake first, 3s cap ---"
$c2 = [W10k.Git.GitStatusClient]::Start($exe)
"hello      : " + $c2.HandshakeAsync().Wait(3000) + " / completed=" + $c2.HandshakeAsync().IsCompleted
$t2 = $c2.GetStatusAsync('C:\Users\jesus\proyectos\w10k')
"compl-2    : " + $t2.Wait(3000)
if ($t2.IsCompletedSuccessfully) { "branch2    : " + $t2.Result.LocalBranch }
try { $c2.DisposeAsync().AsTask().Wait(2000) | Out-Null } catch { }
Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue