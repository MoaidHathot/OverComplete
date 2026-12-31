$script:Providers = [OverComplete.ProviderRegistry]::new()

function Register-OverCompleteProvider {
    [CmdletBinding()]
    param([Parameter(Mandatory,Position=0)][string]$Command,
        [Parameter(Mandatory,Position=1)]$Provider, [switch]$Force)
    $script:Providers.Register($Command, $Provider, $Force.IsPresent)
}

function Unregister-OverCompleteProvider {
    [CmdletBinding()]
    param([Parameter(Mandatory,Position=0)][string]$Command)
    [void]$script:Providers.Remove($Command)
}

function Get-ProjectSnapshot([string]$Path) {
    $resolved = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    $root = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($resolved))
    $key = if ($IsWindows) { $root.ToLowerInvariant() } else { $root }
    $id = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($key)))
    return $root,(Join-Path $script:Root "projects/$id.json")
}

function Grant-OverCompleteProject {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Position=0)][string]$Path = '.')
    $ErrorActionPreference = 'Stop'
    $root,$snapshot = Get-ProjectSnapshot $Path
    $folder = Join-Path $root '.overcomplete/specs'
    $files = @(Get-ChildItem -LiteralPath $folder -File -Filter '*.json' | Sort-Object Name)
    if (!$files.Count) { throw "No definitions in $folder" }
    if (($files | Measure-Object -Property Length -Sum).Sum -gt 4MB) { throw 'Project definitions exceed 4 MiB.' }
    $specs = foreach ($file in $files) {
        if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Expected a regular file: $file" }
        [void][OverComplete.Catalog]::Validate($file.FullName)
        [IO.File]::ReadAllText($file.FullName)
    }
    if ($PSCmdlet.ShouldProcess($root, "Trust a snapshot of $($files.Name -join ', ')") ) {
        Write-OverCompleteJson $snapshot @{ Root=$root; Specs=@($specs) }
        Update-OverCompleteCatalog
    }
}

function Revoke-OverCompleteProject {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Position=0)][string]$Path = '.')
    $root,$snapshot = Get-ProjectSnapshot $Path
    if ($PSCmdlet.ShouldProcess($root,'Revoke project definitions')) {
        [IO.File]::Delete($snapshot)
        Update-OverCompleteCatalog
    }
}
