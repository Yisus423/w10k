@{
    RootModule        = 'W10k.psm1'
    ModuleVersion     = '0.3.10'
    GUID              = 'f3f6b0f2-6c1b-4a41-9a2e-4b0e7a1d9c11'
    Author            = 'w10k'
    Description       = 'Fast, native prompt for PowerShell 7.4+: in-memory C# render plus async gitstatusd status, one line by default, presets and a configure TUI.'
    PowerShellVersion = '7.4'
    FunctionsToExport = @('w10k')
    CmdletsToExport   = @()
    VariablesToExport = @()
    AliasesToExport   = @()
    PrivateData       = @{ PSData = @{ Tags = @('prompt', 'git', 'performance', 'p10k', 'gitstatus', 'terminal', 'prompt-theme') } }
}