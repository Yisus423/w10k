#Requires -Version 7.4
<#
.SYNOPSIS
    Installs W10k into the current user's PowerShell module path.
.DESCRIPTION
    Verifies PowerShell 7.4+ and the ExecutionPolicy, builds the module when -ModuleSource is
    omitted, copies it to <Documents>\PowerShell\Modules\W10k\<version>, checks that the
    Windows Terminal font faces are really installed, and offers to import W10k from the
    PowerShell profile (without that import the prompt never loads). When a running shell still
    holds the installed module open, the same build is installed as the next patch version side by
    side instead of failing.
.EXAMPLE
    ./scripts/install.ps1
.EXAMPLE
    ./scripts/install.ps1 -AddToProfile
.EXAMPLE
    ./scripts/install.ps1 -ModuleSource ./out/W10k-test -Force
#>
[CmdletBinding()]
param(
    # Show this help and exit.
    [Alias('h', '?')]
    [switch] $Help,

    # Already-built module directory (contains W10k.psd1). Built to a temp dir when omitted.
    [string] $ModuleSource,

    # Parent module directory. Defaults to <Documents>\PowerShell\Modules.
    [string] $Destination,

    # Append Import-Module W10k to the profile without asking.
    [switch] $AddToProfile,

    # Never touch the profile (it is offered interactively by default).
    [switch] $NoProfileImport,

    # Reinstall over an existing version.
    [switch] $Force
)

$ErrorActionPreference = 'Stop'

if ($Help) {
@'
install.ps1 - install W10k for the current user

Usage:
  ./scripts/install.ps1 [-AddToProfile | -NoProfileImport] [-Force] [-ModuleSource <dir>] [-Destination <dir>] [-Help]

  -AddToProfile     add Import-Module W10k to the profile without asking
  -NoProfileImport  never touch the profile (the default asks once)
  -Force            reinstall over an existing version
  -ModuleSource     use an already-built module folder instead of building
  -Destination      parent module directory (default: <Documents>\PowerShell\Modules)
  -Help, -h         show this help

The installer verifies the Nerd Font that Windows Terminal is configured with. A face that is
not installed makes Windows fall back to another font, which turns every powerline glyph into "?".

When a shell already has W10k loaded its DLL cannot be overwritten. The installer then copies
the build to the next patch version (side by side) and leaves the running copy untouched; new
shells pick the highest version automatically.
'@
    return
}

function Write-Step([string] $Message) { Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok([string] $Message) { Write-Host "    ok: $Message" -ForegroundColor Green }
function Write-Warn([string] $Message) { Write-Host "    warn: $Message" -ForegroundColor Yellow }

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

# A shell started with -NoProfile never reads $PROFILE; a Windows Terminal profile often
# dot-sources its own file. The startup file that defines prompt is the one to edit.
function Get-W10kStartupFiles {
    $files = @(
        [pscustomobject]@{ Path = $PROFILE.CurrentUserAllHosts; Kind = 'profile' }
        [pscustomobject]@{ Path = $PROFILE.CurrentUserCurrentHost; Kind = 'profile' }
    )
    $settings = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json'
    if (Test-Path -LiteralPath $settings) {
        $json = $null
        # JSONC comments or a half-written file: say so, because falling back to $PROFILE
        # would report success for a shell that never reads it.
        try { $json = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json }
        catch { Write-Warn ('could not read Windows Terminal settings.json ({0}); startup discovery used $PROFILE only' -f $_.Exception.Message) }
        if ($json) {
            foreach ($p in @($json.profiles.list)) {
                if (-not $p) { continue }
                $cmd = ''
                try { $cmd = [string]$p.commandline } catch { }
                if (-not $cmd) { continue }
                # A quoted path may contain spaces; an unquoted token never does.
                $pattern = '(["\x27])((?:[A-Za-z]:[\\/]|\\\\|~[\\/]|\$HOME[\\/]|\$env:USERPROFILE[\\/])[^"\x27]*\.ps1)\1|[^\s"\x27]+\.ps1'
                foreach ($match in [regex]::Matches($cmd, $pattern)) {
                    $path = if ($match.Groups[2].Success) { $match.Groups[2].Value } else { $match.Value }
                    $path = $path -replace '(?i)^~', $HOME
                    $path = $path -replace '(?i)^\$home', $HOME
                    $path = $path -replace '(?i)^\$env:userprofile', $HOME
                    $path = [Environment]::ExpandEnvironmentVariables($path)
                    $path = $path.Trim('"', "'")
                    if ($path -and -not $path.Contains('$')) {
                        $files += [pscustomobject]@{ Path = $path; Kind = 'terminal' }
                    }
                }
            }
        }
    }
    return $files | Where-Object { -not [string]::IsNullOrWhiteSpace($_.Path) } | Sort-Object Path, Kind -Unique
}

function Add-W10kProfileImport([string] $Path) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -ItemType File -Force -Path $Path | Out-Null }
    $nl = [Environment]::NewLine
    Add-Content -LiteralPath $Path -Value ($nl + '# w10k prompt' + $nl + 'Import-Module W10k -ErrorAction SilentlyContinue')
}

Write-Step 'Checking PowerShell version'
$pv = $PSVersionTable.PSVersion
if ($pv -lt [version]'7.4') {
    throw "PowerShell 7.4+ is required; found $pv."
}
Write-Ok "PowerShell $pv"

Write-Step 'Checking ExecutionPolicy'
if ($IsWindows) {
    $policy = Get-ExecutionPolicy -Scope CurrentUser
    if ($policy -in 'Restricted', 'AllSigned') {
        Write-Warn "CurrentUser ExecutionPolicy is '$policy'. Run:"
        Write-Host '        Set-ExecutionPolicy -Scope CurrentUser RemoteSigned' -ForegroundColor DarkGray
    } else {
        Write-Ok "ExecutionPolicy CurrentUser = $policy"
    }
} else {
    Write-Ok 'not Windows; ExecutionPolicy does not apply'
}

$cleanup = $null
try {
    if (-not $ModuleSource) {
        Write-Step 'Building the module'
        $ModuleSource = Join-Path $env:TEMP ("w10k-install-" + [guid]::NewGuid().ToString('N'))
        $cleanup = $ModuleSource
        & (Join-Path $PSScriptRoot 'build-module.ps1') -OutDir $ModuleSource | Out-Host
    }

    $manifestPath = Join-Path $ModuleSource 'W10k.psd1'
    if (-not (Test-Path $manifestPath)) {
        throw "No W10k.psd1 in '$ModuleSource'. Pass -ModuleSource pointing at a built module."
    }
    $manifest = Import-PowerShellDataFile $manifestPath
    $manifestVersion = [string]$manifest.ModuleVersion

    if (-not $Destination) {
        $Destination = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell\Modules'
    }

    # Installed copies are numbered and Import-Module loads the highest version, so a new build must
    # never land below an existing one: an older build would keep winning in new shells.
    $moduleRoot = Join-Path $Destination 'W10k'
    $installed = @(Get-ChildItem -Directory -LiteralPath $moduleRoot -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^[0-9]+(\.[0-9]+){1,3}$' } |
        Sort-Object { [version]$_.Name } -Descending)

    # Only the highest version is ever loaded, so only that one can already be up to date.
    $current = $null
    if ($installed.Count -gt 0 -and (Test-W10kSameTree $ModuleSource $installed[0].FullName)) {
        $current = $installed[0]
    }

    $version = $manifestVersion
    if ($installed.Count -gt 0 -and [version]$installed[0].Name -gt [version]$version) {
        $version = $installed[0].Name
    }
    $target = Join-Path $moduleRoot $version

    # A running shell keeps W10k.Core.dll mapped and gitstatusd.exe open, so Windows refuses to
    # overwrite them; removing the directory first half-deletes the install and then fails. The
    # lock is therefore checked before anything is touched.
    $inUse = @()
    if (Test-Path $target) {
        foreach ($relative in 'W10k.Core.dll', 'gitstatusd\usr\bin\gitstatusd.exe') {
            $lockedFile = Join-Path $target $relative
            if (Test-W10kFileLocked $lockedFile) { $inUse += $relative }
        }
    }

    Write-Step "Installing W10k $version"
    if ($current) {
        $target = $current.FullName
        $version = $current.Name
        Write-Ok "already up to date at $target"
    }
    elseif ((Test-Path $target) -and -not $Force) {
        Write-Warn "already present at $target (use -Force to reinstall)"
    }
    elseif ($inUse.Count -gt 0) {
        # A different build goes side by side as the next patch version, so the running copy is
        # never mixed with new files and no shell has to be closed first.
        $version = Get-W10kNextVersion -Parent $moduleRoot -Version $version
        $target = Join-Path $moduleRoot $version
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Recurse -Force (Join-Path $ModuleSource '*') $target
        Set-W10kManifestVersion -Path (Join-Path $target 'W10k.psd1') -Version $version
        Write-Warn ("{0} is in use; installed side by side as {1} and left the running copy untouched" -f ($inUse -join ', '), $version)
        Write-Ok "copied to $target"
    }
    else {
        # A running shell keeps W10k.Core.dll and gitstatusd.exe open, so a plain replace fails.
        # When that happens each file is copied on its own; an in-use file is skipped only when the
        # installed copy is byte-identical, otherwise the result would be a silent mix of versions.
        $replaced = $true
        try {
            if (Test-Path $target) { Remove-Item -Recurse -Force $target -ErrorAction Stop }
        }
        catch { $replaced = $false }

        if ($replaced) {
            New-Item -ItemType Directory -Force -Path $target | Out-Null
            Copy-Item -Recurse -Force (Join-Path $ModuleSource '*') $target
            Write-Ok "copied to $target"
        }
        else {
            # Relative paths from the caller would chop the wrong prefix off FullName.
            $sourceRoot = (Resolve-Path -LiteralPath $ModuleSource).Path.TrimEnd('\', '/')
            $skipped = @()
            $blocked = @()
            foreach ($item in Get-ChildItem -Recurse -File -LiteralPath $sourceRoot) {
                $relative = $item.FullName.Substring($sourceRoot.Length).TrimStart('\', '/')
                $destination = Join-Path $target $relative
                $parent = Split-Path -Parent $destination
                if ($parent -and -not (Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
                try {
                    Copy-Item -LiteralPath $item.FullName -Destination $destination -Force -ErrorAction Stop
                }
                catch {
                    $copyError = $_.Exception.Message
                    $sourceHash = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
                    $targetHash = if (Test-Path -LiteralPath $destination) { (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash } else { '' }
                    if ($targetHash -eq $sourceHash) { $skipped += $relative } else { $blocked += ('{0} ({1})' -f $relative, $copyError) }
                }
            }
            if ($blocked.Count -gt 0) {
                throw ("could not replace {0}. If a file is in use, close every PowerShell window (and any gitstatusd) and run the installer again." -f ($blocked -join ', '))
            }
            $note = if ($skipped.Count -gt 0) { " (already identical, in use: $($skipped -join ', '))" } else { '' }
            Write-Ok "copied to $target$note"
        }
        # The directory name is what Import-Module sorts on, so the manifest must advertise it.
        if ($version -ne $manifestVersion) {
            Set-W10kManifestVersion -Path (Join-Path $target 'W10k.psd1') -Version $version
        }
    }

    $validated = Test-ModuleManifest (Join-Path $target 'W10k.psd1')
    Write-Ok "manifest valid: $($validated.Name) $($validated.Version)"

    if (-not (Test-Path (Join-Path $target 'W10k.Core.dll'))) {
        throw 'W10k.Core.dll is missing from the installed module.'
    }
    Write-Ok 'W10k.Core.dll present'

    $others = @(Get-ChildItem -Directory -LiteralPath (Join-Path $Destination 'W10k') -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne $version })
    if ($others.Count -gt 0) {
        Write-Host ('    note: other versions installed ({0}); they can be deleted once no shell uses them.' -f (($others | ForEach-Object Name | Sort-Object) -join ', ')) -ForegroundColor DarkGray
    }

    # A font.face that is not installed makes Windows Terminal silently fall back to a font
    # without powerline glyphs, so the configured faces are checked against the real name table.
    Write-Step 'Checking fonts'
    try {
        # A shell that already imported W10k has the type loaded; Add-Type -Path on a side-by-side
        # copy would fail as a duplicate assembly name and silently skip the whole font check.
        if (-not ('W10k.SystemInfo.FontCatalog' -as [type])) {
            Add-Type -Path (Join-Path $target 'W10k.Core.dll') -ErrorAction Stop | Out-Null
        }
        $fonts = [W10k.SystemInfo.FontCatalog]::Installed()
        $nerd = @($fonts | Where-Object {
            ($_.Family -match 'Nerd|\bNF\b') -or ($_.TypographicFamily -and $_.TypographicFamily -match 'Nerd')
        })
        if ($nerd.Count -eq 0) {
            Write-Warn 'no Nerd Font installed; run "w10k configure" and answer no to the diamond test.'
        } else {
            $names = $nerd | ForEach-Object { $_.Family } | Sort-Object -Unique
            Write-Ok ('Nerd Font families: ' + ($names -join ', '))
        }

        $settings = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json'
        if (Test-Path -LiteralPath $settings) {
            $json = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
            $faces = @()
            $defaultFace = $null
            try { $defaultFace = $json.profiles.defaults.font.face } catch { }
            if ($defaultFace) { $faces += [pscustomobject]@{ Where = 'defaults'; Face = [string]$defaultFace } }
            foreach ($p in @($json.profiles.list)) {
                if (-not $p) { continue }
                $face = $null
                try { $face = $p.font.face } catch { }
                if ($face) { $faces += [pscustomobject]@{ Where = [string]$p.name; Face = [string]$face } }
            }
            foreach ($f in $faces) {
                if ([W10k.SystemInfo.FontCatalog]::Find($f.Face, $fonts).Count -gt 0) {
                    Write-Ok ("Windows Terminal $($f.Where): '$($f.Face)' is installed")
                } else {
                    Write-Warn ("Windows Terminal $($f.Where): '$($f.Face)' is NOT installed; it falls back and glyphs show as '?'")
                }
            }
        }
    } catch {
        Write-Warn "font check skipped: $($_.Exception.Message)"
    }

    Write-Step 'Checking the PowerShell startup file'
    $startups = @(Get-W10kStartupFiles | ForEach-Object {
        $exists = Test-Path -LiteralPath $_.Path
        $imports = $false
        $definesPrompt = $false
        if ($exists) {
            $content = Get-Content -LiteralPath $_.Path -Raw -ErrorAction SilentlyContinue
            $imports = [bool]($content -match 'Import-Module\s+W10k')
            $definesPrompt = [bool]($content -match '(?m)^\s*function\s+(global:)?prompt\b')
        }
        [pscustomobject]@{ Path = $_.Path; Kind = $_.Kind; Exists = $exists; Imports = $imports; DefinesPrompt = $definesPrompt }
    })
    $importTarget = $startups | Where-Object { $_.Exists -and $_.DefinesPrompt } | Select-Object -First 1
    if (-not $importTarget) { $importTarget = $startups | Where-Object { $_.Exists -and $_.Kind -eq 'terminal' } | Select-Object -First 1 }
    # Both $PROFILE scripts load in a normal shell, so a file that already imports W10k must win
    # over the path-sorted profile pick; otherwise this appends a duplicate import next to it.
    if (-not $importTarget) { $importTarget = $startups | Where-Object { $_.Imports } | Select-Object -First 1 }
    if (-not $importTarget) { $importTarget = $startups | Where-Object { $_.Kind -eq 'profile' } | Select-Object -First 1 }

    if (-not $importTarget) {
        Write-Warn 'could not resolve a PowerShell startup file'
    }
    elseif ($importTarget.Imports) {
        Write-Ok "$($importTarget.Path) already imports W10k"
    }
    elseif ($NoProfileImport) {
        Write-Warn "not changed (-NoProfileImport). Target would be: $($importTarget.Path)"
    }
    else {
        if ($importTarget.Kind -eq 'terminal') {
            Write-Warn "Windows Terminal runs -NoProfile and reads $($importTarget.Path)"
            Write-Warn '$PROFILE is never loaded in that shell, so the import goes there instead.'
        }
        if ($importTarget.DefinesPrompt) {
            Write-Warn 'that file defines its own prompt; the import is appended after it so W10k wins.'
        }
        $answer = 'y'
        $ask = -not $AddToProfile -and -not [Console]::IsInputRedirected
        if ($ask) { $answer = Read-Host "    add 'Import-Module W10k' to $($importTarget.Path)? [Y/n]" }
        if ($answer -eq '' -or $answer -match '^(y|yes|s|si|sí)$') {
            Add-W10kProfileImport $importTarget.Path
            Write-Ok "added Import-Module W10k to $($importTarget.Path)"
        }
        else {
            Write-Warn "not changed. Without the import the prompt never loads; run 'w10k doctor -Fix'."
        }
    }
    Write-Host 'Done. Open a NEW shell (the old one still holds the previous DLL), then run:' -ForegroundColor Green
    Write-Host '    w10k doctor      # verifies profile, encoding, glyphs and fonts' -ForegroundColor DarkGray
    Write-Host '    w10k configure   # p10k-style wizard' -ForegroundColor DarkGray
}
finally {
    if ($cleanup -and (Test-Path $cleanup)) { Remove-Item -Recurse -Force $cleanup -ErrorAction SilentlyContinue }
}