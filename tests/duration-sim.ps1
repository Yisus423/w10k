# Shows that the prompt renders the previous command duration (S7) from PowerShell history,
# p10k/tide style ("2s", not milliseconds). Runs a piped ConsoleHost session (prompt still runs
# there), so it needs no interactive window.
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
    # Short command stays silent; long command shows its duration once. The first prompt can
    # carry the Import-Module duration depending on machine speed, so only judge our commands.
    $cmd = @("`$env:W10K_CONFIG_PATH = '$cfg'", "Import-Module '$psm'", 'sleep 0.2', 'sleep 2.2', 'exit')
    $out = ($cmd -join [Environment]::NewLine) | pwsh -NoProfile -NoLogo 2>&1 | Out-String
    $clean = [regex]::Replace($out, '\x1b\[[0-9;]*m', '')
    $lines = @($clean -split "\r?\n")
    $shortLine = @($lines | Where-Object { $_ -match 'sleep 0\.2\s*$' } | Select-Object -Last 1)
    $sleepLine = @($lines | Where-Object { $_ -match 'sleep 2\.2\s*$' } | Select-Object -Last 1)
    $exitLine = @($lines | Where-Object { $_ -match 'exit\s*$' } | Select-Object -Last 1)
    $durPat = '(?<![\w.])(\d+)s\b'
    $exitHits = @([regex]::Matches(($exitLine -join ''), $durPat))
    $sleepHits = @([regex]::Matches(($sleepLine -join ''), $durPat))
    'durations on exit prompt: ' + (($exitHits | ForEach-Object { $_.Value }) -join ', ')
    'durations on sleep 2.2 prompt: ' + (($sleepHits | ForEach-Object { $_.Value }) -join ', ')
    'visible output:'
    $clean.TrimEnd()
    $ok = $false
    if ($exitHits.Count -eq 1 -and $sleepLine.Count -eq 1 -and $sleepHits.Count -eq 0) {
        $v = [int]$exitHits[0].Groups[1].Value
        $ok = ($v -ge 2 -and $v -le 4)
    }
    'RESULT: ' + $(if ($ok) { 'PASS' } else { 'FAIL' })
    if (-not $ok) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }