#Requires -Version 7.4
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$dll = Join-Path $PSScriptRoot 'W10k.Core.dll'
if (-not (Test-Path $dll)) {
    throw "W10k.Core.dll is missing next to W10k.psm1. Run scripts/build-module.ps1."
}

# Loaded from an already-built file so the module stays dependency-free.
Add-Type -Path $dll

$script:engine = [W10k.Engine]::Start($PSScriptRoot)
$script:config = [W10k.W10kConfig]::Load()
$script:engine.ApplyConfig($script:config)
$script:w10kTransientInstalled = $false
# Strict mode forbids reading an unset variable; the prompt reads this on every render.
$global:__w10kTransient = $false

# S5 transient prompt: an Enter key handler re-invokes the prompt with the global flag set,
# so the line collapses to just the sign before the command output is printed. A PSReadLine
# key handler runs with a runspace, so InvokePrompt() calls our prompt (unlike background threads).
function script:Enable-W10kTransient([bool] $Enabled) {
    if (-not (Get-Command Set-PSReadLineKeyHandler -ErrorAction SilentlyContinue)) { return }
    if ($Enabled) {
        Set-PSReadLineKeyHandler -Key Enter -ScriptBlock {
            $line = $null; $cursor = $null
            [Microsoft.PowerShell.PSConsoleReadLine]::GetBufferState([ref]$line, [ref]$cursor)
            if ($line.Trim().Length -gt 0) {
                $global:__w10kTransient = $true
                try { [Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt() }
                finally { $global:__w10kTransient = $false }
            }
            [Microsoft.PowerShell.PSConsoleReadLine]::AcceptLine()
        }
        $script:w10kTransientInstalled = $true
    }
    elseif ($script:w10kTransientInstalled) {
        # Only undo our own handler; never clobber a user binding when transient was off at import.
        Set-PSReadLineKeyHandler -Key Enter -Function AcceptLine
        $script:w10kTransientInstalled = $false
    }
}

# PowerShell's location is the source of truth; Environment.CurrentDirectory can diverge.
function global:prompt {
    if ($global:__w10kTransient) { return $script:engine.RenderTransient() }
    # Non-filesystem providers (Env:, Function:, Registry:) have no git; ProviderPath is stale/empty.
    if ($PWD.Provider.Name -ne 'FileSystem') { return $script:engine.RenderConsole($PWD.Path) }
    $script:engine.Render($?, $PWD.ProviderPath)
}

try { Enable-W10kTransient ([bool]$script:config.TransientPrompt) } catch { }
try { $script:engine.WarmUp($PWD.ProviderPath) } catch { }

function script:Show-W10kHelp {
@'
w10k - fast native prompt for PowerShell 7.4+

Usage:
  w10k                 show this help
  w10k status          show current settings
  w10k version         show the module version
  w10k configure       open the interactive configurator
  w10k configure -h    configure help

Options:
  -h, -Help            show help
'@
}

function script:Show-W10kConfigureHelp {
@'
w10k configure - interactive prompt configurator

Keys:
  up / down      move between settings
  left / right   change the selected value
  Enter, Space   toggle a switch or cycle a choice
  1..5           jump to a setting
  s, q           save and quit
  Esc            quit without saving

Settings:
  Preset         Lean | Classic | Rainbow | Pure
  Separator      Nerd (powerline glyphs) | Ascii
  Two-line       one line by default; two lines when on
  Transient      collapse the previous command line to the prompt sign
  Right prompt   show the command duration at the right edge

Saved to ~/.config/w10k/w10k.json
'@
}

function script:Get-W10kSetting([W10k.W10kConfig] $cfg, [string] $Key) {
    switch ($Key) {
        'Preset' { return [string]$cfg.Preset }
        'Separator' { return [string]$cfg.Separator }
        'TwoLine' { return $(if ($cfg.TwoLine) { 'on' } else { 'off' }) }
        'TransientPrompt' { return $(if ($cfg.TransientPrompt) { 'on' } else { 'off' }) }
        'RightPrompt' { return $(if ($cfg.RightPrompt) { 'on' } else { 'off' }) }
    }
}

function script:Set-W10kSetting([W10k.W10kConfig] $cfg, [string] $Key, [int] $Step) {
    switch ($Key) {
        'Preset' {
            $values = [Enum]::GetValues([W10k.PromptPreset])
            $i = [Array]::IndexOf($values, $cfg.Preset)
            $cfg.Preset = $values[($i + $Step + $values.Length) % $values.Length]
        }
        'Separator' {
            $values = [Enum]::GetValues([W10k.PromptSeparator])
            $i = [Array]::IndexOf($values, $cfg.Separator)
            $cfg.Separator = $values[($i + $Step + $values.Length) % $values.Length]
        }
        'TwoLine' { $cfg.TwoLine = -not $cfg.TwoLine }
        'TransientPrompt' { $cfg.TransientPrompt = -not $cfg.TransientPrompt }
        'RightPrompt' { $cfg.RightPrompt = -not $cfg.RightPrompt }
    }
}

function script:Write-W10kPreview {
    $cmd = 'git status --short'
    $width = 0
    try { $width = [Console]::WindowWidth } catch { }
    if ($width -gt 0) {
        # The engine places the sample command after the sign; the right prompt goes to the edge.
        $preview = $script:engine.RenderPreview([Math]::Max(20, $width - 4), $cmd)
    }
    else {
        $preview = $script:engine.RenderPreview()
    }
    [Console]::Out.Write('   ' + $preview + "`n")
}

function script:Invoke-W10kConfigure {
    param([switch] $Help)
    if ($Help) { Show-W10kConfigureHelp; return }
    if ([Console]::IsInputRedirected) { throw 'w10k configure needs an interactive console.' }

    $rows = @(
        @{ Key = 'Preset'; Label = 'Preset'; Hint = 'Lean | Classic | Rainbow | Pure' }
        @{ Key = 'Separator'; Label = 'Separator'; Hint = 'Nerd | Ascii' }
        @{ Key = 'TwoLine'; Label = 'Two-line' }
        @{ Key = 'TransientPrompt'; Label = 'Transient' }
        @{ Key = 'RightPrompt'; Label = 'Right prompt' }
    )
    $cfg = $script:config.Clone()
    $selected = 0
    $saved = $false
    $oldEncoding = $null
    try { $oldEncoding = [Console]::OutputEncoding } catch { }

    try {
        # The real prompt is written by PSReadLine in UTF-8; [Console]::Out uses the
        # code page, which turned ❯ / ↑ / powerline glyphs into '?'. Force UTF-8 here.
        try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }

        while ($true) {
            $script:engine.ApplyConfig($cfg)
            Clear-Host
            Write-Host ' w10k configure' -ForegroundColor Cyan
            Write-Host ' up/down move   left/right change   Enter toggle   s save   Esc cancel' -ForegroundColor DarkGray
            Write-Host ''

            for ($i = 0; $i -lt $rows.Count; $i++) {
                $value = Get-W10kSetting $cfg $rows[$i].Key
                $text = ' {0} {1,-10}' -f ($rows[$i].Label.PadRight(13)), $value
                $hint = if ($rows[$i].ContainsKey('Hint')) { '   ' + $rows[$i].Hint } else { '' }
                if ($i -eq $selected) {
                    Write-Host (' >' + $text.PadRight(30)) -ForegroundColor Black -BackgroundColor Cyan -NoNewline
                    Write-Host $hint -ForegroundColor DarkGray
                }
                else {
                    Write-Host ('  ' + $text) -NoNewline
                    Write-Host $hint -ForegroundColor DarkGray
                }
            }

            Write-Host ''
            Write-Host ' preview:' -ForegroundColor DarkGray
            Write-W10kPreview

            $key = [Console]::ReadKey($true)
            $name = $key.Key.ToString()

            if ($name -eq 'UpArrow') { $selected = ($selected - 1 + $rows.Count) % $rows.Count; continue }
            if ($name -eq 'DownArrow') { $selected = ($selected + 1) % $rows.Count; continue }
            if ($name -eq 'LeftArrow') { Set-W10kSetting $cfg $rows[$selected].Key -1; continue }
            if ($name -eq 'RightArrow') { Set-W10kSetting $cfg $rows[$selected].Key 1; continue }
            if ($name -eq 'Enter' -or $name -eq 'Spacebar') { Set-W10kSetting $cfg $rows[$selected].Key 1; continue }

            if ($name -eq 'Escape') {
                $script:engine.ApplyConfig($script:config)
                Enable-W10kTransient ([bool]$script:config.TransientPrompt)
                break
            }

            $char = [char]::ToLowerInvariant($key.KeyChar)
            if ($char -eq 's' -or $char -eq 'q') { $saved = $true; break }
            if ($char -ge '1' -and $char -le '5') { $selected = [int][string]$char - 1 }
        }
    }
    finally {
        if ($oldEncoding) { try { [Console]::OutputEncoding = $oldEncoding } catch { } }
    }

    if ($saved) {
        $cfg.Save()
        $script:config = $cfg
        $script:engine.ApplyConfig($cfg)
        Enable-W10kTransient ([bool]$cfg.TransientPrompt)
    }

    Clear-Host
    if ($saved) {
        Write-Host (" saved: {0}" -f [W10k.W10kConfig]::DefaultPath()) -ForegroundColor Green
    }
    else {
        Write-Host ' cancelled (nothing saved)' -ForegroundColor Yellow
    }
}

