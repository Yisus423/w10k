# Pester 5 tests (R3-2) for scripts/install.ps1 helpers, lock handling and side-by-side
# versioning. Fixtures are synthetic, isolated under TestDrive, and run the real installer
# in a child pwsh with a fake PROFILE and LOCALAPPDATA so nothing touches the machine.
BeforeAll {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $installScript = Join-Path $repoRoot 'scripts/install.ps1'
    . (Join-Path $repoRoot 'scripts/install-helpers.ps1')
    . (Join-Path $repoRoot 'src/W10k.Module/StartupDiscovery.ps1')

    function New-W10kModuleFixture {
        param(
            [string] $Path,
            [string] $Version = '0.4.0',
            [string] $Tag = 'fixture-1'
        )
        New-Item -ItemType Directory -Force -Path (Join-Path $Path 'gitstatusd\usr\bin') | Out-Null
        $manifest = @"
@{
    RootModule        = 'W10k.psm1'
    ModuleVersion     = '$Version'
    GUID              = 'f3f6b0f2-6c1b-4a41-9a2e-4b0e7a1d9c11'
    Author            = 'w10k'
    Description       = 'installer test fixture'
    PowerShellVersion = '7.4'
    FunctionsToExport = @('w10k')
    CmdletsToExport   = @()
    VariablesToExport = @()
    AliasesToExport   = @()
}
"@
        Set-Content -LiteralPath (Join-Path $Path 'W10k.psd1') -Value $manifest -Encoding utf8
        $module = @"
function w10k { '$Tag' }
Export-ModuleMember -Function w10k
"@
        Set-Content -LiteralPath (Join-Path $Path 'W10k.psm1') -Value $module -Encoding utf8
        [System.IO.File]::WriteAllText((Join-Path $Path 'W10k.Core.dll'), "fixture-core-$Tag")
        [System.IO.File]::WriteAllText((Join-Path $Path 'gitstatusd\usr\bin\gitstatusd.exe'), "fixture-daemon-$Tag")
    }

    function Quote-W10kArg([string] $Value) {
        "'" + ($Value -replace "'", "''") + "'"
    }

    function Get-TreeSnapshot([string] $Path) {
        $hashes = Get-W10kTreeHashes $Path
        ($hashes.Keys | Sort-Object | ForEach-Object { '{0}={1}' -f $_, $hashes[$_] }) -join [Environment]::NewLine
    }

    function Invoke-W10kInstaller {
        param(
            [string] $Root,
            [string] $ModuleSource,
            [string] $Destination,
            [switch] $NoProfileImport,
            [switch] $Force
        )
        $run = Join-Path $Root 'run'
        New-Item -ItemType Directory -Force -Path $run | Out-Null
        $allProfile = Join-Path $run 'all.ps1'
        $hostProfile = Join-Path $run 'host.ps1'
        $parts = @(
            ('-ModuleSource ' + (Quote-W10kArg $ModuleSource))
            ('-Destination ' + (Quote-W10kArg $Destination))
        )
        if ($NoProfileImport) { $parts += '-NoProfileImport' }
        if ($Force) { $parts += '-Force' }
        $template = @'
$global:PROFILE = [pscustomobject]@{ CurrentUserAllHosts = '__ALL__'; CurrentUserCurrentHost = '__HOST__' }
$ErrorActionPreference = 'Stop'
& '__INSTALL__' __ARGS__
if ($null -eq $LASTEXITCODE) { exit 0 } else { exit $LASTEXITCODE }
'@
        $text = $template.Replace('__ALL__', (Quote-W10kArg $allProfile).Trim("'")).
            Replace('__HOST__', (Quote-W10kArg $hostProfile).Trim("'")).
            Replace('__INSTALL__', ($installScript -replace "'", "''")).
            Replace('__ARGS__', ($parts -join ' '))
        $wrapper = Join-Path $run 'install-wrapper.ps1'
        Set-Content -LiteralPath $wrapper -Value $text -Encoding utf8
        $localAppData = Join-Path $Root 'localappdata'
        New-Item -ItemType Directory -Force -Path $localAppData | Out-Null
        $savedLocal = $env:LOCALAPPDATA
        try {
            $env:LOCALAPPDATA = $localAppData
            $output = (& pwsh -NoProfile -NoLogo -File $wrapper 2>&1 | Out-String)
            $code = $LASTEXITCODE
        }
        finally {
            $env:LOCALAPPDATA = $savedLocal
        }
        [pscustomobject]@{ ExitCode = $code; Output = $output; AllProfile = $allProfile; HostProfile = $hostProfile }
    }

    function Invoke-FreshShell {
        param([string] $Destination, [string] $Root)
        $run = Join-Path $Root 'run'
        New-Item -ItemType Directory -Force -Path $run | Out-Null
        $template = @'
$env:PSModulePath = '__DEST__;' + $env:PSModulePath
Import-Module W10k -Force
$m = Get-Module W10k | Select-Object -First 1
"version=$($m.Version)"
"base=$($m.ModuleBase)"
w10k
'@
        $text = $template.Replace('__DEST__', ($Destination -replace "'", "''"))
        $script = Join-Path $run ('fresh-' + [guid]::NewGuid().ToString('N') + '.ps1')
        Set-Content -LiteralPath $script -Value $text -Encoding utf8
        $output = (& pwsh -NoProfile -NoLogo -File $script 2>&1 | Out-String)
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }
}

