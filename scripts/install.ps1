#Requires -Version 7.4
<#
.SYNOPSIS
    Installs W10k into the current user's PowerShell module path.
.DESCRIPTION
    Verifies PowerShell 7.4+ and the ExecutionPolicy, builds the module when -ModuleSource is
    omitted, copies it to <Documents>\PowerShell\Modules\W10k\<version>, checks that the
    Windows Terminal font faces are really installed, and offers to import W10k from the
    PowerShell profile (without that import the prompt never loads).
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
'@
    return
}

function Write-Step([string] $Message) { Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok([string] $Message) { Write-Host "    ok: $Message" -ForegroundColor Green }
function Write-Warn([string] $Message) { Write-Host "    warn: $Message" -ForegroundColor Yellow }

function Add-W10kProfileImport([string] $Path) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -ItemType File -Force -Path $Path | Out-Null }
    Add-Content -LiteralPath $Path -Value "`n# w10k prompt`nImport-Module W10k -ErrorAction SilentlyContinue"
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
    $version = [string]$manifest.ModuleVersion

    if (-not $Destination) {
        $Destination = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell\Modules'
    }
    $target = Join-Path (Join-Path $Destination 'W10k') $version

    Write-Step "Installing W10k $version"
    if ((Test-Path $target) -and -not $Force) {
        Write-Warn "already present at $target (use -Force to reinstall)"
    } else {
        if (Test-Path $target) { Remove-Item -Recurse -Force $target }
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Recurse -Force (Join-Path $ModuleSource '*') $target
        Write-Ok "copied to $target"
    }

    $validated = Test-ModuleManifest (Join-Path $target 'W10k.psd1')
    Write-Ok "manifest valid: $($validated.Name) $($validated.Version)"

    if (-not (Test-Path (Join-Path $target 'W10k.Core.dll'))) {
        throw 'W10k.Core.dll is missing from the installed module.'
    }
    Write-Ok 'W10k.Core.dll present'

    # A font.face that is not installed makes Windows Terminal silently fall back to a font
    # without powerline glyphs, so the configured faces are checked against the real name table.
    Write-Step 'Checking fonts'
    try {
        Add-Type -Path (Join-Path $target 'W10k.Core.dll') -ErrorAction Stop | Out-Null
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

    Write-Step 'Checking the PowerShell profile'
    $profilePath = $PROFILE.CurrentUserAllHosts
    $imports = $false
    $definesPrompt = $false
    if (Test-Path -LiteralPath $profilePath) {
        $text = Get-Content -LiteralPath $profilePath -Raw -ErrorAction SilentlyContinue
        $imports = [bool]($text -match 'Import-Module\s+W10k')
        $definesPrompt = [bool]($text -match 'function\s+prompt')
    }
    if ($definesPrompt) {
        Write-Warn "your profile defines its own 'prompt' function; the last definition wins."
    }
    if ($imports) {
        Write-Ok "$profilePath already imports W10k"
    }
    elseif ($NoProfileImport) {
        Write-Warn "profile not changed (-NoProfileImport). Run 'w10k doctor -Fix' later."
    }
    else {
        $answer = 'y'
        $ask = -not $AddToProfile -and -not [Console]::IsInputRedirected
        if ($ask) { $answer = Read-Host "    add 'Import-Module W10k' to $profilePath? [Y/n]" }
        if ($answer -eq '' -or $answer -match '^(y|yes|s|si|sí)$') {
            Add-W10kProfileImport $profilePath
            Write-Ok "added Import-Module W10k to $profilePath"
        }
        else {
            Write-Warn "profile not changed. Without the import the prompt never loads; run 'w10k doctor -Fix'."
        }
    }

    Write-Host ''
    Write-Host 'Done. Open a NEW shell (the old one still holds the previous DLL), then run:' -ForegroundColor Green
    Write-Host '    w10k doctor      # verifies profile, encoding, glyphs and fonts' -ForegroundColor DarkGray
    Write-Host '    w10k configure   # p10k-style wizard' -ForegroundColor DarkGray
}
finally {
    if ($cleanup -and (Test-Path $cleanup)) { Remove-Item -Recurse -Force $cleanup -ErrorAction SilentlyContinue }
}