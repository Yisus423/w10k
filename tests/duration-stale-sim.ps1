# Pressing Enter on an empty line adds no PowerShell history entry; the prompt runs again
# with the previous entry still last. The duration must not be shown a second time.
# Configuration is environment-only (S19).
# Usage: pwsh -NoProfile -File tests/duration-stale-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-stale-' + [guid]::NewGuid().ToString('N'))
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
    # Fake history: a real interactive session cannot be driven here, and the module resolves
    # Get-History by name, so a global function shadows the cmdlet. Same Id twice = nothing ran.
    $probe = Join-Path $root 'probe.ps1'
    $template = @'
Import-Module '__PSM__'
$global:fakeId = 5
$global:fakeMs = 2216
function global:Get-History {
    [pscustomobject]@{ Id = $global:fakeId; Duration = [timespan]::FromMilliseconds($global:fakeMs) }
}
function Strip($s) { [regex]::Replace([string]$s, '\x1b\[[0-9;]*m', '') }
$first = (Strip (prompt)) -match '(\d+)s\b'
$empty = (Strip (prompt)) -match '(\d+)s\b'
$global:fakeId = 6
$after = (Strip (prompt)) -match '(\d+)s\b'
"first=$first"
"empty=$empty"
"after=$after"
'@
    $template.Replace('__PSM__', $psm) | Set-Content -LiteralPath $probe -Encoding utf8
    $lines = & pwsh -NoProfile -NoLogo -File $probe 2>&1 | ForEach-Object { ([string]$_).Trim() }
    $lines | ForEach-Object { $_ }
    $ok = ($lines -contains 'first=True') -and -not ($lines -contains 'empty=True') -and ($lines -contains 'after=True')
    'RESULT: ' + $(if ($ok) { 'PASS' } else { 'FAIL' })
    if (-not $ok) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