Describe 'installer helpers' {
    It 'detects a file held open by another process and releases cleanly' {
        $file = Join-Path $TestDrive 'W10k.Core.dll'
        Set-Content -LiteralPath $file -Value 'x'
        Test-W10kFileLocked $file | Should -BeFalse
        Test-W10kFileLocked (Join-Path $TestDrive 'missing.dll') | Should -BeFalse

        $lock = [System.IO.File]::Open($file, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            Test-W10kFileLocked $file | Should -BeTrue
        }
        finally { $lock.Dispose() }
        Test-W10kFileLocked $file | Should -BeFalse
    }

    It 'compares module trees ignoring ModuleVersion but detecting any other change' {
        $left = Join-Path $TestDrive 'left'
        $right = Join-Path $TestDrive 'right'
        New-W10kModuleFixture -Path $left -Version '0.4.0' -Tag 'same'
        New-W10kModuleFixture -Path $right -Version '0.4.1' -Tag 'same'

        Test-W10kSameTree $left $right | Should -BeTrue
        Set-Content -LiteralPath (Join-Path $right 'W10k.psm1') -Value 'changed'
        Test-W10kSameTree $left $right | Should -BeFalse
    }

    It 'rewrites ModuleVersion and preserves a UTF-8 BOM' {
        $path = Join-Path $TestDrive 'W10k.psd1'
        $nl = [Environment]::NewLine
        $content = "@{$nl    ModuleVersion = '0.1.0'$nl}$nl"
        [System.IO.File]::WriteAllText($path, $content, [System.Text.UTF8Encoding]::new($true))

        Set-W10kManifestVersion -Path $path -Version '0.1.1'

        $bytes = [System.IO.File]::ReadAllBytes($path)
        $bytes[0] | Should -Be 0xEF
        $bytes[1] | Should -Be 0xBB
        $bytes[2] | Should -Be 0xBF
        [System.IO.File]::ReadAllText($path) | Should -Match "ModuleVersion = '0\.1\.1'"
    }

    It 'bumps the patch version past every existing directory' {
        $parent = Join-Path $TestDrive 'versions'
        New-Item -ItemType Directory -Force -Path (Join-Path $parent '0.4.0'), (Join-Path $parent '0.4.1') | Out-Null
        Get-W10kNextVersion -Parent $parent -Version '0.4.0' | Should -Be '0.4.2'
        Get-W10kNextVersion -Parent $parent -Version '1.2.9' | Should -Be '1.2.10'
    }
}

