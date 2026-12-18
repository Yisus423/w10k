#Requires -Version 7.4
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$dll = Join-Path $PSScriptRoot 'W10k.Core.dll'
if (-not (Test-Path $dll)) {
    throw "W10k.Core.dll is missing next to W10k.psm1. Run scripts/build-module.ps1."
}

# Loaded from an already-built file so the module stays dependency-free.
# LoadFrom maps the DLL directly; Add-Type adds its own command setup on top of loading
# an already-built file. Re-importing the same file reuses the loaded assembly; a
# different copy already loaded in this session fails loudly instead of running this
# script against older types.
$core = [System.AppDomain]::CurrentDomain.GetAssemblies() |
    Where-Object { $_.GetName().Name -eq 'W10k.Core' } | Select-Object -First 1
if (-not $core) {
    $core = [System.Reflection.Assembly]::LoadFrom($dll)
}
elseif ($core.Location -ne [System.IO.Path]::GetFullPath($dll)) {
    throw "W10k.Core is already loaded from '$($core.Location)'. Start a new shell to load '$dll'."
}

$script:engine = [W10k.Engine]::Start($PSScriptRoot)
$script:config = [W10k.W10kConfig]::Load()
$script:engine.ApplyConfig($script:config)
$script:w10kTransientInstalled = $false
$script:glyphFallback = $false

