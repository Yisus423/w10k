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
w10k configure - interactive prompt wizard

Keys:
  1..N           pick an option
  Enter          accept the recommended option
  Esc            cancel without saving

Steps:
  Q1  glyph test    falls back to ASCII when your font lacks the glyphs
  Q2  style         Lean | Classic | Rainbow (powerline) | Pure
  Q3  height        one line | two lines
  Q4  transient     collapse the previous command line
  Q5  right prompt  command duration at the right edge
  Q6  apply and save

Saved to ~/.config/w10k/w10k.json
'@
}
function script:Write-W10kPreview {
    $cmd = 'git status --short'
    $width = 0
    try { $width = [Console]::WindowWidth } catch { }
    if ($width -gt 0) {
        $preview = $script:engine.RenderPreview([Math]::Max(20, $width - 4), $cmd)
    }
    else {
        $preview = $script:engine.RenderPreview()
    }
    [Console]::Out.Write('  ' + $preview + "`n")
}

function script:Write-W10kScreen {
    param([string] $Step, [string] $Title, [string[]] $Labels, [int] $Default)
    Clear-Host
    Write-Host ''
    Write-Host '  w10k configure' -ForegroundColor Cyan -NoNewline
    Write-Host ('   ' + $Step) -ForegroundColor DarkGray
    Write-Host ''
    Write-Host '  preview:' -ForegroundColor DarkGray
    Write-W10kPreview
    Write-Host ''
    Write-Host ('  ' + $Title) -ForegroundColor White
    for ($i = 0; $i -lt $Labels.Count; $i++) {
        $mark = if ($i -eq $Default) { '  (recommended)' } else { '' }
        Write-Host ('    {0}. {1}{2}' -f ($i + 1), $Labels[$i], $mark)
    }
    Write-Host ''
    Write-Host '  type 1-N, Enter = recommended, Esc = cancel' -ForegroundColor DarkGray
    Write-Host '  > ' -NoNewline -ForegroundColor Cyan
}

function script:Read-W10kChoice {
    param([string] $Step, [string] $Title, [string[]] $Labels, [int] $Default)
    while ($true) {
        Write-W10kScreen $Step $Title $Labels $Default
        $key = [Console]::ReadKey($true)
        if ($key.Key -eq [ConsoleKey]::Escape) { return -1 }
        if ($key.Key -eq [ConsoleKey]::Enter) { return $Default }
        $c = $key.KeyChar
        if ($c -ge '1' -and [int]$c -le ([int][char]'0' + $Labels.Count)) {
            return ([int]$c - [int][char]'1')
        }
    }
}

function script:Invoke-W10kConfigure {
    param([switch] $Help)
    if ($Help) { Show-W10kConfigureHelp; return }
    if ([Console]::IsInputRedirected) { throw 'w10k configure needs an interactive console.' }

    $cfg = $script:config.Clone()
    $oldEncoding = $null
    try { $oldEncoding = [Console]::OutputEncoding } catch { }
    $saved = $false

    try {
        try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }

        # Q1: glyph test (p10k-style diamond test). When the font lacks the glyphs, use ASCII.
        $glyph = Read-W10kChoice 'Q1/6' 'Can your terminal draw these glyphs?    ❯   ▲   ●   ─' @('Yes', 'No, use ASCII   ( >  +  !  ?  )') 0
        if ($glyph -lt 0) { throw 'cancel' }
        if ($glyph -eq 1) { $cfg.Separator = [W10k.PromptSeparator]::Ascii }
        $script:engine.ApplyConfig($cfg)

        $p = Read-W10kChoice 'Q2/6' 'Select a style' @('Lean', 'Classic', 'Rainbow (powerline)', 'Pure') 0
        if ($p -lt 0) { throw 'cancel' }
        $cfg.Preset = @('Lean', 'Classic', 'Rainbow', 'Pure')[$p]
        $script:engine.ApplyConfig($cfg)

        $h = Read-W10kChoice 'Q3/6' 'Prompt height' @('One line', 'Two lines') 0
        if ($h -lt 0) { throw 'cancel' }
        $cfg.TwoLine = ($h -eq 1)
        $script:engine.ApplyConfig($cfg)

        $t = Read-W10kChoice 'Q4/6' 'Collapse the previous command line? (transient prompt)' @('No', 'Yes') 0
        if ($t -lt 0) { throw 'cancel' }
        $cfg.TransientPrompt = ($t -eq 1)

        $r = Read-W10kChoice 'Q5/6' 'Show the command duration at the right edge?' @('No', 'Yes') 0
        if ($r -lt 0) { throw 'cancel' }
        $cfg.RightPrompt = ($r -eq 1)
        $script:engine.ApplyConfig($cfg)

        $save = Read-W10kChoice 'Q6/6' 'Apply and save?' @('Yes', 'No, discard') 0
        if ($save -ne 0) { throw 'cancel' }
        $saved = $true
    }
    catch {
        if ($_.Exception.Message -ne 'cancel') { throw }
        $saved = $false
    }
    finally {
        if ($oldEncoding) { try { [Console]::OutputEncoding = $oldEncoding } catch { } }
    }

    if ($saved) {
        $cfg.Save()
        $script:config = $cfg
        $script:engine.ApplyConfig($cfg)
        Enable-W10kTransient ([bool]$cfg.TransientPrompt)
        Clear-Host
        Write-Host ("  saved: {0}" -f [W10k.W10kConfig]::DefaultPath()) -ForegroundColor Green
    }
    else {
        $script:engine.ApplyConfig($script:config)
        Enable-W10kTransient ([bool]$script:config.TransientPrompt)
        Clear-Host
        Write-Host '  cancelled (nothing saved)' -ForegroundColor Yellow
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