$ErrorActionPreference = 'Stop'
$root = 'C:\Users\jesus\proyectos\w10k\bin\gitstatusd'
$usrbin = Join-Path $root 'usr\bin'
New-Item -ItemType Directory -Force -Path $usrbin | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $root 'etc') | Out-Null
Set-Content -Encoding ascii -Path (Join-Path $root 'etc\fstab') -Value 'none / cygdrive binary,posix=0,noacl,user 0 0'
Copy-Item -Force (Join-Path $root 'gitstatusd.exe') (Join-Path $usrbin 'gitstatusd.exe') -ErrorAction SilentlyContinue
Copy-Item -Force (Join-Path $root 'msys-2.0.dll') (Join-Path $usrbin 'msys-2.0.dll') -ErrorAction SilentlyContinue
$exe = Join-Path $usrbin 'gitstatusd.exe'

function Try-Req([string]$dir) {
  $psi = [Diagnostics.ProcessStartInfo]::new($exe)
  $psi.RedirectStandardInput = $true
  $psi.RedirectStandardOutput = $true
  $psi.RedirectStandardError = $true
  $psi.UseShellExecute = $false
  $p = [Diagnostics.Process]::Start($psi)
  try {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p.StandardInput.Write('}hello' + [char]31 + [char]30); $p.StandardInput.Flush()
    Start-Sleep -Milliseconds 250
    $p.StandardInput.Write('1' + [char]31 + $dir + [char]30); $p.StandardInput.Flush()
    Start-Sleep -Milliseconds 1200
    $sw.Stop()
    $p.StandardInput.Close()
    $null = $p.WaitForExit(4000)
    $out = $p.StandardOutput.ReadToEnd()
    "dir=[$dir] exit=$($p.ExitCode)"
    "  " + ($out -replace [string][char]30, '<REC>' -replace [string][char]31, ' | ')
    $err = $p.StandardError.ReadToEnd()
    $a0 = ($err -split "`n" | Where-Object { $_ -match 'argv\[0\]' }) -join ''
    if ($a0) { "  " + $a0.Trim() }
  } finally { if (-not $p.HasExited) { $p.Kill() } }
}
Try-Req '/c/Users/jesus/proyectos/w10k'
Try-Req '/c/Users/jesus/proyectos/powerlevel10k'