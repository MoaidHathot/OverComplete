@{
    RootModule = 'OverComplete.psm1'
    ModuleVersion = '1.0.0'
    GUID = '8e246c70-3b67-4c1f-9f0d-2fd9bc95fb34'
    Author = 'Moaid Hathot'
    Copyright = 'Copyright (c) 2026 Moaid Hathot'
    Description = 'Contextual terminal completion, live project values and an interactive, themed PSReadLine menu.'
    PowerShellVersion = '7.4'
    CompatiblePSEditions = @('Core')
    RequiredAssemblies = @('lib/StbImageSharp.dll','lib/OverComplete.dll')
    FunctionsToExport = @('Enable-OverComplete','Disable-OverComplete','Get-OverCompleteStatus',
        'Get-OverCompletion','New-OverCompleteSpec','Import-OverCompleteSpec','Get-OverCompleteTool','Update-OverCompleteCatalog',
        'Get-OverCompleteTheme','Set-OverCompleteTheme','Show-OverCompleteTheme','Import-OverCompleteTheme','Export-OverCompleteTheme',
        'Initialize-OverComplete','Find-OverCompleteTool','Update-OverCompleteSpec','Get-OverCompleteOption','Set-OverCompleteOption',
        'Register-OverCompleteProvider','Unregister-OverCompleteProvider','Grant-OverCompleteProject','Revoke-OverCompleteProject')
    CmdletsToExport = @()
    VariablesToExport = @()
    AliasesToExport = @()
    PrivateData = @{ PSData = @{
        Prerelease = 'preview1'
        ReleaseNotes = 'Interactive discovery and updates, aliases, project definitions, provider SDK, and an optional native OverShell popup.'
        Tags = @('PSReadLine','Predictor','Completion','Terminal')
        ProjectUri = 'https://github.com/MoaidHathot/OverComplete'
        LicenseUri = 'https://github.com/MoaidHathot/OverComplete/blob/main/LICENSE'
    }}
}
