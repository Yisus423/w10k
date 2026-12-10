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

# S5 transient prompt: an Enter key handler re-invokes the prompt with the global flag set,
# so the line collapses to just the sign before the command output is printed. Unlike a
# background thread, a PSReadLine key handler runs with a runspace, so InvokePrompt() calls
# our prompt instead of rendering the startup-default "PS>".
$script:w10kTransientInstalled = $false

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
    $script:engine.Render($?, $PWD.ProviderPath)
}

try { Enable-W10kTransient ([bool]$script:config.TransientPrompt) } catch { }

function script:Invoke-W10kConfigure {
    if ([Console]::IsInputRedirected) {
        throw 'w10k configure needs an interactive console.'
    }

    $cfg = $script:config
    $saved = $false

    while ($true) {
        $script:engine.ApplyConfig($cfg)
        Clear-Host
        Write-Host 'w10k configure' -ForegroundColor Cyan
        Write-Host ("preset: {0}   separator: {1}   two-line: {2}   transient: {3}   right: {4}" -f `
            $cfg.Preset, $cfg.Separator, $cfg.TwoLine, $cfg.TransientPrompt, $cfg.RightPrompt)
        Write-Host '1 Lean   2 Classic   3 Rainbow   4 Pure   |   s separator   l two-line   t transient   r right prompt' -ForegroundColor DarkGray
        Write-Host 'q save & quit                             |   Esc quit without saving' -ForegroundColor DarkGray
        Write-Host ''
        Write-Host 'preview:' -ForegroundColor DarkGray
        [Console]::Out.Write('  ' + $script:engine.RenderPreview() + 'git status --short' + "`n")

        $key = [Console]::ReadKey($true)
        switch ($key.KeyChar) {
            '1' { $cfg.Preset = [W10k.PromptPreset]::Lean }
            '2' { $cfg.Preset = [W10k.PromptPreset]::Classic }
            '3' { $cfg.Preset = [W10k.PromptPreset]::Rainbow }
            '4' { $cfg.Preset = [W10k.PromptPreset]::Pure }
            's' {
                $cfg.Separator = if ($cfg.Separator -eq [W10k.PromptSeparator]::Nerd) {
                    [W10k.PromptSeparator]::Ascii
                } else {
                    [W10k.PromptSeparator]::Nerd
                }
            }
            'l' { $cfg.TwoLine = -not $cfg.TwoLine }
            't' { $cfg.TransientPrompt = -not $cfg.TransientPrompt }
            'r' { $cfg.RightPrompt = -not $cfg.RightPrompt }
            'q' {
                $cfg.Save()
                $script:config = $cfg
                Enable-W10kTransient ([bool]$cfg.TransientPrompt)
                $saved = $true
            }
        }

        if ($saved) { break }
        if ($key.Key -eq [ConsoleKey]::Escape) {
            $script:engine.ApplyConfig($script:config)
            Enable-W10kTransient ([bool]$script:config.TransientPrompt)
            break
        }
    }

    Clear-Host
    if ($saved) {
        Write-Host ("saved: {0}" -f [W10k.W10kConfig]::DefaultPath()) -ForegroundColor Green
    } else {
        Write-Host 'cancelled (nothing saved)' -ForegroundColor Yellow
    }
}

function global:w10k {
    [CmdletBinding()]
    param(
        [Parameter(Position = 0)]
        [string] $Command = 'help'
    )

    switch ($Command.ToLowerInvariant()) {
        'configure' { Invoke-W10kConfigure }
        'status' {
            'preset      : {0}' -f $script:config.Preset
            'separator   : {0}' -f $script:config.Separator
            'two-line    : {0}' -f $script:config.TwoLine
            'transient   : {0}' -f $script:config.TransientPrompt
            'right-prompt: {0}' -f $script:config.RightPrompt
            'cache dirs  : {0}' -f $script:engine.CacheCount
            'config file : {0}' -f [W10k.W10kConfig]::DefaultPath()
        }
        default {
            'Usage: w10k configure | w10k status'
        }
    }
}

try { $script:engine.WarmUp($PWD.ProviderPath) } catch { }

$ExecutionContext.SessionState.Module.OnRemove = {
    try { $script:engine.Dispose() } catch { }
}