Describe 'install.ps1' {
    It 'installs from scratch, validates the manifest, and replaces the highest version in place when unlocked' {
        $root = Join-Path $TestDrive 'fresh'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-1'

        $first = Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport
        $first.ExitCode | Should -Be 0
        $first.Output | Should -Match 'copied to'
        $manifest = Join-Path $dest 'W10k\0.4.0\W10k.psd1'
        Test-Path -LiteralPath $manifest | Should -BeTrue
        (Import-PowerShellDataFile $manifest).ModuleVersion | Should -Be '0.4.0'
        $shell1 = Invoke-FreshShell -Destination $dest -Root $root
        $shell1.ExitCode | Should -Be 0
        $shell1.Output | Should -Match 'fixture-1'

        $src2 = Join-Path $root 'src2'
        New-W10kModuleFixture -Path $src2 -Version '0.4.0' -Tag 'fixture-2'
        $second = Invoke-W10kInstaller -Root $root -ModuleSource $src2 -Destination $dest -NoProfileImport -Force
        $second.ExitCode | Should -Be 0
        $second.Output | Should -Match 'copied to'
        @(Get-ChildItem -Directory -LiteralPath (Join-Path $dest 'W10k')).Count | Should -Be 1
        $shell2 = Invoke-FreshShell -Destination $dest -Root $root
        $shell2.Output | Should -Match 'fixture-2'
        $shell2.Output | Should -Match 'version=0\.4\.0'
    }

    It 'installs side by side as the next patch when the installed DLL is locked' {
        $root = Join-Path $TestDrive 'locked'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-1'
        (Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport).ExitCode | Should -Be 0
        $oldDir = Join-Path $dest 'W10k\0.4.0'
        $oldSnapshot = Get-TreeSnapshot $oldDir

        $src2 = Join-Path $root 'src2'
        New-W10kModuleFixture -Path $src2 -Version '0.4.0' -Tag 'fixture-2'
        $lock = [System.IO.File]::Open((Join-Path $oldDir 'W10k.Core.dll'), [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $result = Invoke-W10kInstaller -Root $root -ModuleSource $src2 -Destination $dest -NoProfileImport -Force
            $result.ExitCode | Should -Be 0
            $result.Output | Should -Match 'in use'
            $result.Output | Should -Match 'side by side as 0\.4\.1'
            (Get-TreeSnapshot $oldDir) | Should -Be $oldSnapshot
            $newDir = Join-Path $dest 'W10k\0.4.1'
            (Import-PowerShellDataFile (Join-Path $newDir 'W10k.psd1')).ModuleVersion | Should -Be '0.4.1'
            Test-W10kSameTree $src2 $newDir | Should -BeTrue
            $shell = Invoke-FreshShell -Destination $dest -Root $root
            $shell.Output | Should -Match 'version=0\.4\.1'
            $shell.Output | Should -Match 'fixture-2'
            ($shell.Output | Select-String -SimpleMatch (Join-Path $dest 'W10k\0.4.1')).Count | Should -BeGreaterThan 0
        }
        finally { $lock.Dispose() }
    }

    It 'reports already up to date for the same build even while the installed DLL is locked' {
        $root = Join-Path $TestDrive 'uptodate'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-1'
        (Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport).ExitCode | Should -Be 0
        $installed = Join-Path $dest 'W10k\0.4.0'
        $lock = [System.IO.File]::Open((Join-Path $installed 'W10k.Core.dll'), [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $result = Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport
            $result.ExitCode | Should -Be 0
            $result.Output | Should -Match 'already up to date at'
            $result.Output | Should -Not -Match 'side by side'
            @(Get-ChildItem -Directory -LiteralPath (Join-Path $dest 'W10k')).Count | Should -Be 1
        }
        finally { $lock.Dispose() }
    }

    It 'replaces the highest installed directory and rewrites its manifest when the build version is lower' {
        $root = Join-Path $TestDrive 'lower'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-new'
        $installed = Join-Path $dest 'W10k\0.4.5'
        New-W10kModuleFixture -Path $installed -Version '0.4.5' -Tag 'fixture-old'

        $result = Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport -Force
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Installing W10k 0\.4\.5'
        (Import-PowerShellDataFile (Join-Path $installed 'W10k.psd1')).ModuleVersion | Should -Be '0.4.5'
        Test-W10kSameTree $src $installed | Should -BeTrue
        @(Get-ChildItem -Directory -LiteralPath (Join-Path $dest 'W10k')).Count | Should -Be 1
        $shell = Invoke-FreshShell -Destination $dest -Root $root
        $shell.Output | Should -Match 'version=0\.4\.5'
        $shell.Output | Should -Match 'fixture-new'
    }

    It 'never shadows a higher installed version: a locked older build goes to the next patch after it' {
        $root = Join-Path $TestDrive 'higher'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-new'
        $installed = Join-Path $dest 'W10k\0.4.5'
        New-W10kModuleFixture -Path $installed -Version '0.4.5' -Tag 'fixture-old'
        $oldSnapshot = Get-TreeSnapshot $installed
        $lock = [System.IO.File]::Open((Join-Path $installed 'W10k.Core.dll'), [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $result = Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport -Force
            $result.ExitCode | Should -Be 0
            $result.Output | Should -Match 'side by side as 0\.4\.6'
            (Get-TreeSnapshot $installed) | Should -Be $oldSnapshot
            $newDir = Join-Path $dest 'W10k\0.4.6'
            (Import-PowerShellDataFile (Join-Path $newDir 'W10k.psd1')).ModuleVersion | Should -Be '0.4.6'
            Test-W10kSameTree $src $newDir | Should -BeTrue
            $shell = Invoke-FreshShell -Destination $dest -Root $root
            $shell.Output | Should -Match 'version=0\.4\.6'
            $shell.Output | Should -Match 'fixture-new'
        }
        finally { $lock.Dispose() }
    }

    It 'discovers the Windows Terminal startup script and leaves it untouched with -NoProfileImport' {
        $root = Join-Path $TestDrive 'startup'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-1'
        $term = Join-Path $root 'John Doe\profile.ps1'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $term) | Out-Null
        $termText = "function prompt { 'custom' }"
        Set-Content -LiteralPath $term -Value $termText -NoNewline
        $settingsDir = Join-Path $root 'localappdata\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState'
        New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
        $q = [char]34
        $config = @{ profiles = @{ list = @(@{ name = 'Term'; commandline = "pwsh.exe -NoProfile -Command $q. '$term'$q" }) } }
        $config | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $settingsDir 'settings.json') -Encoding utf8

        $result = Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match ([regex]::Escape("Target would be: $term"))
        (Get-Content -LiteralPath $term -Raw) | Should -Be $termText
        Test-Path -LiteralPath $result.AllProfile | Should -BeFalse
        Test-Path -LiteralPath $result.HostProfile | Should -BeFalse
    }

    It 'warns with the baseline fallback detail when Windows Terminal settings.json is corrupt' {
        $root = Join-Path $TestDrive 'badsettings'
        $src = Join-Path $root 'src'
        $dest = Join-Path $root 'modules'
        New-W10kModuleFixture -Path $src -Version '0.4.0' -Tag 'fixture-1'
        $settingsDir = Join-Path $root 'localappdata\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState'
        New-Item -ItemType Directory -Force -Path $settingsDir | Out-Null
        Set-Content -LiteralPath (Join-Path $settingsDir 'settings.json') -Value '{ not valid json'
        $result = Invoke-W10kInstaller -Root $root -ModuleSource $src -Destination $dest -NoProfileImport
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'could not read Windows Terminal settings\.json \(.+\); startup discovery used \$PROFILE only'
    }

    It 'prints usage for -Help and -h and exits zero' {
        foreach ($flag in @('-Help', '-h')) {
            $output = (& pwsh -NoProfile -NoLogo -File $installScript $flag 2>&1 | Out-String)
            $LASTEXITCODE | Should -Be 0
            $output | Should -Match 'install\.ps1 - install W10k'
            $output | Should -Match '-Destination'
            $output | Should -Match 'side by side'
        }
    }
}
