#Requires -Version 7.4
<#
.SYNOPSIS
    Stages a PowerShell Gallery-ready module folder for W10k.
.DESCRIPTION
    Builds the module into <OutDir>\W10k, copies LICENSE / THIRD-PARTY-NOTICES.md /
    README.md, optionally rewrites the manifest version, and validates it.
    Publishing is opt-in via -Publish -ApiKey.
.EXAMPLE
    ./scripts/pack.ps1 -Version 1.0.0
.EXAMPLE
    ./scripts/pack.ps1 -Publish -ApiKey $env:PSGALLERY_KEY
#>
[CmdletBinding()]
param(
    [string] $Version,
    [string] $OutDir,
    [switch] $Publish,
    [string] $ApiKey
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'out\pack' }

# Publish-Module expects the folder name to equal the module name.
$stage = Join-Path $OutDir 'W10k'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

Write-Host "staging -> $stage" -ForegroundColor Cyan
& (Join-Path $PSScriptRoot 'build-module.ps1') -OutDir $stage | Out-Host

foreach ($doc in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'README.md') {
    $src = Join-Path $root $doc
    if (Test-Path $src) { Copy-Item -Force $src $stage } else { Write-Warning "missing $doc" }
}

$manifestPath = Join-Path $stage 'W10k.psd1'
if ($Version) {
    $content = Get-Content $manifestPath -Raw
    $content = $content -replace "ModuleVersion\s*=\s*'[^']*'", "ModuleVersion     = '$Version'"
    Set-Content -Path $manifestPath -Value $content -NoNewline
}

$validated = Test-ModuleManifest $manifestPath
Write-Host ("validated: {0} {1}" -f $validated.Name, $validated.Version) -ForegroundColor Green
Get-ChildItem $stage | Select-Object Name, Length | Format-Table -AutoSize | Out-String | Write-Host

if ($Publish) {
    if (-not $ApiKey) { throw '-Publish requires -ApiKey (PowerShell Gallery API key).' }
    if (-not (Get-Command Publish-Module -ErrorAction SilentlyContinue)) {
        throw 'Publish-Module is unavailable; install the PowerShellGet module.'
    }
    Publish-Module -Path $stage -Repository PSGallery -NuGetApiKey $ApiKey
    Write-Host 'published to PowerShell Gallery.' -ForegroundColor Green
}
else {
    Write-Host 'Not published. Re-run with -Publish -ApiKey <key> to upload to the PowerShell Gallery.' -ForegroundColor DarkGray
}