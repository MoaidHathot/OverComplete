#requires -Version 7.4
# Exercise both distributions in fresh processes (Windows locks loaded assemblies).
[CmdletBinding()]
param([string]$Path = (Join-Path $PSScriptRoot '../artifacts/release'))
$ErrorActionPreference = 'Stop'
$folder = [IO.Directory]::CreateTempSubdirectory('oc-distribution-')
$envBefore = $env:OVERCOMPLETE_HOME
try {
    $stage = (Resolve-Path -LiteralPath $Path).Path
    $env:OVERCOMPLETE_HOME = $folder.FullName
    $manifest = Import-PowerShellDataFile "$PSScriptRoot/../module/OverComplete.psd1"
    $version = $manifest.ModuleVersion
    if ($manifest.PrivateData.PSData.Prerelease) { $version += '-' + $manifest.PrivateData.PSData.Prerelease }
    $checksums = Get-Content -LiteralPath "$stage/SHA256SUMS.txt"
    foreach ($record in $checksums) {
        if ($record -notmatch '^([0-9a-f]{64})  (OverComplete[\w.-]+)$') { throw 'Invalid checksum record' }
        if ((Get-FileHash -LiteralPath (Join-Path $stage $Matches[2])).Hash -ne $Matches[1]) { throw "Checksum mismatch: $record" }
    }
    $archive = "$stage/OverComplete-$version.zip"
    $pkg = "$stage/OverComplete.$version.nupkg"
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, "$folder/zip")
    [IO.Compression.ZipFile]::ExtractToDirectory($pkg, "$folder/gallery")
    foreach ($sub in 'zip/OverComplete','gallery') {
        $target = Join-Path $folder $sub
        foreach ($file in 'lib/OverComplete.dll','lib/StbImageSharp.dll','OverComplete.psm1','Options.ps1','Setup.ps1','Providers.ps1','figxit-index.json','specs/make.json') {
            if ((Get-FileHash -LiteralPath "$target/$file").Hash -ne (Get-FileHash -LiteralPath "$folder/zip/OverComplete/$file").Hash) { throw "Packaging difference: $file" }
        }
        $env:OC_TEST_MODULE = "$target/OverComplete.psd1"
        pwsh -NoProfile -NonInteractive -Command '
            $ErrorActionPreference = "Stop"
            $null = Test-ModuleManifest $env:OC_TEST_MODULE
            Import-Module $env:OC_TEST_MODULE
            if ((Get-OverCompletion "dnx OverShell -- --up")[0].InsertText -ne "--upgrade") { throw "DNX failed" }
            if ((Get-OverCompleteStatus).IndexedSpecs -lt 500 -or @(Get-OverCompleteTheme).Count -ne 24) { throw "Incomplete package" }
            if (!(Get-Command Initialize-OverComplete)) { throw "Missing command" }
        '
        if ($LASTEXITCODE) { throw "Failed to load $sub" }
        Write-Host "PASS: $sub"
    }
    $extension = "$stage/OverComplete.OverShell-$version.zip"
    if (Test-Path -LiteralPath $extension) {
        [IO.Compression.ZipFile]::ExtractToDirectory($extension, "$folder/host")
        $config = $folder.CreateSubdirectory('config').FullName
        $original = "{`n // keep`n `"extensions`": { `"existing`": { `"enabled`": true }, },`n}"
        [IO.File]::WriteAllText("$config/settings.jsonc", $original)
        $installer = "$folder/host/OverComplete.OverShell/Install.ps1"
        & $installer -ConfigDirectory $config -WhatIf
        if ([IO.File]::ReadAllText("$config/settings.jsonc") -cne $original) { throw 'WhatIf modified settings.' }
        & $installer -ConfigDirectory $config
        & $installer -ConfigDirectory $config
        $result = [IO.File]::ReadAllText("$config/settings.jsonc")
        if (!$result.Contains('// keep') -or !($result | ConvertFrom-Json).extensions.overcomplete.enabled) { throw 'Damaged extension configuration' }
        if (@(Get-ChildItem -LiteralPath $config -Filter '*.bak').Count -ne 1) { throw 'Expected exactly one backup' }
        Write-Host 'PASS: extension installation, backup and idempotence'
    }
} finally {
    $env:OVERCOMPLETE_HOME = $envBefore
    Remove-Item Env:OC_TEST_MODULE -ErrorAction Ignore
    $folder.Delete($true)
}
