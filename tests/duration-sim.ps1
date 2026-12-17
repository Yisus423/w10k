# Shows that the prompt renders the previous command duration (S7) from PowerShell history.
# Runs a piped ConsoleHost session (prompt still runs there), so it needs no interactive window.
# Usage: pwsh -NoProfile -File tests/duration-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-dur-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    # Right prompt needs a real window width; piped output has none, so check the inline path.
    $cfg = Join-Path $root 'w10k.json'
    '{ "Version": 1, "Preset": "Lean", "Separator": "Nerd", "TwoLine": false, "TransientPrompt": false, "RightPrompt": false, "DurationThresholdMs": 2000, "WaitBudgetMs": 50 }' | Set-Content -LiteralPath $cfg -Encoding utf8
    $psm = Join-Path $mod 'W10k.psm1'
    # Short command stays silent; long command shows its duration once.
    $cmd = @("`$env:W10K_CONFIG_PATH = '$cfg'", "Import-Module '$psm'", 'sleep 0.2', 'sleep 2.2', 'exit')
    $out = ($cmd -join [Environment]::NewLine) | pwsh -NoProfile -NoLogo 2>&1 | Out-String
    $clean = [regex]::Replace($out, '\x1b\[[0-9;]*m', '')
    $hits = @([regex]::Matches($clean, '\((\d+)ms\)'))
    'durations: ' + (($hits | ForEach-Object { $_.Value }) -join ', ')
    $ok = $false
    if ($hits.Count -eq 1) { $v = [int]$hits[0].Groups[1].Value; $ok = ($v -ge 2000 -and $v -lt 4000) }
    'visible output:'
    $clean.TrimEnd()
    'RESULT: ' + $(if ($ok) { 'PASS' } else { 'FAIL' })
    if (-not $ok) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
