#requires -Version 7.4
[CmdletBinding()]
param([ValidateSet('Debug','Release')][string]$Configuration = 'Release', [switch]$Pack, [string]$OverShellDir)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src/OverComplete'
dotnet build "$src/OverComplete.csproj" --configuration $Configuration --nologo
if ($LASTEXITCODE) { throw 'OverComplete build failed.' }
$output = Join-Path $PSScriptRoot 'artifacts/OverComplete'
foreach ($folder in 'lib','specs','docs') {
    [void][IO.Directory]::CreateDirectory((Join-Path $output $folder))
}
# Windows maps imported assemblies until the owning pwsh exits. Keep a mapped
# image live under another name instead of trying to overwrite its bytes.
foreach ($file in 'OverComplete.dll','StbImageSharp.dll') {
    $from = Join-Path $src "bin/$Configuration/net8.0/$file"
    $to = Join-Path $output "lib/$file"
    if ([IO.File]::Exists($to) -and (Get-FileHash $to).Hash -eq (Get-FileHash $from).Hash) { continue }
    $staged = Join-Path $PSScriptRoot "artifacts/$([IO.Path]::GetRandomFileName())"
    $old = "$staged.previous"
    [IO.File]::Copy($from, $staged)
    try {
        if ([IO.File]::Exists($to)) { [IO.File]::Move($to, $old) }
        try { [IO.File]::Move($staged, $to) }
        catch {
            if ([IO.File]::Exists($old)) { [IO.File]::Move($old, $to) }
            throw
        }
        try { [IO.File]::Delete($old) }
        catch [IO.IOException], [UnauthorizedAccessException] { Write-Verbose "Previous image in use: $old" }
    } finally { [IO.File]::Delete($staged) }
}
Copy-Item "$PSScriptRoot/module/*", "$PSScriptRoot/LICENSE", "$PSScriptRoot/README.md" $output -Force
Copy-Item "$PSScriptRoot/specs/*" "$output/specs" -Force
Copy-Item "$PSScriptRoot/docs/*" "$output/docs" -Force
if ($OverShellDir) {
    $hostDir = (Resolve-Path -LiteralPath $OverShellDir).Path
    $ext = Join-Path $PSScriptRoot 'extension'
    dotnet build "$ext/OverComplete.OverShell.csproj" -c $Configuration "-p:OverShellDir=$hostDir" --nologo
    if ($LASTEXITCODE) { throw 'OverShell extension build failed.' }
    $plugin = [IO.Directory]::CreateDirectory("$PSScriptRoot/artifacts/OverComplete.OverShell").FullName
    Copy-Item "$ext/bin/$Configuration/net10.0-windows/OverComplete.OverShell.dll", "$ext/bin/$Configuration/net10.0-windows/OverComplete.OverShell.deps.json", "$ext/Install.ps1", "$PSScriptRoot/docs/overshell.md", "$PSScriptRoot/LICENSE" $plugin -Force
}
if ($Pack) {
    & "$PSScriptRoot/tools/package.ps1" -IncludeExtension:([bool]$OverShellDir)
}
Write-Host "Import-Module '$output/OverComplete.psd1'"
