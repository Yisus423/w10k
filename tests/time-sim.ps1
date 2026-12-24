# Checks the current-time option end to end in a piped ConsoleHost: off / 12-hour / 24-hour.
# Configuration is environment-only: W10K_TIME is none|12|24 (S19).
# Usage: pwsh -NoProfile -File tests/time-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-time-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null

function Set-W10kBaseEnv([string] $Time) {
    Get-ChildItem env: | Where-Object { $_.Name -like 'W10K_*' } | Remove-Item -ErrorAction SilentlyContinue
    $env:W10K_PRESET = 'lean'
    $env:W10K_SEPARATOR = 'nerd'
    $env:W10K_HEIGHT = 'one'
    $env:W10K_TRANSIENT = 'false'
    $env:W10K_RIGHT_PROMPT = 'false'
    $env:W10K_TIME = $Time
    $env:W10K_COLOR_MODE = 'auto'
    $env:W10K_DURATION_THRESHOLD = '2000'
    $env:W10K_WAIT_BUDGET = '50'
    $env:W10K_LEFT_ITEMS = 'dir git duration time status'
    $env:W10K_RIGHT_ITEMS = ','
    foreach ($role in @('DIR','CLEAN','DIRTY','CONFLICT','STAGED','UNSTAGED','UNTRACKED','OK','FAIL','DURATION','TIME','RIBBON','BLOCK_TEXT','DIR_TEXT','SEPARATOR')) {
        Set-Item -Path ('env:W10K_COLOR_' + $role) -Value 'none'
    }
}

try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    $psm = Join-Path $mod 'W10k.psm1'

    function Invoke-Case([string] $Name, [string] $Time, [string] $Want, [string] $Forbid) {
        Set-W10kBaseEnv -Time $Time
        $cmd = @("Import-Module '$psm'", "'probe'", 'exit')
        $raw = (($cmd -join [Environment]::NewLine) | pwsh -NoProfile -NoLogo 2>&1 | Out-String)
        $clean = [regex]::Replace($raw, '\x1b\[[0-9;]*m', '')
        $ok = ($clean -match $Want) -and (-not $Forbid -or $clean -notmatch $Forbid)
        Write-Host ("  {0}: {1}" -f $Name, $(if ($ok) { 'PASS' } else { 'FAIL' }))
        return $ok
    }

    $all = $true
    $all = (Invoke-Case 'off (default)' 'none' 'probe' '\b\d\d:\d\d:\d\d\b') -and $all
    $all = (Invoke-Case '24-hour' '24' '\b(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d\b' '\d\d:\d\d:\d\d [AP]M') -and $all
    $all = (Invoke-Case '12-hour' '12' '\b(?:0[1-9]|1[0-2]):[0-5]\d:[0-5]\d (?:AM|PM)\b' '') -and $all
    if ($all) { Write-Host 'RESULT: PASS'; exit 0 }
    Write-Host 'RESULT: FAIL'; exit 1
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
