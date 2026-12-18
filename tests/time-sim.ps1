# Checks the current-time option end to end in a piped ConsoleHost: off / 12-hour / 24-hour.
# Usage: pwsh -NoProfile -File tests/time-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-time-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    $psm = Join-Path $mod 'W10k.psm1'

    function Invoke-Case([string] $Name, [string] $TimeFormat, [string] $Want, [string] $Forbid) {
        $cfg = Join-Path $root ('w10k-' + $TimeFormat + '.json')
        '{ "Version": 1, "Preset": "Lean", "Separator": "Nerd", "TwoLine": false, "TransientPrompt": false, "RightPrompt": false, "TimeFormat": "' + $TimeFormat + '", "DurationThresholdMs": 2000, "WaitBudgetMs": 50 }' | Set-Content -LiteralPath $cfg -Encoding utf8
        $cmd = @("`$env:W10K_CONFIG_PATH = '$cfg'", "Import-Module '$psm'", "'probe'", 'exit')
        $raw = (($cmd -join [Environment]::NewLine) | pwsh -NoProfile -NoLogo 2>&1 | Out-String)
        $clean = [regex]::Replace($raw, '\x1b\[[0-9;]*m', '')
        $ok = ($clean -match $Want) -and (-not $Forbid -or $clean -notmatch $Forbid)
        Write-Host ("  {0}: {1}" -f $Name, $(if ($ok) { 'PASS' } else { 'FAIL' }))
        return $ok
    }

    $all = $true
    $all = (Invoke-Case 'off (default)' 'None' 'probe' '\b\d\d:\d\d:\d\d\b') -and $all
    $all = (Invoke-Case '24-hour' 'Hour24' '\b(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d\b' '\d\d:\d\d:\d\d [AP]M') -and $all
    $all = (Invoke-Case '12-hour' 'Hour12' '\b(?:0[1-9]|1[0-2]):[0-5]\d:[0-5]\d (?:AM|PM)\b' '') -and $all
    if ($all) { Write-Host 'RESULT: PASS'; exit 0 }
    Write-Host 'RESULT: FAIL'; exit 1
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
