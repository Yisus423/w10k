#Requires -Version 7.4
<#
.SYNOPSIS
    Installs W10k into the current user's PowerShell module path.
.DESCRIPTION
    Verifies PowerShell 7.4+, the ExecutionPolicy and (heuristically) a Nerd Font,
    builds the module when -ModuleSource is omitted, then copies it to
    <Documents>\PowerShell\Modules\W10k\<version>.
.EXAMPLE
    ./scripts/install.ps1 -AddToProfile
.EXAMPLE
    ./scripts/install.ps1 -ModuleSource ./out/W10k-test -Force
#>
[CmdletBinding()]
param(
    # Already-built module directory (contains W10k.psd1). Built to a temp dir when omitted.
    [string] $ModuleSource,

    # Parent module directory. Defaults to <Documents>\PowerShell\Modules.
    [string] $Destination,

    # Append an Import-Module line to $PROFILE.CurrentUserAllHosts when missing.
    [switch] $AddToProfile,

    # Reinstall over an existing version.
    [switch] $Force
)

$ErrorActionPreference = 'Stop'

function Write-Step([string] $Message) { Write-Host "==> $Message" -ForegroundColor Cyan }
function Write-Ok([string] $Message) { Write-Host "    ok: $Message" -ForegroundColor Green }
function Write-Warn([string] $Message) { Write-Host "    warn: $Message" -ForegroundColor Yellow }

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

Write-Step 'Checking for a Nerd Font'
$fontKeys = @(
    'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts',
    'HKCU:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts'
)
$fontNames = foreach ($key in $fontKeys) {
    if (Test-Path $key) { (Get-ItemProperty $key).PSObject.Properties.Name }
}
if ($fontNames -match 'Nerd') {
    $match = ($fontNames | Where-Object { $_ -match 'Nerd' } | Select-Object -First 1)
    Write-Ok "found: $match"
} else {
    Write-Warn 'no Nerd Font detected. Install one (e.g. JetBrainsMono Nerd Font),'
    Write-Warn 'or run "w10k configure" and toggle the separator to ASCII.'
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

    if ($AddToProfile) {
        Write-Step 'Updating profile'
        $profilePath = $PROFILE.CurrentUserAllHosts
        $profileDir = Split-Path -Parent $profilePath
        if (-not (Test-Path $profileDir)) { New-Item -ItemType Directory -Force $profileDir | Out-Null }
        if (-not (Test-Path $profilePath)) { New-Item -ItemType File -Force $profilePath | Out-Null }
        $existing = Get-Content $profilePath -Raw -ErrorAction SilentlyContinue
        if ($existing -notmatch 'Import-Module\s+W10k') {
            Add-Content -Path $profilePath -Value "`n# w10k prompt`nImport-Module W10k -ErrorAction SilentlyContinue"
            Write-Ok "added import to $profilePath"
        } else {
            Write-Ok "profile already imports W10k"
        }
    }

    Write-Host ''
    Write-Host 'Done. Open a new shell, then run:' -ForegroundColor Green
    Write-Host '    w10k configure' -ForegroundColor DarkGray
}
finally {
    if ($cleanup -and (Test-Path $cleanup)) { Remove-Item -Recurse -Force $cleanup -ErrorAction SilentlyContinue }
}