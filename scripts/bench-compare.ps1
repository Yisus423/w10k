#Requires -Version 7.4
<#
.SYNOPSIS
    S10: compares warm git acquisition and prompt render against `git status`
    and, when installed, Oh My Posh / Starship.
.EXAMPLE
    ./scripts/bench-compare.ps1 -Repo . -Runs 20
#>
[CmdletBinding()]
param(
    [string] $Repo = (Get-Location).Path,
    [int] $Runs = 20,
    [string] $ModuleDir = (Join-Path (Split-Path -Parent $PSScriptRoot) 'out\W10k')
)
$ErrorActionPreference = 'Stop'

function Format-Result([string] $Name, [double] $Ms) { '{0,-30} {1,9:N2} ms' -f $Name, $Ms }

function Measure-Average([scriptblock] $Block, [int] $Count) {
    & $Block | Out-Null   # warm-up
    $samples = 1..$Count | ForEach-Object {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        & $Block | Out-Null
        $sw.Stop()
        $sw.Elapsed.TotalMilliseconds
    }
    ($samples | Measure-Object -Average).Average
}

function Try-Tool([string] $Name, [string] $Exe, [scriptblock] $Block) {
    if (-not (Get-Command $Exe -ErrorAction SilentlyContinue)) {
        '{0,-30} {1}' -f $Name, '(not installed)' | Write-Host -ForegroundColor DarkGray
        return
    }
    try { Format-Result $Name (Measure-Average $Block $Runs) }
    catch { '{0,-30} {1}' -f $Name, "(failed: $($_.Exception.Message))" | Write-Host -ForegroundColor DarkGray }
}

"repo : $Repo"
"runs : $Runs"
''

Format-Result 'git status --porcelain=v2' (Measure-Average { & git -C $Repo status --porcelain=v2 | Out-Null } $Runs)

$dll = Join-Path $ModuleDir 'W10k.Core.dll'
$exe = Join-Path $ModuleDir 'gitstatusd\usr\bin\gitstatusd.exe'
if (-not (Test-Path $dll)) { throw "Build the module first: $dll" }
try { Add-Type -Path $dll } catch { if ($_.Exception.Message -notmatch 'already') { throw } }

$client = [W10k.Git.GitStatusClient]::Start($exe)
try {
    $client.HandshakeAsync().GetAwaiter().GetResult() | Out-Null
    $client.GetStatusAsync($Repo).GetAwaiter().GetResult() | Out-Null
    Start-Sleep -Milliseconds 200
    Format-Result 'w10k gitstatusd (warm)' (Measure-Average { $client.GetStatusAsync($Repo).GetAwaiter().GetResult() | Out-Null } $Runs)
}
finally {
    $client.DisposeAsync().AsTask().GetAwaiter().GetResult() | Out-Null
}

$engine = [W10k.Engine]::new($ModuleDir)
try { Format-Result 'w10k RenderPreview' (Measure-Average { $engine.RenderPreview() } 200) }
finally { $engine.Dispose() }

Try-Tool 'oh-my-posh print primary' 'oh-my-posh' { & oh-my-posh print primary --shell pwsh --cwd $Repo }
Try-Tool 'starship prompt'          'starship'   { & starship prompt --path $Repo }