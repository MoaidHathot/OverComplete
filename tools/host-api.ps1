# Resolve a reproducible build-time extension API, without installing a terminal.
$ErrorActionPreference='Stop'
$path = [IO.Directory]::CreateDirectory("$PSScriptRoot/../artifacts/host-api").FullName
$zip = "$path/api.zip"
Invoke-WebRequest 'https://github.com/MoaidHathot/OverShell/releases/download/v0.18.0/OverShell-0.18.0-win-x64.zip' -OutFile $zip
if ((Get-FileHash $zip).Hash -ne 'ef0e98d9fdcaa45d5cdfda3db54d7813f9d8b899050dd1bfb36800c4d21063f9') { throw 'Unexpected OverShell API archive' }
Expand-Archive -LiteralPath $zip -DestinationPath $path -Force
(Get-ChildItem $path -Filter OverShell.Core.dll -Recurse | Select-Object -First 1).DirectoryName
