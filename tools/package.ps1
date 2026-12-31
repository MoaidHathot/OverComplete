#requires -Version 7.4
# Package only after the optional signing stage, so all formats contain the same bits.
[CmdletBinding()]
param([switch]$IncludeExtension, [switch]$RequireSignature)
$ErrorActionPreference = 'Stop'
$artifacts = (Resolve-Path "$PSScriptRoot/../artifacts").Path
$stage = [IO.Directory]::CreateDirectory("$artifacts/release").FullName
$module = "$artifacts/OverComplete"
$data = Import-PowerShellDataFile "$module/OverComplete.psd1"
$version = $data.ModuleVersion
if ($data.PrivateData.PSData.Prerelease) { $version += '-' + $data.PrivateData.PSData.Prerelease }
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") { throw 'Tag and manifest disagree.' }
$names = @('OverComplete')
if ($IncludeExtension) { $names += 'OverComplete.OverShell' }
$files = foreach ($name in $names) {
    if ($RequireSignature) {
        Get-ChildItem "$artifacts/$name" -Recurse -File -Include *.dll,*.psm1,*.psd1,*.ps1 | ForEach-Object {
            if ((Get-AuthenticodeSignature $_.FullName).Status -ne 'Valid') { throw "Missing or invalid signature: $($_.Name)" }
        }
    }
    $archive = "$stage/$name-$version.zip"
    Compress-Archive -LiteralPath "$artifacts/$name" -DestinationPath $archive -Force
    Get-Item -LiteralPath $archive
}
$pkg = "$stage/OverComplete.$version.nupkg"
if (Test-Path -LiteralPath $pkg) { Remove-Item -LiteralPath $pkg }
Compress-PSResource -Path $module -DestinationPath $stage
$files = @($files) + @(Get-Item -LiteralPath $pkg)
$hashes = $files | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name }
[IO.File]::WriteAllText("$stage/SHA256SUMS.txt", ($hashes -join "`n") + "`n")
$files | Format-Table Name,Length
