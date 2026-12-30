@{
    RootModule = 'OverComplete.psm1'
    ModuleVersion = '0.2.0'
    GUID = '8e246c70-3b67-4c1f-9f0d-2fd9bc95fb34'
    Author = 'Moaid Hathot'
    Copyright = 'Copyright (c) 2026 Moaid Hathot'
    Description = 'Contextual terminal completion, live project values and an interactive, themed PSReadLine menu.'
    PowerShellVersion = '7.4'
    CompatiblePSEditions = @('Core')
    RequiredAssemblies = @('lib/StbImageSharp.dll','lib/OverComplete.dll')
    FunctionsToExport = @('Enable-OverComplete','Disable-OverComplete','Get-OverCompleteStatus',
        'Get-OverCompletion','New-OverCompleteSpec','Import-OverCompleteSpec','Get-OverCompleteTool','Update-OverCompleteCatalog',
        'Get-OverCompleteTheme','Set-OverCompleteTheme','Show-OverCompleteTheme','Import-OverCompleteTheme')
    CmdletsToExport = @()
    VariablesToExport = @()
    AliasesToExport = @()
    PrivateData = @{ PSData = @{
        Tags = @('PSReadLine','Predictor','Completion','Terminal')
        ProjectUri = 'https://github.com/MoaidHathot/OverComplete'
        LicenseUri = 'https://github.com/MoaidHathot/OverComplete/blob/main/LICENSE'
    }}
}
