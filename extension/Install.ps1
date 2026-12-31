#requires -Version 7.4
[CmdletBinding(SupportsShouldProcess)]
param([string]$ConfigDirectory)
$ErrorActionPreference = 'Stop'
if (!$ConfigDirectory) {
    $ConfigDirectory = if ($env:OVERSHELL_CONFIG_DIR) { $env:OVERSHELL_CONFIG_DIR }
        elseif ($env:XDG_CONFIG_HOME) { Join-Path $env:XDG_CONFIG_HOME 'overshell' }
        else { Join-Path $env:APPDATA 'OverShell' }
}
$target = Join-Path $ConfigDirectory 'extensions/overcomplete'
$settings = Join-Path $ConfigDirectory 'settings.jsonc'
$original = if (Test-Path -LiteralPath $settings) { [IO.File]::ReadAllText($settings) } else { '{}' }
$config = $original | ConvertFrom-Json -AsHashtable -Depth 100
$entry = '"overcomplete": { "enabled": true, "assembly": { "path": "{configDir}/extensions/overcomplete/OverComplete.OverShell.dll", "type": "OverComplete.OverShell.Extension" } }'
$next = $original
if ($config.extensions -and $config.extensions.Contains('overcomplete')) {
    if ($config.extensions.overcomplete.assembly.path -ne '{configDir}/extensions/overcomplete/OverComplete.OverShell.dll') {
        throw 'A different OverComplete extension is configured. Review settings.jsonc before replacing it.'
    }
} else {
    # Insert a single property, preserving comments, ordering and every other byte.
    if ($config.Contains('extensions')) {
        $hits = [regex]::Matches($original,'"extensions"\s*:\s*\{')
        if ($hits.Count -ne 1) { throw "Please add this property under extensions manually: $entry" }
        $offset = $hits[0].Index + $hits[0].Length
        $comma = if ($config.extensions.Count) { ',' } else { '' }
        $next = $original.Insert($offset,"`n    $entry$comma`n  ")
    } else {
        $offset = $original.IndexOf('{') + 1
        $comma = if ($config.Count) { ',' } else { '' }
        $next = $original.Insert($offset,"`n  `"extensions`": { $entry }$comma`n  ")
    }
    $check = $next | ConvertFrom-Json -AsHashtable -Depth 100
    if ($check.extensions.overcomplete.assembly.type -ne 'OverComplete.OverShell.Extension') { throw 'Cannot safely insert the settings entry.' }
}
if (!$PSCmdlet.ShouldProcess($ConfigDirectory,'Install the OverComplete native OverShell extension')) { return }
[void][IO.Directory]::CreateDirectory($target)
foreach ($name in 'OverComplete.OverShell.dll','OverComplete.OverShell.deps.json') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $target -Force
}
if ($original -cne $next) {
    $temp = Join-Path $ConfigDirectory ([IO.Path]::GetRandomFileName())
    try {
        [IO.File]::WriteAllText($temp,$next)
        if (Test-Path -LiteralPath $settings) {
            if ([IO.File]::ReadAllText($settings) -cne $original) { throw 'Settings changed during installation. Retry.' }
            [IO.File]::Replace($temp,$settings,"$settings.$([guid]::NewGuid().ToString('N')).bak")
        } else { [IO.File]::Move($temp,$settings) }
    } finally { [IO.File]::Delete($temp) }
}
Write-Host "Installed at $target. Open an OverShell terminal with the PowerShell module loaded."
