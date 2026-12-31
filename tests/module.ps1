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
    $clean = (Show-OverCompleteTheme Midnight -Style Clean -Preview -Sample Make) -join "`n"
    Check ($clean.Contains('DEVELOPMENT') -and $clean.Contains('RELEASE') -and !$clean.Contains('▀')) 'Clean theme preview failed'
    $base = Join-Path $root 'mytheme.json'
    [IO.File]::WriteAllText($base, '{"name":"My theme","extends":"Aurora","art":"Orbit"}')
    $null = Import-OverCompleteTheme $base -Apply
    Check ((Get-OverCompleteStatus).Theme -eq 'My theme') 'Imported theme not applied'
    $portable = Export-OverCompleteTheme (Join-Path $root 'Portable.json')
    Check (!(Get-Content $portable.FullName -Raw).Contains('extends')) 'Exported theme still depends on its parent'
    $shared = Import-OverCompleteTheme $portable.FullName
    Check ($shared.Art -eq 'Orbit' -and $shared.Name -eq 'Portable') 'Portable theme did not round trip'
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
    $coverage = @(Initialize-OverComplete -NoHistory -Offline -List -Command git,dotnet)
    Check ($coverage.Count -eq 2 -and $coverage.Action -notcontains 'Generate') 'Local detection or receipt failed'
    Add-Content -LiteralPath $generated.FullName -Value ' '
    Check ((Find-OverCompleteTool dotnet -Offline -NoHistory).Modified) 'A local edit was not protected'
    Set-OverCompleteOption -NativePopup $false -SessionOnly
    Set-OverCompleteOption -Aliases @{gco='git checkout'; gd='git'} -Manual npm -Disabled docker -Delay 35
    Check (!(Get-OverCompleteOption).NativePopup) 'Temporary preference lost'
    Check ((Find-OverCompleteTool -IndexOnly -Prefix 'kube') -contains 'kubectl') 'Missing registry completion'
    Check ((Get-OverCompletion 'gd sta')[0].InsertText -eq 'status') 'Alias was not expanded'
    Check (!(Get-OverCompletion 'docker ')) 'Disabled command returned suggestions'
    Register-OverCompleteProvider -Command visit -Provider { param($c) @{ Value='New York'; Description=$c.Command; Group='Places' }; "Never`ninsert" }
    $places = @(Get-OverCompletion 'visit N')
    Check ($places.Count -eq 1 -and $places[0].InsertText -eq "'New York'" -and $places[0].Description -eq 'visit') 'Script provider escaping or context failed'
    Check ($places[0].Group -eq 'Places') 'Lost the provider section'
    Unregister-OverCompleteProvider visit
    Check (!(Get-OverCompletion 'visit N')) 'A removed provider still supplied results'
    $example = "$PSScriptRoot/../examples/bin/Release/net8.0/Provider.dll"
    if (Test-Path -LiteralPath $example) {
        Add-Type -Path $example
        Register-OverCompleteProvider visit ([RegionProvider]::new())
        Check ((Get-OverCompletion 'visit --region w').InsertText -eq 'west') 'Compiled provider failed'
    }
    $project = $root.CreateSubdirectory('repo')
    $sub = $project.CreateSubdirectory('src')
    $local = Join-Path ($project.CreateSubdirectory('.overcomplete/specs')) 'local.json'
    [IO.File]::WriteAllText($local, '{"name":"work","commands":{"safe":{}}}')
    Check (!(Get-OverCompletion 'work ' -Directory $sub.FullName)) 'Untrusted project spec loaded'
    Grant-OverCompleteProject $project.FullName
    [IO.File]::WriteAllText($local, '{"name":"work","commands":{"changed":{}}}')
    Update-OverCompleteCatalog
    Check ((Get-OverCompletion 'work ' -Directory $sub.FullName).InsertText -eq 'safe') 'A modified checkout replaced its trusted snapshot'
    Check (!(Get-OverCompletion 'work ' -Directory $root.FullName)) 'Project spec escaped its directory'
    Revoke-OverCompleteProject $project.FullName
    Check (!(Get-OverCompletion 'work ' -Directory $sub.FullName)) 'Revoked project remained active'
    Remove-Module OverComplete
    Check (!(Binding F7) -and !(Binding Spacebar) -and (Binding 'Ctrl+Spacebar') -eq $prior) 'Unload leaked bindings'
    Import-Module (Join-Path $PSScriptRoot '../artifacts/OverComplete/OverComplete.psd1')
    $savedStyle = Get-OverCompleteStatus
    Check ($savedStyle.Options.NativePopup -and $savedStyle.Options.Delay -eq 35) 'Temporary preference persisted with an unrelated change'
    Check ($savedStyle.Theme -eq 'My theme' -and $savedStyle.Style -eq 'Neon' -and $savedStyle.Icons -eq 'Minimal') 'Saved appearance did not survive re-import'
    'PASS: module lifecycle, custom shortcuts, generation, catalog overlay, import and cleanup'
} finally {
    if (Get-Module OverComplete) { Remove-Module OverComplete }
    $env:OVERCOMPLETE_HOME = $homeBefore
    $root.Delete($true)
}