function global:w10k {
    [CmdletBinding()]
    param(
        [Parameter(Position = 0)]
        [string] $Command = 'help',

        [Alias('h', '?')]
        [switch] $Help,

        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]] $Rest
    )

    if ($Command.ToLowerInvariant() -eq 'configure') {
        if ($Help -or ($Rest -contains '-h') -or ($Rest -contains '--help')) {
            Show-W10kConfigureHelp
            return
        }
        Invoke-W10kConfigure
        return
    }

    if ($Help -or $Command -in '-h', '--help', 'help', '-?') {
        Show-W10kHelp
        return
    }

    switch ($Command.ToLowerInvariant()) {
        'version' {
            'w10k {0}' -f $ExecutionContext.SessionState.Module.Version
        }
        'status' {
            'version     : {0}' -f $ExecutionContext.SessionState.Module.Version
            'preset      : {0}' -f $script:config.Preset
            'separator   : {0}' -f $script:config.Separator
            'two-line    : {0}' -f $script:config.TwoLine
            'transient   : {0}' -f $script:config.TransientPrompt
            'right-prompt: {0}' -f $script:config.RightPrompt
            'cache dirs  : {0}' -f $script:engine.CacheCount
            'config file : {0}' -f [W10k.W10kConfig]::DefaultPath()
        }
        default { Show-W10kHelp }
    }
}

$ExecutionContext.SessionState.Module.OnRemove = {
    try { $script:engine.Dispose() } catch { }
}