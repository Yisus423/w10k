# Checks the color mode end to end in a piped ConsoleHost: TrueColor SGR vs xterm 256 indices vs
# basic ANSI 8. Configuration is environment-only (S19): W10K_* env vars, no config file.
# p10k roles fixed by xterm index follow the mode; theme slots (Rainbow/Pure) are always basic
# SGR so they keep adapting to the user's color scheme.
# Usage: pwsh -NoProfile -File tests/colors-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
# Keep SGR intact in the captured output even where NO_COLOR/redirected hosts default to plain text.
$PSStyle.OutputRendering = 'Ansi'
# A child pwsh decides VT support at startup from NO_COLOR/TERM; clear a dumb outer env.
Remove-Item Env:NO_COLOR -ErrorAction SilentlyContinue
if (-not $env:TERM -or $env:TERM -eq 'dumb') { $env:TERM = 'xterm-256color' }
$root = Join-Path $env:TEMP ('w10k-col-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null

function Set-W10kBaseEnv([string] $Preset = 'rainbow') {
    Get-ChildItem env: | Where-Object { $_.Name -like 'W10K_*' } | Remove-Item -ErrorAction SilentlyContinue
    $env:W10K_PRESET = $Preset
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
}

try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    $psm = Join-Path $mod 'W10k.psm1'

    function Invoke-Case([string] $Name, [hashtable] $Env, [string] $Want, [string] $PresetName = 'rainbow', [string] $MustContain = '', [string] $MustNotContain = '') {
        Set-W10kBaseEnv -Preset $PresetName
        Remove-Item Env:WT_SESSION -ErrorAction SilentlyContinue
        $env:TERM = 'xterm-256color'
        foreach ($k in $Env.Keys) {
            if ($null -eq $Env[$k]) { Remove-Item -Path ('env:' + $k) -ErrorAction SilentlyContinue }
            else { Set-Item -Path ('env:' + $k) -Value ([string]$Env[$k]) }
        }
        # Piped ConsoleHost still runs the prompt, and its SGR survives the capture.
        $cmd = @('$PSStyle.OutputRendering = ''Ansi''', "Import-Module '$psm'", '$null = 1', 'exit')
        $raw = (($cmd -join [Environment]::NewLine) | pwsh -NoProfile -NoLogo 2>&1 | Out-String)
        $has256 = $raw -match '\x1b\[(38|48);5;'
        $has24 = $raw -match '\x1b\[(38|48);2;'
        $has8 = $raw -match '\x1b\[(3[0-7]|4[0-7])m'
        # Theme slots (Rainbow/Pure) are always basic SGR; fixed xterm roles follow the mode.
        $ok = switch ($Want) {
            '256' { $has256 -and -not $has24 }
            '8' { $has8 -and -not $has256 -and -not $has24 }
            default { $has24 -and -not $has256 }
        }
        if ($ok -and $MustContain) { $ok = $raw.Contains($MustContain) }
        if ($ok -and $MustNotContain) { $ok = -not $raw.Contains($MustNotContain) }
        Write-Host ("  {0}: {1} (256={2} truecolor={3} 8={4})" -f $Name, $(if ($ok) { 'PASS' } else { 'FAIL' }), $has256, $has24, $has8)
        return $ok
    }

    $esc = [string][char]27
    $all = $true
    $all = (Invoke-Case 'auto, TERM=xterm-256color' @{ W10K_COLOR_MODE = 'auto' } '256') -and $all
    $all = (Invoke-Case 'auto, WT_SESSION set' @{ W10K_COLOR_MODE = 'auto'; WT_SESSION = 'test' } 'truecolor') -and $all
    $all = (Invoke-Case 'W10K_COLOR_MODE=256 overrides WT' @{ W10K_COLOR_MODE = '256'; WT_SESSION = 'test' } '256') -and $all
    $all = (Invoke-Case 'W10K_COLOR_MODE=truecolor overrides TERM' @{ W10K_COLOR_MODE = 'truecolor' } 'truecolor') -and $all
    $all = (Invoke-Case 'Rainbow truecolor keeps theme slots basic' @{ W10K_COLOR_MODE = 'auto'; WT_SESSION = 'test' } 'truecolor' 'rainbow' ($esc + '[44m') ($esc + '[38;5;')) -and $all
    $all = (Invoke-Case 'Rainbow 256 keeps theme slots basic' @{ W10K_COLOR_MODE = '256' } '256' 'rainbow' ($esc + '[44m') ($esc + '[38;2;')) -and $all
    $all = (Invoke-Case 'Lean 256 emits indices only' @{ W10K_COLOR_MODE = '256'; WT_SESSION = 'test' } '256' 'lean' ($esc + '[38;5;31m') ($esc + '[34m')) -and $all
    $all = (Invoke-Case 'Lean 8 emits basic SGR only' @{ W10K_COLOR_MODE = '8'; WT_SESSION = 'test' } '8' 'lean' ($esc + '[34m') ($esc + '[38;5;31m')) -and $all
    'RESULT: ' + $(if ($all) { 'PASS' } else { 'FAIL' })
    if (-not $all) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
