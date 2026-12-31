#requires -Version 7.4
[CmdletBinding()]
param([ValidatePattern('^main$|^[0-9a-f]{40}([0-9a-f]{24})?$')][string]$Revision = 'main')
$ErrorActionPreference = 'Stop'
$tree = Invoke-RestMethod "https://api.github.com/repos/en3sis/figxit-specs/git/trees/${Revision}?recursive=1" -TimeoutSec 30
if ($tree.truncated -or $tree.sha -notmatch '^[a-f0-9]{40}([a-f0-9]{24})?$') { throw 'Incomplete registry tree.' }
$names = @($tree.tree | ForEach-Object {
    if ($_.path -cmatch '^tools/([a-zA-Z0-9_][a-zA-Z0-9_.+-]{0,99})/generated\.json$') { $Matches[1] }
} | Sort-Object -Unique)
if ($names.Count -lt 500) { throw 'Unexpected registry shape.' }
$manifest = [ordered]@{ revision = $tree.sha; tools = $names } | ConvertTo-Json -Compress
[IO.File]::WriteAllText((Join-Path $PSScriptRoot '../module/figxit-index.json'), "$manifest`n")
"Indexed $($names.Count) tools from $($tree.sha)"
