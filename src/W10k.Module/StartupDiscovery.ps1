# Startup-file discovery shared by W10k.psm1 (w10k doctor) and scripts/install.ps1.
# Kept dependency-free: the module ships this file next to W10k.psm1 and the installer
# dot-sources the same source, so both inspect the same candidates and pick the same one.

function Get-W10kStartupFiles {
    param(
        [string] $SettingsPath = (Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json'),
        [string] $HomePath = $HOME,
        [object] $Profile = $PROFILE,
        [ref] $Warning,
        [string] $WarningFormat = 'could not read Windows Terminal settings.json: {0}'
    )

    $files = @(
        [pscustomobject]@{ Path = [string]$Profile.CurrentUserAllHosts; Kind = 'profile' }
        [pscustomobject]@{ Path = [string]$Profile.CurrentUserCurrentHost; Kind = 'profile' }
    )
    if ($Warning) { $Warning.Value = $null }
    $settings = $SettingsPath
    if ($settings -and (Test-Path -LiteralPath $settings)) {
        $json = $null
        # JSONC comments or a half-written file: keep the failure visible instead of silently
        # falling back to $PROFILE and reporting a wrong startup file as fixed.
        try { $json = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json }
        catch {
            $message = $WarningFormat -f $_.Exception.Message
            if ($Warning) { $Warning.Value = $message } else { Write-Warning $message }
        }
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
                    foreach ($prefix in '~', '$HOME', '$env:USERPROFILE') {
                        if ($path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                            $path = $HomePath + $path.Substring($prefix.Length)
                            break
                        }
                    }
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

function Get-W10kStartupStatus {
    param([object[]] $Files)
    foreach ($f in @($Files)) {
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

# The file that writes the active prompt is the one that must import W10k; a Windows Terminal
# profile that runs -NoProfile reads its own script, and if both $PROFILE scripts exist a file
# that already imports W10k must win over the path-sorted pick so nothing appends a duplicate.
function Select-W10kStartupImport {
    param([object[]] $Startups)
    $importTarget = $Startups | Where-Object { $_.Exists -and $_.DefinesPrompt } | Select-Object -First 1
    if (-not $importTarget) { $importTarget = $Startups | Where-Object { $_.Exists -and $_.Kind -eq 'terminal' } | Select-Object -First 1 }
    if (-not $importTarget) { $importTarget = $Startups | Where-Object { $_.Imports } | Select-Object -First 1 }
    if (-not $importTarget) { $importTarget = $Startups | Where-Object { $_.Kind -eq 'profile' } | Select-Object -First 1 }
    return $importTarget
}

function Add-W10kStartupImport {
    param([string] $Path)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -ItemType File -Force -Path $Path | Out-Null }
    # Appended last on purpose: the last definition of prompt wins, so W10k replaces the
    # profile's own prompt instead of being replaced by it.
    $nl = [Environment]::NewLine
    Add-Content -LiteralPath $Path -Value ($nl + '# w10k prompt' + $nl + 'Import-Module W10k -ErrorAction SilentlyContinue')
}