# S13: an output encoding that cannot carry a glyph replaces it with '?'. Detect it once, try
# UTF-8 (the usual cause), and fall back to ASCII rather than printing a broken prompt.
function script:Initialize-W10kGlyphs {
    $enc = $null
    try { $enc = [Console]::OutputEncoding } catch { return }
    if (-not $enc) { return }
    if ($script:engine.CanRenderGlyphs($enc)) { return }
    try {
        [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
        if ($script:engine.CanRenderGlyphs([Console]::OutputEncoding)) { return }
    }
    catch { }
    $script:config.Separator = [W10k.PromptSeparator]::Ascii
    $script:engine.ApplyConfig($script:config)
    $script:glyphFallback = $true
}
Initialize-W10kGlyphs
# Strict mode forbids reading an unset variable; the prompt reads this on every render.
$global:__w10kTransient = $false

# S5 transient prompt: an Enter key handler re-invokes the prompt with the global flag set,
# so the line collapses to just the sign before the command output is printed. A PSReadLine
# key handler runs with a runspace, so InvokePrompt() calls our prompt (unlike background threads).
function script:Enable-W10kTransient([bool] $Enabled) {
    # Nothing to undo when transient was never installed; probing for the cmdlet first would
    # autoload PSReadLine into shells that do not use it.
    if (-not $Enabled -and -not $script:w10kTransientInstalled) { return }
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

# S7: duration comes from PowerShell's own history timestamps for the command that just ran.
# Get-History inside the prompt returns that command; the engine hides anything below
# DurationThresholdMs and puts the duration on the right prompt when RightPrompt is on.
# Enter on an empty line adds no history entry: the engine sees the same id and clears the
# duration instead of showing the previous command's time again.
function script:Set-W10kDuration {
    $id = 0L
    $ms = 0L
    try {
        $last = Get-History -Count 1 -ErrorAction Stop
        if ($last) {
            $id = [long]$last.Id
            if ($last.Duration.TotalMilliseconds -gt 0) {
                $ms = [long][Math]::Round($last.Duration.TotalMilliseconds)
            }
        }
    }
    catch { }
    $script:engine.SetHistory($id, $ms)
}

# PowerShell's location is the source of truth; Environment.CurrentDirectory can diverge.
function global:prompt {
    # Captured before anything else runs: calling a function resets $? to its own outcome.
    $ok = $?
    if ($global:__w10kTransient) { return $script:engine.RenderTransient() }
    # Non-filesystem providers (Env:, Function:, Registry:) have no git; ProviderPath is stale/empty.
    if ($PWD.Provider.Name -ne 'FileSystem') { return $script:engine.RenderConsole($PWD.Path) }
    Set-W10kDuration
    $script:engine.Render($ok, $PWD.ProviderPath)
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
  w10k doctor          check profile, encoding, glyphs and fonts
  w10k doctor -Fix     apply the safe fixes (profile import, UTF-8)

Options:
  -h, -Help            show help
'@
}

function script:Show-W10kConfigureHelp {
@'
w10k configure - interactive prompt wizard (p10k/tide style)

Every option shows its own live preview. One key picks; no Enter needed.
  (1)..(4)   pick that option
  (y) (n)    yes / no
  (r)        restart from the beginning
  (q)        quit without saving
  Esc        quit without saving

Steps:
  1  font and glyphs  "does this look like a diamond?"  (No -> ASCII)
  2  style            Lean | Classic | Rainbow | Pure
  3  prompt colors    TrueColor (24-bit) | 256 colors | 8 colors (p10k's Prompt Colors)
  4  height           one line | two lines
  5  transient        collapse the previous command line
  6  right prompt     command duration at the right edge
  7  time             current time: No | 12-hour | 24-hour
  8  finish           overwrite the config or print it

Saved to ~/.config/w10k/w10k.json
'@
}

function script:Show-W10kDoctorHelp {
@'
w10k doctor - check that w10k can actually render in this machine

Checks the module, your PowerShell profile import, the active prompt function,
the console encoding, every prompt glyph, the Windows Terminal font faces and
the bundled gitstatusd.

Options:
  -Fix, --fix   add the missing profile import and set UTF-8 output encoding

Nothing is changed without -Fix.
'@
}

function script:Get-W10kWidth {
    $w = 0
    try { $w = [Console]::WindowWidth } catch { }
    if ($w -le 0) { $w = 80 }
    return $w
}

function script:Write-W10kTitle([string] $Text) {
    Clear-Host
    $pad = [Math]::Max(2, [int](((Get-W10kWidth) - $Text.Length) / 2))
    Write-Host ''
    Write-Host ((' ' * $pad) + $Text) -ForegroundColor White
    Write-Host ''
}

# p10k and tide print each option followed by the prompt it produces. Same idea, one engine.
function script:Write-W10kOption {
    param(
        [string] $Key,
        [string] $Label,
        [W10k.W10kConfig] $Preview,
        [switch] $Transient
    )

    Write-Host ('  ({0})  {1}' -f $Key, $Label) -ForegroundColor White
    if ($Preview) {
        $script:engine.ApplyConfig($Preview)
        $width = [Math]::Max(20, (Get-W10kWidth) - 9)
        if ($Transient) {
            [Console]::Out.Write('       ' + $script:engine.RenderPreview($width, 'git pull') + "`n")
            [Console]::Out.Write('       ' + $script:engine.RenderTransient() + 'git branch x' + "`n")
        }
        else {
            [Console]::Out.Write('       ' + $script:engine.RenderPreview($width, 'git status --short') + "`n")
        }
    }
    Write-Host ''
}

function script:Read-W10kMenu {
    param([string] $Allowed, [switch] $NoRestart)

    $keys = $Allowed
    if (-not $NoRestart) { $keys += 'r' }
    $keys += 'q'
    $label = (($keys.ToCharArray() -join '/'))
    while ($true) {
        Write-Host ('  Choice [{0}] ' -f $label) -NoNewline -ForegroundColor Cyan
        $key = [Console]::ReadKey($true)
        if ($key.Key -eq [ConsoleKey]::Escape) {
            Write-Host 'q' -ForegroundColor DarkGray
            return 'q'
        }
        $c = [string][char]::ToLowerInvariant($key.KeyChar)
        if ($c.Length -eq 1 -and [int][char]$c -ge 32) { Write-Host $c -ForegroundColor DarkGray }
        else { Write-Host '' }
        if ($c -eq 'q') { return 'q' }
        if ($c -eq 'r' -and -not $NoRestart) { return 'r' }
        if ($c.Length -eq 1 -and $keys.Contains($c)) { return $c }
        Write-Host '  (press one of the keys shown)' -ForegroundColor DarkGray
    }
}

function script:Invoke-W10kConfigure {
    param([switch] $Help)
    if ($Help) { Show-W10kConfigureHelp; return }
    if ([Console]::IsInputRedirected) { throw 'w10k configure needs an interactive console.' }

    $oldEncoding = $null
    try { $oldEncoding = [Console]::OutputEncoding } catch { }
    $saved = $false
    $printOnly = $false
    $final = $null

    try {
        try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }

        while ($true) {
            $cfg = $script:config.Clone()
            try {
                # 1. Font and glyphs. The encoding check is deterministic; the diamond is the
                # only way to tell whether the FONT has the glyphs (p10k asks exactly this).
                if (-not $script:engine.CanRenderGlyphs([Console]::OutputEncoding)) {
                    $cfg.Separator = [W10k.PromptSeparator]::Ascii
                    Write-W10kTitle 'Font And Glyphs'
                    Write-Host '  This console cannot carry these glyphs, so w10k uses ASCII.' -ForegroundColor Yellow
                    Write-Host '  Without this the prompt prints "?" instead of the symbols.' -ForegroundColor Yellow
                    Write-W10kOption 'c' 'Continue with ASCII.' $cfg
                    $ans = Read-W10kMenu 'c' -NoRestart
                    if ($ans -eq 'q') { throw 'quit' }
                }
                else {
                    Write-W10kTitle 'Font And Glyphs'
                    Write-Host '  Does this look like a diamond (rotated square)?' -ForegroundColor White
                    Write-Host '  reference: https://graphemica.com/%E2%97%86' -ForegroundColor DarkGray
                    Write-Host ''
                    Write-Host ('  --->  ' + [char]0xE0B2 + [char]0xE0B0 + '  <---')
                    Write-Host ''
                    Write-Host '  (y)  Yes.' -ForegroundColor White
                    Write-Host ''
                    Write-Host '  (n)  No, use ASCII  ( >  ^  v  x ).' -ForegroundColor White
                    Write-Host ''
                    $ans = Read-W10kMenu 'yn' -NoRestart
                    if ($ans -eq 'q') { throw 'quit' }
                    if ($ans -eq 'n') { $cfg.Separator = [W10k.PromptSeparator]::Ascii }
                    $script:engine.ApplyConfig($cfg)
                }

                # 2. Style. Pure needs the glyphs, so it is offered only when they render (p10k).
                Write-W10kTitle 'Prompt Style'
                $presets = @('Lean', 'Classic', 'Rainbow')
                for ($i = 0; $i -lt $presets.Count; $i++) {
                    $c = $cfg.Clone()
                    $c.Preset = [W10k.PromptPreset]$presets[$i]
                    Write-W10kOption ([string]($i + 1)) $presets[$i] $c
                }
                $allowed = '123'
                if ($cfg.Separator -ne [W10k.PromptSeparator]::Ascii) {
                    $c = $cfg.Clone()
                    $c.Preset = [W10k.PromptPreset]::Pure
                    Write-W10kOption '4' 'Pure' $c
                    $allowed = '1234'
                }
                $ans = Read-W10kMenu $allowed
                if ($ans -eq 'q') { throw 'quit' }
                if ($ans -eq 'r') { throw 'restart' }
                $cfg.Preset = [W10k.PromptPreset]@('Lean', 'Classic', 'Rainbow', 'Pure')[[int]$ans - 1]
                $script:engine.ApplyConfig($cfg)

                # 3. Prompt colors. p10k's Prompt Colors asks 256 vs 8 colors. w10k can emit
                # TrueColor (24-bit), xterm 256-color SGR and basic ANSI 8 colors (the terminal
                # theme's own palette, visibly different like p10k's 8-color style).
                Write-W10kTitle 'Prompt Colors'
                $c = $cfg.Clone(); $c.ColorMode = [W10k.ColorPreference]::TrueColor
                Write-W10kOption '1' 'TrueColor (24-bit).' $c
                $c = $cfg.Clone(); $c.ColorMode = [W10k.ColorPreference]::Ansi256
                Write-W10kOption '2' '256 colors.' $c
                $c = $cfg.Clone(); $c.ColorMode = [W10k.ColorPreference]::Ansi8
                Write-W10kOption '3' '8 colors.' $c
                $ans = Read-W10kMenu '123'
                if ($ans -eq 'q') { throw 'quit' }
                if ($ans -eq 'r') { throw 'restart' }
                switch ($ans) {
                    '1' { $cfg.ColorMode = [W10k.ColorPreference]::TrueColor }
                    '2' { $cfg.ColorMode = [W10k.ColorPreference]::Ansi256 }
                    default { $cfg.ColorMode = [W10k.ColorPreference]::Ansi8 }
                }
                $script:engine.ApplyConfig($cfg)

                # 4. Height. Pure forces a single empty line, so it never asks.
                if ($cfg.Preset -eq [W10k.PromptPreset]::Pure) {
                    $cfg.TwoLine = $false
                }
                else {
                    Write-W10kTitle 'Prompt Height'
                    $c = $cfg.Clone(); $c.TwoLine = $false
                    Write-W10kOption '1' 'One line.' $c
                    $c = $cfg.Clone(); $c.TwoLine = $true
                    Write-W10kOption '2' 'Two lines.' $c
                    $ans = Read-W10kMenu '12'
                    if ($ans -eq 'q') { throw 'quit' }
                    if ($ans -eq 'r') { throw 'restart' }
                    $cfg.TwoLine = ($ans -eq '2')
                    $script:engine.ApplyConfig($cfg)
                }

                # 5. Transient prompt.
                Write-W10kTitle 'Enable Transient Prompt?'
                $c = $cfg.Clone(); $c.TransientPrompt = $true
                Write-W10kOption 'y' 'Yes, collapse the previous command line.' $c -Transient
                $c = $cfg.Clone(); $c.TransientPrompt = $false
                Write-W10kOption 'n' 'No, keep every command line.' $c
                $ans = Read-W10kMenu 'yn'
                if ($ans -eq 'q') { throw 'quit' }
                if ($ans -eq 'r') { throw 'restart' }
                $cfg.TransientPrompt = ($ans -eq 'y')
                $script:engine.ApplyConfig($cfg)

                # 6. Right prompt. Pure hides the duration by design, so the toggle would be a no-op.
                if ($cfg.Preset -eq [W10k.PromptPreset]::Pure) {
                    $cfg.RightPrompt = $false
                }
                else {
                    Write-W10kTitle 'Show The Command Duration At The Right Edge?'
                    $c = $cfg.Clone(); $c.RightPrompt = $true
                    Write-W10kOption 'y' 'Yes, right prompt.' $c
                    $c = $cfg.Clone(); $c.RightPrompt = $false
                    Write-W10kOption 'n' 'No, keep the prompt inline.' $c
                    $ans = Read-W10kMenu 'yn'
                    if ($ans -eq 'q') { throw 'quit' }
                    if ($ans -eq 'r') { throw 'restart' }
                    $cfg.RightPrompt = ($ans -eq 'y')
                    $script:engine.ApplyConfig($cfg)
                }

                # 7. Current time. p10k asks this too: No / 12-hour / 24-hour.
                Write-W10kTitle 'Show Current Time?'
                $c = $cfg.Clone(); $c.TimeFormat = [W10k.TimeFormat]::None
                Write-W10kOption 'n' 'No.' $c
                $c = $cfg.Clone(); $c.TimeFormat = [W10k.TimeFormat]::Hour12
                Write-W10kOption '1' '12-hour format.' $c
                $c = $cfg.Clone(); $c.TimeFormat = [W10k.TimeFormat]::Hour24
                Write-W10kOption '2' '24-hour format.' $c
                $ans = Read-W10kMenu 'n12'
                if ($ans -eq 'q') { throw 'quit' }
                if ($ans -eq 'r') { throw 'restart' }
                switch ($ans) {
                    '1' { $cfg.TimeFormat = [W10k.TimeFormat]::Hour12 }
                    '2' { $cfg.TimeFormat = [W10k.TimeFormat]::Hour24 }
                    default { $cfg.TimeFormat = [W10k.TimeFormat]::None }
                }
                $script:engine.ApplyConfig($cfg)

                # 8. Finish.
                Write-W10kTitle 'Finish'
                Write-Host '  (y)  Overwrite your current w10k config.' -ForegroundColor White
                Write-Host ''
                Write-Host '  (p)  Exit and print the config you just generated.' -ForegroundColor White
                Write-Host ''
                $ans = Read-W10kMenu 'yp'
                if ($ans -eq 'q') { throw 'quit' }
                if ($ans -eq 'r') { throw 'restart' }
                $final = $cfg
                $printOnly = ($ans -eq 'p')
                $saved = $true
                break
            }
            catch {
                if ($_.Exception.Message -eq 'restart') { continue }
                throw
            }
        }
    }
    catch {
        if ($_.Exception.Message -ne 'quit') { throw }
        $saved = $false
    }
    finally {
        if ($oldEncoding) { try { [Console]::OutputEncoding = $oldEncoding } catch { } }
    }

    if ($saved -and $final) {
        if ($printOnly) {
            Clear-Host
            $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('w10k-' + [guid]::NewGuid().ToString('N') + '.json')
            $final.Save($tmp)
            Write-Host '  w10k config (not saved):' -ForegroundColor White
            Get-Content -LiteralPath $tmp | ForEach-Object { Write-Host ('  ' + $_) }
            Remove-Item -LiteralPath $tmp -Force
            $script:engine.ApplyConfig($script:config)
            Enable-W10kTransient ([bool]$script:config.TransientPrompt)
            return
        }
        $final.Save()
        $script:config = $final
        $script:engine.ApplyConfig($final)
        Enable-W10kTransient ([bool]$final.TransientPrompt)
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

function script:Write-W10kCheck {
    param(
        [string] $Name,
        [string] $Detail,
        [ValidateSet('ok', 'warn', 'bad', 'info')]
        [string] $Status
    )
    if ($Status -eq 'bad') { $script:w10kDoctorProblems++ }
    $color = switch ($Status) { 'ok' { 'Green' } 'warn' { 'Yellow' } 'bad' { 'Red' } default { 'DarkGray' } }
    $mark = switch ($Status) { 'ok' { 'ok' } 'warn' { 'warn' } 'bad' { 'FAIL' } default { '--' } }
    Write-Host ('  {0,-12}' -f $Name) -ForegroundColor DarkGray -NoNewline
    $detail = ' ' + $Detail
    # A long path must not run into the status word, so it gets its own column break.
    if ($detail.Length -gt 58) {
        Write-Host $detail -NoNewline
        Write-Host ('  ' + $mark) -ForegroundColor $color
    }
    else {
        Write-Host ($detail.PadRight(58)) -NoNewline
        Write-Host $mark -ForegroundColor $color
    }
}

# A shell started with -NoProfile never reads $PROFILE; Windows Terminal profiles often
# dot-source their own file instead. Every candidate is inspected, and the one that defines
# the active prompt is the one that has to import W10k.
function script:Get-W10kStartupFiles {
    $files = @(
        [pscustomobject]@{ Path = $PROFILE.CurrentUserAllHosts; Kind = 'profile' }
        [pscustomobject]@{ Path = $PROFILE.CurrentUserCurrentHost; Kind = 'profile' }
    )
    $script:w10kSettingsWarning = $null
    $settings = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json'
    if (Test-Path -LiteralPath $settings) {
        $json = $null
        # JSONC comments or a half-written file: keep the failure visible instead of silently
        # falling back to $PROFILE and reporting a wrong startup file as fixed.
        try { $json = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json }
        catch { $script:w10kSettingsWarning = 'could not read Windows Terminal settings.json: ' + $_.Exception.Message }
        if ($json) {
            foreach ($p in @($json.profiles.list)) {
                if (-not $p) { continue }
                $cmd = ''
                try { $cmd = [string]$p.commandline } catch { }
                if (-not $cmd) { continue }
                # A quoted path may contain spaces; an unquoted token never does.
                $pattern = '(["\x27])((?:[A-Za-z]:[\\/]|\\\\|~[\\/]|\$HOME[\\/]|\$env:USERPROFILE[\\/])[^"\x27]*\.ps1)\1|[^\s"\x27]+\.ps1'
                foreach ($match in [regex]::Matches($cmd, $pattern)) {
                    $path = if ($match.Groups[2].Success) { $match.Groups[2].Value } else { $match.Value }
                    $path = $path -replace '(?i)^~', $HOME
                    $path = $path -replace '(?i)^\$home', $HOME
                    $path = $path -replace '(?i)^\$env:userprofile', $HOME
                    $path = [Environment]::ExpandEnvironmentVariables($path)
                    $path = $path.Trim('"', "'")
                    if ($path -and -not $path.Contains('$')) {
                        $files += [pscustomobject]@{ Path = $path; Kind = 'terminal' }
                    }
                }
            }
        }
    }
    return $files | Where-Object { -not [string]::IsNullOrWhiteSpace($_.Path) } |
        Sort-Object Path, Kind -Unique
}

function script:Get-W10kStartupStatus {
    foreach ($f in (Get-W10kStartupFiles)) {
        $exists = Test-Path -LiteralPath $f.Path
        $imports = $false
        $definesPrompt = $false
        if ($exists) {
            try {
                $text = Get-Content -LiteralPath $f.Path -Raw
                $imports = [bool]($text -match 'Import-Module\s+W10k')
                $definesPrompt = [bool]($text -match '(?m)^\s*function\s+(global:)?prompt\b')
            }
            catch { }
        }
        [pscustomobject]@{
            Path = $f.Path; Kind = $f.Kind; Exists = $exists
            Imports = $imports; DefinesPrompt = $definesPrompt
        }
    }
}

function script:Add-W10kStartupImport([string] $Path) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -ItemType File -Force -Path $Path | Out-Null }
    # Appended last on purpose: the last definition of prompt wins, so W10k replaces the
    # profile's own prompt instead of being replaced by it.
    $nl = [Environment]::NewLine
    Add-Content -LiteralPath $Path -Value ($nl + '# w10k prompt' + $nl + 'Import-Module W10k -ErrorAction SilentlyContinue')
}
function script:Get-W10kTerminalFonts {
    $settings = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json'
    if (-not (Test-Path -LiteralPath $settings)) { return @() }
    $json = $null
    try { $json = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json } catch { return @() }

    $faces = @()
    $defaultFace = $null
    try { $defaultFace = $json.profiles.defaults.font.face } catch { }
    if ($defaultFace) { $faces += [pscustomobject]@{ Where = 'defaults'; Face = [string]$defaultFace } }
    foreach ($p in @($json.profiles.list)) {
        if (-not $p) { continue }
        $face = $null
        try { $face = $p.font.face } catch { }
        if ($face) { $faces += [pscustomobject]@{ Where = [string]$p.name; Face = [string]$face } }
    }
    return $faces
}

function script:Invoke-W10kDoctor {
    param([switch] $Fix)

    $module = Get-Module W10k | Select-Object -First 1
    $version = if ($module) { $module.Version } else { 'unknown' }
    $moduleBase = if ($module) { $module.ModuleBase } else { $PSScriptRoot }

    $script:w10kDoctorProblems = 0
    Write-Host ''
    Write-Host '  w10k doctor' -ForegroundColor Cyan
    Write-Host ''
    Write-W10kCheck 'module' ('W10k {0} at {1}' -f $version, $moduleBase) 'ok'

    $startups = @(Get-W10kStartupStatus)
    # The file that writes the active prompt is the one that must import W10k.
    $importTarget = $startups | Where-Object { $_.Exists -and $_.DefinesPrompt } | Select-Object -First 1
    if (-not $importTarget) { $importTarget = $startups | Where-Object { $_.Exists -and $_.Kind -eq 'terminal' } | Select-Object -First 1 }
    # Both $PROFILE scripts load in a normal shell, so a file that already imports W10k must win
    # over the path-sorted profile pick; otherwise -Fix appends a duplicate import next to it.
    if (-not $importTarget) { $importTarget = $startups | Where-Object { $_.Imports } | Select-Object -First 1 }
    if (-not $importTarget) { $importTarget = $startups | Where-Object { $_.Kind -eq 'profile' } | Select-Object -First 1 }
    $imported = [bool]($importTarget -and $importTarget.Imports)

    if ($imported) {
        Write-W10kCheck 'startup' ('imports W10k: ' + $importTarget.Path) 'ok'
    }
    elseif ($importTarget) {
        Write-W10kCheck 'startup' ('does NOT import W10k: ' + $importTarget.Path) 'bad'
        if ($importTarget.DefinesPrompt) {
            Write-Host '               It defines its own prompt; the import goes after it so W10k wins.' -ForegroundColor DarkGray
        }
        if ($importTarget.Kind -eq 'terminal') {
            Write-Host '               Windows Terminal starts this shell with -NoProfile and reads that file.' -ForegroundColor DarkGray
            Write-Host '               $PROFILE is never loaded in that shell.' -ForegroundColor DarkGray
        }
        Write-Host '               Fix with: w10k doctor -Fix' -ForegroundColor DarkGray
    }
    else {
        Write-W10kCheck 'startup' 'no PowerShell startup file resolved' 'warn'
    }
    if ($script:w10kSettingsWarning) { Write-W10kCheck 'settings' $script:w10kSettingsWarning 'warn' }

    $promptCmd = Get-Command prompt -CommandType Function -ErrorAction SilentlyContinue | Select-Object -First 1
    $promptSource = if ($promptCmd) { [string]$promptCmd.Source } else { '' }
    if ($promptSource -eq 'W10k') {
        Write-W10kCheck 'prompt' 'W10k owns the prompt function' 'ok'
    }
    elseif ($promptSource) {
        Write-W10kCheck 'prompt' ('another module owns prompt: ' + $promptSource) 'bad'
    }
    else {
        Write-W10kCheck 'prompt' 'prompt is not owned by a module (a profile function overrides it)' 'bad'
    }

    $enc = $null
    try { $enc = [Console]::OutputEncoding } catch { }
    if ($enc) {
        Write-W10kCheck 'encoding' ('output encoding: {0} ({1})' -f $enc.WebName, $enc.CodePage) 'ok'
        if ($script:engine.CanRenderGlyphs($enc)) {
            Write-W10kCheck 'glyphs' 'every prompt glyph survives the encoding' 'ok'
        }
        else {
            Write-W10kCheck 'glyphs' 'the glyphs become "?" in this console' 'bad'
        }
    }
    else {
        Write-W10kCheck 'encoding' 'could not read the console output encoding' 'warn'
    }

    $colorMode = [W10k.ColorSupport]::Detect([W10k.ColorPreference]$script:config.ColorMode)
    $colorSource = if ($env:W10K_COLOR_MODE) { 'W10K_COLOR_MODE=' + $env:W10K_COLOR_MODE }
        elseif ($script:config.ColorMode -ne [W10k.ColorPreference]::Auto) { 'config=' + $script:config.ColorMode }
        else { 'auto' }
    Write-W10kCheck 'colors' ('{0} ({1})' -f $colorMode, $colorSource) 'ok'

    # Windows Terminal silently falls back when font.face is not an installed family, which is
    # how a working Nerd Font ends up rendering every powerline glyph as '?'.
    $faces = @(Get-W10kTerminalFonts)
    if ($faces.Count -eq 0) {
        $fontDetail = if ($script:w10kSettingsWarning) { 'settings.json unreadable; font faces not checked' } else { 'no Windows Terminal settings.json found' }
        Write-W10kCheck 'font' $fontDetail 'info'
    }
    else {
        $installed = [W10k.SystemInfo.FontCatalog]::Installed()
        foreach ($f in $faces) {
            if ($installed.Count -eq 0) {
                Write-W10kCheck 'font' ('cannot read installed fonts, configured: ' + $f.Face) 'warn'
            }
            elseif ([W10k.SystemInfo.FontCatalog]::Find($f.Face, $installed).Count -gt 0) {
                Write-W10kCheck 'font' ("'{0}' ({1}) is installed" -f $f.Face, $f.Where) 'ok'
            }
            else {
                Write-W10kCheck 'font' ("'{0}' ({1}) is NOT installed; Windows falls back" -f $f.Face, $f.Where) 'bad'
            }
        }
    }

    $gitstatusd = Join-Path $moduleBase 'gitstatusd\usr\bin\gitstatusd.exe'
    if (Test-Path -LiteralPath $gitstatusd) {
        Write-W10kCheck 'gitstatusd' 'bundled binary present' 'ok'
    }
    else {
        Write-W10kCheck 'gitstatusd' 'bundled binary missing; git state will not render' 'bad'
    }

    $cfgPath = [W10k.W10kConfig]::DefaultPath()
    if (Test-Path -LiteralPath $cfgPath) { Write-W10kCheck 'config' $cfgPath 'ok' }
    else { Write-W10kCheck 'config' ($cfgPath + ' (using defaults)') 'info' }

    Write-Host ''
    if (-not $Fix) {
        if ($script:w10kDoctorProblems -gt 0) {
            Write-Host '  Run "w10k doctor -Fix" to add the profile import and set UTF-8 output.' -ForegroundColor DarkGray
        }
        Write-Host ''
        return
    }

    $fixed = $false
    if (-not $imported -and $importTarget) {
        Add-W10kStartupImport $importTarget.Path
        Write-Host ("  fixed: added Import-Module W10k to {0}" -f $importTarget.Path) -ForegroundColor Green
        $fixed = $true
    }
    if ($enc -and -not $script:engine.CanRenderGlyphs($enc)) {
        try {
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
            [Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false)
            Write-Host '  fixed: console encoding set to UTF-8 for this session' -ForegroundColor Green
            $fixed = $true
        }
        catch {
            Write-Host '  could not set UTF-8 (run in a console, not a redirected host)' -ForegroundColor Yellow
        }
    }
    if (-not $fixed) { Write-Host '  nothing to fix' -ForegroundColor DarkGray }
    Write-Host ''
}function global:w10k {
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

    if ($Command.ToLowerInvariant() -eq 'doctor') {
        if ($Help -or ($Rest -contains '-h') -or ($Rest -contains '--help')) {
            Show-W10kDoctorHelp
            return
        }
        $fix = ($Rest -contains '-Fix') -or ($Rest -contains '--fix') -or ($Rest -contains '-fix')
        Invoke-W10kDoctor -Fix:$fix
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
            'time        : {0}' -f $script:config.TimeFormat
            'glyph mode  : {0}' -f $(if ($script:config.Separator -eq [W10k.PromptSeparator]::Ascii) { 'ascii' } elseif ($script:glyphFallback) { 'ascii (fallback)' } else { 'nerd' })
            'cache dirs  : {0}' -f $script:engine.CacheCount
            'config file : {0}' -f [W10k.W10kConfig]::DefaultPath()
        }
        default { Show-W10kHelp }
    }
}

$ExecutionContext.SessionState.Module.OnRemove = {
    try { $script:engine.Dispose() } catch { }
}