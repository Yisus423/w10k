# Shows that the prompt renders the previous command duration (S7) from PowerShell history,
# p10k/tide style ("2s", not milliseconds). Runs a piped ConsoleHost session (prompt still runs
# there), so it needs no interactive window. Configuration is environment-only (S19).
# Usage: pwsh -NoProfile -File tests/duration-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-dur-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    Get-ChildItem env: | Where-Object { $_.Name -like 'W10K_*' } | Remove-Item -ErrorAction SilentlyContinue
    $env:W10K_PRESET = 'lean'
    $env:W10K_SEPARATOR = 'nerd'
    $env:W10K_HEIGHT = 'one'
    $env:W10K_TRANSIENT = 'false'
    $env:W10K_RIGHT_PROMPT = 'false'
    $env:W10K_TIME = 'none'
    $env:W10K_COLOR_MODE = 'auto'
    $env:W10K_DURATION_THRESHOLD = '2000'
    $env:W10K_WAIT_BUDGET = '50'
    $env:W10K_LEFT_ITEMS = 'dir git duration time status'
    $env:W10K_RIGHT_ITEMS = ','
    foreach ($role in @('DIR','CLEAN','DIRTY','CONFLICT','STAGED','UNSTAGED','UNTRACKED','OK','FAIL','DURATION','TIME','RIBBON','BLOCK_TEXT','DIR_TEXT','SEPARATOR')) {
        Set-Item -Path ('env:W10K_COLOR_' + $role) -Value 'none'
    }
    $psm = Join-Path $mod 'W10k.psm1'
    # Right prompt needs a real window width; piped output has none, so check the inline path.
    # Short command stays silent; long command shows its duration once. The first prompt can
    # carry the Import-Module duration depending on machine speed, so only judge our commands.
    $cmd = @("Import-Module '$psm'", 'sleep 0.2', 'sleep 2.2', 'exit')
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
