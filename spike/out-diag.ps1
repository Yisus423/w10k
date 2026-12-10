$ErrorActionPreference = 'Stop'
$out = 'C:\Users\jesus\proyectos\w10k\out\W10k'
$gs  = Join-Path $out 'gitstatusd'
"--- layout ---"
Get-ChildItem -Recurse $gs -File | ForEach-Object { "{0,-8} {1}" -f $_.Length, $_.FullName.Substring($out.Length + 1) }

Add-Type -Path (Join-Path $out 'W10k.Core.dll')
$exe = Join-Path $gs 'usr\bin\gitstatusd.exe'
"exe exists : " + (Test-Path $exe)
"fstab      : " + (Test-Path (Join-Path $gs 'etc\fstab'))
"msys dll   : " + (Test-Path (Join-Path $gs 'usr\bin\msys-2.0.dll'))

Get-Process gitstatusd -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
$c = [W10k.Git.GitStatusClient]::Start($exe)
try {
  "handshake  : " + $c.HandshakeAsync().GetAwaiter().GetResult()
  $r = $c.GetStatusAsync('C:\Users\jesus\proyectos\w10k').GetAwaiter().GetResult()
  "repo       : " + $r.HasRepo
  "branch     : " + $r.LocalBranch
  "unstaged   : " + $r.NumUnstaged
} catch {
  "CLIENT-ERR : " + $_.Exception.GetType().Name + " :: " + $_.Exception.Message
} finally {
  try { $c.DisposeAsync().AsTask().GetAwaiter().GetResult() } catch { }
}