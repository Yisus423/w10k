# Pressing Enter on an empty line adds no PowerShell history entry; the prompt runs again
# with the previous entry still last. The duration must not be shown a second time.
# Usage: pwsh -NoProfile -File tests/duration-stale-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-stale-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    $cfg = Join-Path $root 'w10k.json'
    '{ "Version": 1, "Preset": "Lean", "Separator": "Nerd", "TwoLine": false, "TransientPrompt": false, "RightPrompt": false, "DurationThresholdMs": 2000, "WaitBudgetMs": 50 }' | Set-Content -LiteralPath $cfg -Encoding utf8
    $psm = Join-Path $mod 'W10k.psm1'
    # Fake history: a real interactive session cannot be driven here, and the module resolves
    # Get-History by name, so a global function shadows the cmdlet. Same Id twice = nothing ran.
    $probe = Join-Path $root 'probe.ps1'
    $template = @'
$env:W10K_CONFIG_PATH = '__CFG__'
Import-Module '__PSM__'
$global:fakeId = 5
$global:fakeMs = 2216
function global:Get-History {
    [pscustomobject]@{ Id = $global:fakeId; Duration = [timespan]::FromMilliseconds($global:fakeMs) }
}
function Strip($s) { [regex]::Replace([string]$s, '\x1b\[[0-9;]*m', '') }
$first = (Strip (prompt)) -match '\((\d+)ms\)'
$empty = (Strip (prompt)) -match '\((\d+)ms\)'
$global:fakeId = 6
$after = (Strip (prompt)) -match '\((\d+)ms\)'
"first=$first"
"empty=$empty"
"after=$after"
'@
    $template.Replace('__CFG__', $cfg).Replace('__PSM__', $psm) | Set-Content -LiteralPath $probe -Encoding utf8
    $lines = & pwsh -NoProfile -NoLogo -File $probe 2>&1 | ForEach-Object { ([string]$_).Trim() }
    $lines | ForEach-Object { $_ }
    $ok = ($lines -contains 'first=True') -and -not ($lines -contains 'empty=True') -and ($lines -contains 'after=True')
    'RESULT: ' + $(if ($ok) { 'PASS' } else { 'FAIL' })
    if (-not $ok) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
