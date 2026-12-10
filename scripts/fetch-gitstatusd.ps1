#requires -Version 7.4
# Fetches the official gitstatusd Windows daemon and lays it out as a minimal MSYS2 root,
# which is what the daemon expects (see S12). Checksum pinned to romkatv/gitstatus install.info.
[CmdletBinding()]
param([string]$Root = (Join-Path $PSScriptRoot '..\bin\gitstatusd'))

$ErrorActionPreference = 'Stop'
$version  = 'v1.5.1'
$asset    = 'gitstatusd-msys_nt-10.0-x86_64'
$expected = '5d3c626b5ee564dbc13ddba89752dc58b0efe925b26dbd8b2304849d9ba01732'
$url      = "https://github.com/romkatv/gitstatus/releases/download/$version/$asset.tar.gz"

$usrbin = Join-Path $Root 'usr\bin'
New-Item -ItemType Directory -Force -Path $usrbin, (Join-Path $Root 'etc') | Out-Null
$exe = Join-Path $usrbin 'gitstatusd.exe'

if (-not (Test-Path $exe)) {
  $tmp = Join-Path ([IO.Path]::GetTempPath()) ('w10k-gs-' + [guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $tmp | Out-Null
  try {
    $tar = Join-Path $tmp "$asset.tar.gz"
    Write-Host "downloading $url" -ForegroundColor Cyan
    Invoke-WebRequest -Uri $url -OutFile $tar -UseBasicParsing -TimeoutSec 60
    $hash = (Get-FileHash $tar -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $expected) { throw "sha256 mismatch: got $hash, expected $expected" }
    tar -xzf $tar -C $tmp
    $src = Join-Path $tmp $asset
    if (-not (Test-Path $src)) { throw "archive did not contain $asset" }
    Copy-Item -Force $src $exe
  } finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
}

# msys-2.0.dll ships with Git for Windows; the module needs Git anyway.
$msys = 'C:\Program Files\Git\usr\bin\msys-2.0.dll'
if (-not (Test-Path $msys)) {
  $found = Get-ChildItem -Path 'C:\Program Files\Git', 'C:\Program Files (x86)\Git' -Recurse -Filter 'msys-2.0.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($found) { $msys = $found.FullName }
}
if (-not (Test-Path $msys)) { throw 'msys-2.0.dll not found. Install Git for Windows.' }
Copy-Item -Force $msys (Join-Path $usrbin 'msys-2.0.dll')

# Minimal mount table: turn on the cygdrive prefix so /c/... resolves to C:\...
Set-Content -Encoding ascii -Path (Join-Path $Root 'etc\fstab') -Value 'none / cygdrive binary,posix=0,noacl,user 0 0'

"ready: $exe"