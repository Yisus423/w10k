# Installer helpers shared with tests/Installer.Tests.ps1. install.ps1 dot-sources this file.

# A mapped assembly or a running gitstatusd cannot be overwritten. Opening the file with no
# sharing fails exactly when another process still holds it, which is the condition that would
# otherwise surface much later as an obscure "being used by another process" copy error.
function Test-W10kFileLocked([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::None)
        $stream.Dispose()
        return $false
    }
    catch { return $true }
}

# Compares two module trees by relative path and SHA256, so a locked install that already holds
# exactly this build is reported as up to date instead of gaining a new version directory.
function Test-W10kSameTree([string] $Left, [string] $Right) {
    $hashes = Get-W10kTreeHashes $Left
    $other = Get-W10kTreeHashes $Right
    if ($hashes.Count -ne $other.Count) { return $false }
    foreach ($key in $hashes.Keys) {
        if (-not $other.ContainsKey($key) -or $other[$key] -ne $hashes[$key]) { return $false }
    }
    return $true
}

# Relative path -> SHA256 for every file, except the manifest's ModuleVersion line: a side-by-side
# copy is expected to advertise the bumped version and is otherwise byte-identical.
function Get-W10kTreeHashes([string] $Root) {
    $rootPath = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\', '/')
    $map = @{}
    foreach ($file in Get-ChildItem -Recurse -File -LiteralPath $rootPath) {
        $relative = $file.FullName.Substring($rootPath.Length).TrimStart('\', '/')
        if ($relative -eq 'W10k.psd1') {
            $manifest = [regex]::Replace([System.IO.File]::ReadAllText($file.FullName), '(?m)^\s*ModuleVersion\s*=.*$', '')
            $map[$relative] = 'text:' + $manifest
        }
        else {
            $map[$relative] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
    }
    return $map
}

# The copied manifest must advertise the bumped version, or PowerShell would treat it as a
# duplicate of the locked install and never pick it.
function Set-W10kManifestVersion([string] $Path, [string] $Version) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $text = [System.IO.File]::ReadAllText($Path)
    $quoted = "'" + $Version + "'"
    $pattern = "(?m)^(\s*ModuleVersion\s*=\s*)'[^']*'"
    $text = [regex]::Replace($text, $pattern, ('${1}' + $quoted))
    [System.IO.File]::WriteAllText($Path, $text, [System.Text.UTF8Encoding]::new($bom))
}

# Bumps the patch until the directory is free, so consecutive locked installs still land in
# distinct directories and Import-Module keeps choosing the highest version.
function Get-W10kNextVersion([string] $Parent, [string] $Version) {
    $next = [version]$Version
    do {
        $next = [version]::new($next.Major, $next.Minor, $next.Build + 1)
    } while (Test-Path -LiteralPath (Join-Path $Parent $next.ToString()))
    return $next.ToString()
}
