# Checks the color mode end to end in a piped ConsoleHost: TrueColor SGR vs xterm 256 indices.
# Usage: pwsh -NoProfile -File tests/colors-sim.ps1
param([string] $Repo = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('w10k-col-' + [guid]::NewGuid().ToString('N'))
$mod = Join-Path $root 'mod'
New-Item -ItemType Directory -Force -Path $root | Out-Null
try {
    & (Join-Path $Repo 'scripts/build-module.ps1') -OutDir $mod | Out-Null
    $cfg = Join-Path $root 'w10k.json'
    '{ "Version": 1, "Preset": "Rainbow", "Separator": "Nerd", "TwoLine": false, "TransientPrompt": false, "RightPrompt": false, "DurationThresholdMs": 2000, "WaitBudgetMs": 50 }' | Set-Content -LiteralPath $cfg -Encoding utf8
    $psm = Join-Path $mod 'W10k.psm1'

    function Invoke-Case([string] $Name, [string[]] $Setup, [string] $Want, [string] $ConfigMode = '') {
        # Piped ConsoleHost still runs the prompt, and its SGR survives the capture.
        $useCfg = $cfg
        if ($ConfigMode) {
            $useCfg = Join-Path $root ('w10k-' + $ConfigMode + '.json')
            '{ "Version": 1, "Preset": "Rainbow", "Separator": "Nerd", "TwoLine": false, "TransientPrompt": false, "RightPrompt": false, "ColorMode": "' + $ConfigMode + '", "DurationThresholdMs": 2000, "WaitBudgetMs": 50 }' | Set-Content -LiteralPath $useCfg -Encoding utf8
        }
        $pre = @('Remove-Item Env:W10K_COLOR_MODE -ErrorAction SilentlyContinue', 'Remove-Item Env:WT_SESSION -ErrorAction SilentlyContinue')
        $cmd = @("`$env:W10K_CONFIG_PATH = '$useCfg'") + $pre + $Setup + @("Import-Module '$psm'", '$null = 1', 'exit')
        $raw = (($cmd -join [Environment]::NewLine) | pwsh -NoProfile -NoLogo 2>&1 | Out-String)
        $has256 = $raw -match '\x1b\[(38|48);5;'
        $has24 = $raw -match '\x1b\[(38|48);2;'
        $has8 = $raw -match '\x1b\[(3[0-7]|4[0-7])m'
        $ok = switch ($Want) {
            '256' { $has256 -and -not $has24 -and -not $has8 }
            '8' { $has8 -and -not $has256 -and -not $has24 }
            default { $has24 -and -not $has256 -and -not $has8 }
        }
        Write-Host ("  {0}: {1} (256={2} truecolor={3} 8={4})" -f $Name, $(if ($ok) { 'PASS' } else { 'FAIL' }), $has256, $has24, $has8)
        return $ok
    }

    $all = $true
    $all = (Invoke-Case 'auto, TERM=xterm-256color' @('$env:TERM = ''xterm-256color''') '256') -and $all
    $all = (Invoke-Case 'auto, WT_SESSION set' @('$env:TERM = ''xterm-256color''', '$env:WT_SESSION = ''test''') 'truecolor') -and $all
    $all = (Invoke-Case 'W10K_COLOR_MODE=256 overrides WT' @('$env:WT_SESSION = ''test''', '$env:W10K_COLOR_MODE = ''256''') '256') -and $all
    $all = (Invoke-Case 'W10K_COLOR_MODE=truecolor overrides TERM' @('$env:TERM = ''xterm-256color''', '$env:W10K_COLOR_MODE = ''truecolor''') 'truecolor') -and $all
    $all = (Invoke-Case 'config ColorMode=TrueColor over TERM' @('$env:TERM = ''xterm-256color''') 'truecolor' 'TrueColor') -and $all
    $all = (Invoke-Case 'config ColorMode=Ansi256 over WT' @('$env:WT_SESSION = ''test''') '256' 'Ansi256') -and $all
    $all = (Invoke-Case 'config ColorMode=Ansi8 over WT' @('$env:WT_SESSION = ''test''') '8' 'Ansi8') -and $all
    $all = (Invoke-Case 'W10K_COLOR_MODE=8 overrides config TrueColor' @('$env:W10K_COLOR_MODE = ''8''') '8' 'TrueColor') -and $all
    'RESULT: ' + $(if ($all) { 'PASS' } else { 'FAIL' })
    if (-not $all) { exit 1 }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }