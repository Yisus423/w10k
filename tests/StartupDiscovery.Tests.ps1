# Pester 5 tests (R3-2) for the startup-file discovery shared by W10k.psm1 and
# scripts/install.ps1. Fixtures use TestDrive only; nothing touches the real profile.
BeforeAll {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    . (Join-Path $repoRoot 'src/W10k.Module/StartupDiscovery.ps1')

    function New-FakeProfile([string] $Root) {
        [pscustomobject]@{
            CurrentUserAllHosts    = Join-Path $Root 'profile.ps1'
            CurrentUserCurrentHost = Join-Path $Root 'Microsoft.PowerShell_profile.ps1'
        }
    }
}

Describe 'Get-W10kStartupFiles' {
    It 'finds quoted paths with spaces, $HOME paths and unquoted .ps1 tokens in Windows Terminal command lines' {
        $root = Join-Path $TestDrive 'discover'
        New-Item -ItemType Directory -Force -Path $root | Out-Null
        $term = Join-Path $root 'John Doe\profile.ps1'
        $homeScript = Join-Path $root 'home-script.ps1'
        $plain = Join-Path $root 'plain.ps1'
        $settingsPath = Join-Path $root 'settings.json'
        $profile = New-FakeProfile $root
        $q = [char]34
        $config = @{
            profiles = @{
                list = @(
                    @{ name = 'Space'; commandline = "pwsh.exe -NoProfile -Command $q. '$term'$q" }
                    @{ name = 'Home'; commandline = 'pwsh.exe -NoProfile -File "$HOME\home-script.ps1"' }
                    @{ name = 'Plain'; commandline = "pwsh.exe -NoProfile -File $plain" }
                )
            }
        }
        $config | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $settingsPath -Encoding utf8

        $warning = $null
        $files = @(Get-W10kStartupFiles -SettingsPath $settingsPath -HomePath $root -Profile $profile -Warning ([ref]$warning))

        $warning | Should -BeNullOrEmpty
        $files.Path | Should -Contain $term
        $files.Path | Should -Contain $homeScript
        $files.Path | Should -Contain $plain
        @($files | Where-Object Kind -eq 'terminal').Count | Should -Be 3
        @($files | Where-Object Kind -eq 'profile').Count | Should -Be 2
    }

    It 'reports an unreadable settings.json and still returns the profile candidates' {
        $root = Join-Path $TestDrive 'badjson'
        New-Item -ItemType Directory -Force -Path $root | Out-Null
        $settingsPath = Join-Path $root 'settings.json'
        Set-Content -LiteralPath $settingsPath -Value '{ not valid json'
        $profile = New-FakeProfile $root
        $warning = $null

        $files = @(Get-W10kStartupFiles -SettingsPath $settingsPath -HomePath $root -Profile $profile -Warning ([ref]$warning))

        $warning | Should -Match '^could not read Windows Terminal settings\.json: .+'
        $files.Path | Should -Contain $profile.CurrentUserAllHosts
        $files.Path | Should -Contain $profile.CurrentUserCurrentHost
        @($files | Where-Object Kind -eq 'profile').Count | Should -Be 2
        @($files | Where-Object Kind -eq 'terminal').Count | Should -Be 0
    }
}

Describe 'Get-W10kStartupStatus and Select-W10kStartupImport' {
    It 'detects prompt definitions, W10k imports and missing files' {
        $root = Join-Path $TestDrive 'status'
        New-Item -ItemType Directory -Force -Path $root | Out-Null
        $promptFile = Join-Path $root 'prompt.ps1'
        $importFile = Join-Path $root 'import.ps1'
        $missing = Join-Path $root 'missing.ps1'
        Set-Content -LiteralPath $promptFile -Value "function global:prompt { 'x' }"
        Set-Content -LiteralPath $importFile -Value 'Import-Module W10k -ErrorAction SilentlyContinue'

        $statuses = @(Get-W10kStartupStatus -Files @(
            [pscustomobject]@{ Path = $promptFile; Kind = 'profile' }
            [pscustomobject]@{ Path = $importFile; Kind = 'terminal' }
            [pscustomobject]@{ Path = $missing; Kind = 'profile' }
        ))

        $p = $statuses | Where-Object Path -eq $promptFile
        $p.Exists | Should -BeTrue
        $p.DefinesPrompt | Should -BeTrue
        $p.Imports | Should -BeFalse
        $i = $statuses | Where-Object Path -eq $importFile
        $i.Exists | Should -BeTrue
        $i.Imports | Should -BeTrue
        $i.DefinesPrompt | Should -BeFalse
        $m = $statuses | Where-Object Path -eq $missing
        $m.Exists | Should -BeFalse
    }

    It 'prefers the prompt file, then a terminal file, then a profile that already imports W10k (R3-1)' {
        $root = Join-Path $TestDrive 'select'
        New-Item -ItemType Directory -Force -Path $root | Out-Null
        $profileDir = Join-Path $root 'profiles'
        New-Item -ItemType Directory -Force -Path $profileDir | Out-Null
        $allHosts = Join-Path $profileDir 'profile.ps1'
        $currentHost = Join-Path $profileDir 'Microsoft.PowerShell_profile.ps1'
        $termFile = Join-Path $root 'terminal.ps1'
        $promptFile = Join-Path $root 'prompt.ps1'
        # Both profile scripts load in a normal shell; only profile.ps1 imports W10k.
        Set-Content -LiteralPath $allHosts -Value 'Import-Module W10k'
        Set-Content -LiteralPath $currentHost -Value 'Write-Host no import here'
        Set-Content -LiteralPath $termFile -Value 'Write-Host terminal'
        Set-Content -LiteralPath $promptFile -Value "function prompt { 'mine' }"
        $profile = [pscustomobject]@{ CurrentUserAllHosts = $allHosts; CurrentUserCurrentHost = $currentHost }

        $files = @(Get-W10kStartupFiles -SettingsPath (Join-Path $root 'no-settings.json') -HomePath $root -Profile $profile)
        $statuses = @(Get-W10kStartupStatus -Files $files)
        (Select-W10kStartupImport -Startups $statuses).Path | Should -Be $allHosts

        $withTerminal = $statuses + [pscustomobject]@{
            Path = $termFile; Kind = 'terminal'; Exists = $true; Imports = $false; DefinesPrompt = $false
        }
        (Select-W10kStartupImport -Startups $withTerminal).Path | Should -Be $termFile

        $withPrompt = $withTerminal + [pscustomobject]@{
            Path = $promptFile; Kind = 'profile'; Exists = $true; Imports = $false; DefinesPrompt = $true
        }
        (Select-W10kStartupImport -Startups $withPrompt).Path | Should -Be $promptFile
    }
}

Describe 'Add-W10kStartupImport' {
    It 'creates a missing file and appends the import after an existing prompt definition' {
        $file = Join-Path $TestDrive 'nested\profile.ps1'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file) | Out-Null
        Set-Content -LiteralPath $file -Value "function prompt { 'old' }"

        Add-W10kStartupImport $file

        $text = Get-Content -LiteralPath $file -Raw
        $text | Should -Match 'function prompt'
        $text | Should -Match 'Import-Module W10k -ErrorAction SilentlyContinue'
        $text.IndexOf('function prompt') | Should -BeLessThan $text.IndexOf('Import-Module W10k')
        $errors = $null
        [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$null, [ref]$errors) | Out-Null
        $errors.Count | Should -Be 0

        $fresh = Join-Path $TestDrive 'new\sub\profile.ps1'
        Add-W10kStartupImport $fresh
        Test-Path -LiteralPath $fresh | Should -BeTrue
        (Get-Content -LiteralPath $fresh -Raw) | Should -Match 'Import-Module W10k'
    }
}

Describe 'w10k doctor startup discovery' {
    BeforeAll {
        $repoRoot = Split-Path -Parent $PSScriptRoot
        $moduleOut = Join-Path $TestDrive 'mod'
        & (Join-Path $repoRoot 'scripts/build-module.ps1') -OutDir $moduleOut | Out-Host
    }

    It 'reports the Windows Terminal startup script discovered from settings.json' {
        $root = Join-Path $TestDrive 'doctor'
        New-Item -ItemType Directory -Force -Path $root | Out-Null
        $term = Join-Path $root 'John Doe\profile.ps1'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $term) | Out-Null
        Set-Content -LiteralPath $term -Value ("function prompt { 'custom' }" + [Environment]::NewLine + 'Import-Module W10k -ErrorAction SilentlyContinue')
        $local = Join-Path $root 'localappdata'
        $settingsDir = Join-Path $local 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState'
        New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
        $q = [char]34
        $config = @{ profiles = @{ list = @(@{ name = 'Term'; commandline = "pwsh.exe -NoProfile -Command $q. '$term'$q" }) } }
        $config | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $settingsDir 'settings.json') -Encoding utf8

        # Run doctor in a child shell so the built W10k.Core.dll is not loaded into the Pester
        # process and TestDrive can be removed when the run ends.
        $script = Join-Path $root 'doctor.ps1'
        $lines = @(
            ('$env:LOCALAPPDATA = "' + $local + '"')
            ('$env:W10K_CACHE_PATH = "' + (Join-Path $root 'cache.json') + '"')
            '$env:W10K_LEFT_ITEMS = "dir status"'
            ('Import-Module "' + (Join-Path $moduleOut 'W10k.psd1') + '" -Force')
            '& w10k doctor *>&1 | Out-String'
        )
        Set-Content -LiteralPath $script -Value ($lines -join [Environment]::NewLine) -Encoding utf8

        $output = (& pwsh -NoProfile -NoLogo -File $script 2>&1 | Out-String)
        $LASTEXITCODE | Should -Be 0
        $output | Should -Match ([regex]::Escape($term))
        $output | Should -Match 'startup\s+imports W10k'
    }
}
