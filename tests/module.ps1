#requires -Version 7.4
# Run in a fresh `pwsh -NoProfile -NonInteractive -File` process after build.ps1.
$ErrorActionPreference = 'Stop'
$homeBefore = $env:OVERCOMPLETE_HOME
$root = [IO.Directory]::CreateTempSubdirectory('overcomplete-tests-')
$env:OVERCOMPLETE_HOME = $root.FullName
function Check([bool]$Condition, [string]$Message) { if (!$Condition) { throw $Message } }
function Binding($key) { (Get-PSReadLineKeyHandler -Chord $key).Function }
try {
    Import-Module PSReadLine
    Set-PSReadLineOption -HistorySaveStyle SaveNothing -EditMode Windows
    $prior = Binding 'Ctrl+Spacebar'
    Set-PSReadLineKeyHandler -Chord '-' -BriefDescription PersonalMinus -ScriptBlock {}
    Import-Module (Join-Path $PSScriptRoot '../artifacts/OverComplete/OverComplete.psd1')
    Enable-OverComplete -Theme Orchid -Sixel
    $s = Get-OverCompleteStatus
    Check ($s.Enabled -and $s.Theme -eq 'Orchid' -and $s.Media -eq 'Sixel' -and !$s.LastError) 'Unexpected start state'
    Check ((Binding '-') -eq 'PersonalMinus') 'An existing custom binding was replaced'
    Check ((Binding 'Ctrl+Spacebar') -eq 'OverCompleteMenu') 'No interactive binding'
    Disable-OverComplete
    Check ((Binding 'Ctrl+Spacebar') -eq $prior) 'Menu binding not restored'
    Check (!(Binding 'Spacebar') -and !(Binding '@') -and (Binding '-') -eq 'PersonalMinus') 'Unexpected binding after pause'
    Check ((Binding F7) -eq 'OverCompleteToggle' -and !(Get-OverCompleteStatus).Enabled) 'Resume key missing'
    Check (@(Get-OverCompleteTheme).Count -eq 24) 'Missing built-in themes'
    Set-OverCompleteTheme 'Miami Vice' -Style Neon -Density Compact -Icons Minimal
    Check (!(Get-OverCompleteStatus).Enabled -and (Get-OverCompleteStatus).Bindings.Count -eq 1) 'Changing a theme resumed a paused session'
    $preview = Show-OverCompleteTheme 'Matcha' -Style Minimal -Preview -Width 60
    Check ($preview -and (Get-OverCompleteStatus).Theme -eq 'Miami Vice') 'Preview modified saved state'
    $base = Join-Path $root 'mytheme.json'
    [IO.File]::WriteAllText($base, '{"name":"My theme","extends":"Aurora","art":"Orbit"}')
    $null = Import-OverCompleteTheme $base -Apply
    Check ((Get-OverCompleteStatus).Theme -eq 'My theme') 'Imported theme not applied'
    foreach ($line in 'Enable-OverComplete -Theme My','Set-OverCompleteTheme My','Show-OverCompleteTheme -Name My') {
        $matches = (TabExpansion2 $line $line.Length).CompletionMatches
        Check ($matches.CompletionText -contains "'My theme'") "Theme name completion failed: $line"
    }
    Set-OverCompleteTheme Ember -SessionOnly
    Enable-OverComplete -Manual -NoPredictor -ToggleKey F10 -MenuKey F11
    Check (!(Binding F7) -and !(Binding 'Spacebar') -and (Binding F10) -eq 'OverCompleteToggle') 'Key remapping failed'
    Set-PSReadLineKeyHandler -Chord F11 -BriefDescription ReboundLater -ScriptBlock {}
    Disable-OverComplete -Unbind
    Check ((Binding F11) -eq 'ReboundLater' -and !(Binding F10)) 'Disable must respect bindings created later'
    Enable-OverComplete -ToggleKey F7 -MenuKey Ctrl+Spacebar -Manual:$false
    $fixture = "Commands:`n  guess     Suggest a word`nOptions:`n  -g, --greeting <NAME>  Name to display"
    New-OverCompleteSpec probe -HelpText $fixture -WhatIf
    Check (!(Test-Path (Join-Path $root 'specs/probe.json'))) 'WhatIf wrote a file'
    $saved = [pscustomobject]@{ Name = 'probe' } | New-OverCompleteSpec -HelpText $fixture
    Check ($saved.Exists -and (Get-OverCompletion 'probe gu').InsertText -eq 'guess') 'Generation/reload failed'
    $failed = $false
    try { New-OverCompleteSpec probe -HelpText $fixture } catch { $failed = $true }
    Check $failed 'Unexpected overwrite without -Force'
    $data = Join-Path $root 'generated.json'
    [IO.File]::WriteAllText($data, '{"name":"mystery","commands":{"check":{"about":"Inspect"}}}')
    $null = Import-OverCompleteSpec $data
    Check ((Get-OverCompletion 'mystery ch').Description -eq 'Inspect') 'Local import failed'
    $generated = New-OverCompleteSpec dotnet
    Check ($generated.Length -gt 100 -and (Get-OverCompletion 'dotnet build -c R').InsertText -eq 'Release') 'Overlay lost shipped values'
    Remove-Module OverComplete
    Check (!(Binding F7) -and !(Binding Spacebar) -and (Binding 'Ctrl+Spacebar') -eq $prior) 'Unload leaked bindings'
    Import-Module (Join-Path $PSScriptRoot '../artifacts/OverComplete/OverComplete.psd1')
    $savedStyle = Get-OverCompleteStatus
    Check ($savedStyle.Theme -eq 'My theme' -and $savedStyle.Style -eq 'Neon' -and $savedStyle.Icons -eq 'Minimal') 'Saved appearance did not survive re-import'
    'PASS: module lifecycle, custom shortcuts, generation, catalog overlay, import and cleanup'
} finally {
    if (Get-Module OverComplete) { Remove-Module OverComplete }
    $env:OVERCOMPLETE_HOME = $homeBefore
    $root.Delete($true)
}
