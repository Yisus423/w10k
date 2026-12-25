# End-to-end check for S22/S23/S24: custom sync items, async command items with cache,
# reload, same-name precedence and warnings through w10k status/doctor.
# Usage: pwsh -NoProfile -File tests/extend-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-ext-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    $psm = Join-Path $mod 'W10k.psm1'
    $probe = Join-Path $root 'probe.ps1'
    $template = @'
$ErrorActionPreference = 'Stop'
$root = '__ROOT__'
$psm = '__PSM__'
Set-Location -LiteralPath $root
# $env:TEMP uses the 8.3 form on some runners (RUNNER~1); compare against the resolved provider path.
$root = $PWD.ProviderPath
$env:W10K_PRESET = 'lean'
$env:W10K_SEPARATOR = 'nerd'
$env:W10K_HEIGHT = 'one'
$env:W10K_TRANSIENT = 'false'
$env:W10K_RIGHT_PROMPT = 'false'
$env:W10K_TIME = 'none'
$env:W10K_COLOR_MODE = '256'
$env:W10K_DURATION_THRESHOLD = '2000'
$env:W10K_WAIT_BUDGET = '20'
$env:W10K_LEFT_ITEMS = 'dir greet bad probe'
$env:W10K_RIGHT_ITEMS = ','

function Strip([string] $s) { [regex]::Replace($s, '\x1b\[[0-9;]*m', '') }

$global:seenCtx = $null
function global:w10k_item_greet {
    param($Context)
    $global:seenCtx = [pscustomobject]@{
        Cwd = $Context.Cwd
        Success = $Context.Success
        Ascii = $Context.Ascii
        HasGit = ($null -ne $Context.Git)
    }
    return [pscustomobject]@{ Text = 'hi'; Foreground = '#00ff00'; Background = 'ansi:4' }
}
function global:w10k_item_bad {
    param($Context)
    throw 'boom-item'
}
function global:w10k_command_probe {
    return @{
        Command = 'cmd'
        Arguments = '/c echo probe-v1 & echo run>>marker.txt'
        Pattern = 'probe-(?<value>v\d+)'
        Format = 'cmd:{value}'
        Prefix = '['
        Suffix = ']'
        CacheMs = 60000
        TimeoutMs = 5000
    }
}

Import-Module $psm

$raw1 = [string](prompt)
$p1 = Strip $raw1
$firstNoAsync = -not $p1.Contains('cmd:v1')
$firstHasSync = $p1.Contains('hi') -and -not $p1.Contains('bad')
$styleHasColor = $raw1 -match '\x1b\[44m'
$ctxCwdMatch = ($null -ne $global:seenCtx) -and ($global:seenCtx.Cwd -eq $root)
$ctxNoGit = ($null -ne $global:seenCtx) -and (-not $global:seenCtx.HasGit)
$ctxOk = $ctxCwdMatch -and $ctxNoGit
"FIRST_NO_ASYNC=$firstNoAsync"
"FIRST_HAS_SYNC=$firstHasSync"
"STYLE_OK=$styleHasColor"
"CONTEXT_CWD_MATCH=$ctxCwdMatch"
"CONTEXT_NO_GIT=$ctxNoGit"
"CONTEXT_OK=$ctxOk"

$appeared = $false
$deadline = [DateTime]::UtcNow.AddSeconds(10)
while ([DateTime]::UtcNow -lt $deadline) {
    Start-Sleep -Milliseconds 150
    $p = Strip (prompt)
    if ($p.Contains('[cmd:v1]')) { $appeared = $true; break }
}
"ASYNC_APPEARED=$appeared"

Start-Sleep -Milliseconds 300
$null = prompt
$null = prompt
$marker = Join-Path $root 'marker.txt'
$runs = if (Test-Path -LiteralPath $marker) { @(Get-Content -LiteralPath $marker | Where-Object { $_ -match 'run' }).Count } else { 0 }
"CACHE_RUNS=$runs"

$status = (w10k status) -join [Environment]::NewLine
"STATUS_BAD_ERR=$($status.Contains('boom-item'))"
"STATUS_COMMAND_CACHED=$($status.Contains('cached 1 dir(s)'))"
"STATUS_SOURCES=$($status.Contains('W10K_LEFT_ITEMS=dir greet bad probe'))"

function global:w10k_item_greet {
    param($Context)
    return 'reloaded'
}
function global:w10k_item_slow {
    param($Context)
    Start-Sleep -Milliseconds 70
    return 'slow'
}
function global:w10k_item_dual {
    param($Context)
    return 'sync-win'
}
function global:w10k_command_dual {
    return @{ Command = 'cmd'; Arguments = '/c echo DUALCMD' }
}
function global:w10k_item_git {
    param($Context)
    return 'override-git'
}
$env:W10K_LEFT_ITEMS = 'dir greet slow dual git nope'
$null = (w10k reload 6>&1 | Out-String)
$p2Plain = Strip (prompt)
"RELOAD_SYNC=$($p2Plain.Contains('reloaded'))"
"SYNC_WINS=$($p2Plain.Contains('sync-win') -and -not $p2Plain.Contains('DUALCMD'))"
"SLOW_RENDERED=$($p2Plain.Contains('slow'))"
$status2 = (w10k status) -join [Environment]::NewLine
"WARN_DUAL=$($status2.Contains('the sync item wins'))"
"WARN_BUILTIN=$($status2.Contains('is ignored'))"
"WARN_UNKNOWN=$($status2.Contains("unknown item 'nope'"))"
"WARN_SLOW=$($status2.Contains('w10k_command_slow'))"
$doc = (w10k doctor 6>&1 | Out-String)
"DOCTOR_WARN=$($doc.Contains("unknown item 'nope'"))"
'@
    $template.Replace('__ROOT__', $root).Replace('__PSM__', $psm) | Set-Content -LiteralPath $probe -Encoding utf8
    $lines = & pwsh -NoProfile -NoLogo -File $probe 2>&1 | ForEach-Object { ([string]$_).Trim() }
    $lines | ForEach-Object { Write-Host ('  ' + $_) }
    $expected = @(
        'FIRST_NO_ASYNC=True', 'FIRST_HAS_SYNC=True', 'STYLE_OK=True', 'CONTEXT_OK=True',
        'ASYNC_APPEARED=True', 'CACHE_RUNS=1',
        'STATUS_BAD_ERR=True', 'STATUS_COMMAND_CACHED=True', 'STATUS_SOURCES=True',
        'RELOAD_SYNC=True', 'SYNC_WINS=True', 'SLOW_RENDERED=True',
        'WARN_DUAL=True', 'WARN_BUILTIN=True', 'WARN_UNKNOWN=True', 'WARN_SLOW=True',
        'DOCTOR_WARN=True'
    )
    $ok = $true
    foreach ($want in $expected) {
        if (-not ($lines -contains $want)) { Write-Host ("  missing: " + $want) -ForegroundColor Yellow; $ok = $false }
    }
    'RESULT: ' + $(if ($ok) { 'PASS' } else { 'FAIL' })
    if (-not $ok) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
