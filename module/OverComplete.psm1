Set-StrictMode -Version 3.0
$script:Root = if ($env:OVERCOMPLETE_HOME) { $env:OVERCOMPLETE_HOME }
    elseif ($env:XDG_CONFIG_HOME) { Join-Path $env:XDG_CONFIG_HOME 'overcomplete' }
    else { Join-Path $HOME '.config/overcomplete' }
$script:Root = [IO.Path]::GetFullPath($script:Root)
$script:SpecPath = Join-Path $script:Root 'specs'
$script:Themes = [OverComplete.Menu.ThemeLibrary]::new($script:Root)
$initial = $script:Themes.Startup()
$script:Session = $null
$script:Editor = $null
$script:Keys = @{}
$script:Settings = @{
    Theme = $initial.Theme.Name; Style = $initial.Style.ToString(); Icons = $initial.Icons.ToString(); Density = $initial.Density.ToString()
    ToggleKey = 'F7'; MenuKey = 'Ctrl+Spacebar'; Manual = $false; NoMedia = $false; Sixel = $false; Carapace = $false; NoPredictor = $false
}
$script:ChangedSource = $false
$script:Problem = $null
$script:BatchSpecs = $false
$script:Index = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'figxit-index.json')) | ConvertFrom-Json -AsHashtable
. "$PSScriptRoot/Setup.ps1"
. "$PSScriptRoot/Options.ps1"
. "$PSScriptRoot/Providers.ps1"

function Read-Catalog {
    $catalog = [OverComplete.Catalog]::Load([string[]]@((Join-Path $PSScriptRoot 'specs'), $script:SpecPath))
    $catalog.LoadProjects((Join-Path $script:Root 'projects'))
    return $catalog
}

function Get-OverCompleteTheme {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$Name = '*', [Parameter(DontShow)][switch]$Completion)
    foreach ($t in $script:Themes.Themes) {
        if ($Completion) {
            if ($t.Name.StartsWith($Name.Trim("'`""), [StringComparison]::OrdinalIgnoreCase)) {
                $literal = if ($t.Name.Contains(' ')) { "'$($t.Name)'" } else { $t.Name }
                [System.Management.Automation.CompletionResult]::new($literal, $t.Name, 'ParameterValue', "$($t.Group) · $($t.Art)")
            }
        } elseif ($t.Name -like $Name) {
            [pscustomobject]@{
                Name = $t.Name; Group = $t.Group; Art = $t.Art.ToString()
                Accent = '#{0:X6}' -f $t.Accent; Active = $t.Name -eq $script:Settings.Theme
            }
        }
    }
}

function Use-Appearance($Appearance, [bool]$Save) {
    if ($Save) { $script:Themes.Save($Appearance) }
    # Repaint in place. Never restart a paused session or replace key handlers.
    if ($script:Editor) { $script:Editor.Apply($Appearance) }
    $script:Settings.Theme = $Appearance.Theme.Name
    $script:Settings.Style = $Appearance.Style.ToString()
    $script:Settings.Icons = $Appearance.Icons.ToString()
    $script:Settings.Density = $Appearance.Density.ToString()
}

function Set-OverCompleteTheme {
    [CmdletBinding(SupportsShouldProcess)]
    param(
        [ArgumentCompleter({param($cmd,$param,$word) OverComplete\Get-OverCompleteTheme -Name $word -Completion})]
        [Alias('Theme')][Parameter(Position=0, ValueFromPipelineByPropertyName)][string]$Name = $script:Settings.Theme,
        [ValidateSet('Luxe','Neon','Minimal','Compact','Clean')][string]$Style = $script:Settings.Style,
        [ValidateSet('Unicode','Minimal','NerdFont','Brand')][string]$Icons = $script:Settings.Icons,
        [ValidateSet('Comfortable','Compact')][string]$Density = $script:Settings.Density,
        [switch]$SessionOnly
    )
    process {
        $appearance = $script:Themes.Configure($Name, $Style, $Icons, $Density)
        if ($PSCmdlet.ShouldProcess($Name, 'Apply OverComplete appearance')) { Use-Appearance $appearance (!$SessionOnly) }
    }
}

function Export-OverCompleteTheme {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory,Position=0)][string]$Path,
          [string]$Name = $script:Settings.Theme, [string]$AsName, [switch]$Force)
    $file = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    if (!$AsName) { $AsName = [IO.Path]::GetFileNameWithoutExtension($file) }
    if ($PSCmdlet.ShouldProcess($file, 'Export portable theme')) {
        $script:Themes.Export($Name, $AsName, $file, $Force.IsPresent)
        Get-Item -LiteralPath $file
    }
}

function Import-OverCompleteTheme {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory,Position=0)][string]$Path, [string]$Scheme, [switch]$Force, [switch]$Apply)
    $file = (Get-Item -LiteralPath $Path -ErrorAction Stop).FullName
    if ($PSCmdlet.ShouldProcess($file, 'Install OverComplete theme')) {
        $name = $script:Themes.Import($file, $Scheme, $Force.IsPresent)
        $script:Themes = [OverComplete.Menu.ThemeLibrary]::new($script:Root)
        if ($Apply) { Set-OverCompleteTheme $name -Confirm:$false }
        else { Set-OverCompleteTheme -SessionOnly -Confirm:$false }
        Get-OverCompleteTheme $name
    }
}

function Show-OverCompleteTheme {
    [CmdletBinding()]
    param(
        [ArgumentCompleter({param($cmd,$param,$word) OverComplete\Get-OverCompleteTheme -Name $word -Completion})]
        [Alias('Theme')][Parameter(Position=0)][string]$Name = $script:Settings.Theme,
        [ValidateSet('Luxe','Neon','Minimal','Compact','Clean')][string]$Style = $script:Settings.Style,
        [ValidateSet('Unicode','Minimal','NerdFont','Brand')][string]$Icons = $script:Settings.Icons,
        [ValidateSet('Comfortable','Compact')][string]$Density = $script:Settings.Density,
        [ValidateSet('Git','OverShell','Npm','Package','Make','Projects')][string]$Sample = 'Git',
        [switch]$Preview, [ValidateRange(28,240)][int]$Width = 104, [switch]$SessionOnly
    )
    $appearance = $script:Themes.Configure($Name, $Style, $Icons, $Density)
    $index = @{ Git = 0; OverShell = 1; Npm = 2; Package = 3; Make = 4; Projects = 5 }[$Sample]
    if ($Preview) {
        if (!$PSBoundParameters.ContainsKey('Width') -and ![Console]::IsOutputRedirected) { $Width = [Math]::Max(28, [Console]::WindowWidth - 2) }
        $lines = [OverComplete.Menu.ThemeStudio]::Preview($appearance, $index, $Width, !$script:Settings.NoMedia, $script:Settings.ToggleKey, $script:Settings.Sixel)
        if ([Console]::IsOutputRedirected -or $MyInvocation.PipelineLength -gt 1) { return $lines }
        $encoding = [Console]::OutputEncoding
        try {
            [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
            [Console]::WriteLine($lines -join "`n")
        } finally { [Console]::OutputEncoding = $encoding }
        return
    }
    $chosen = [OverComplete.Menu.ThemeStudio]::Choose($script:Themes, $appearance, !$script:Settings.NoMedia, $script:Settings.ToggleKey, $index, $script:Settings.Sixel)
    if ($chosen) { Use-Appearance $chosen (!$SessionOnly) }
}

function Get-Binding([string]$Key) {
    [Microsoft.PowerShell.PSConsoleReadLine]::GetKeyHandlers([string[]]@($Key)) | Select-Object -First 1
}

function Add-Binding([string]$Key, [string]$Name, $Action) {
    $prior = Get-Binding $Key
    if ($prior -and $prior.Function -eq $Name -and $script:Keys.ContainsKey($Key)) { return $true }
    # PSReadLine exposes a custom binding's description, not its delegate. Leave
    # custom bindings alone: once replaced there would be no way to restore them.
    if ($prior -and !($Name -eq 'OverCompleteMenu' -and $prior.Function -eq 'MenuComplete')) { return $false }
    [Microsoft.PowerShell.PSConsoleReadLine]::SetKeyHandler([string[]]@($Key), $Action, $Name, $Name)
    $script:Keys[$Key] = @{ Name = $Name; Prior = $prior }
    return $true
}

function Remove-Bindings([bool]$All) {
    foreach ($key in @($script:Keys.Keys)) {
        $saved = $script:Keys[$key]
        if (!$All -and $saved.Name -eq 'OverCompleteToggle') { continue }
        $current = Get-Binding $key
        if ($current -and $current.Function -eq $saved.Name) {
            if ($saved.Prior) { Set-PSReadLineKeyHandler -Chord $key -Function $saved.Prior.Function }
            else { [Microsoft.PowerShell.PSConsoleReadLine]::RemoveKeyHandler([string[]]@($key)) }
        }
        $script:Keys.Remove($key)
    }
}

function Disable-OverComplete {
    [CmdletBinding()]
    param([switch]$Unbind)
    if ($script:Session) {
        $script:Session.Dispose()
        $script:Session = $null
        $script:Editor = $null
    }
    Remove-Bindings $Unbind.IsPresent
    if ($script:ChangedSource) {
        if ([Microsoft.PowerShell.PSConsoleReadLine]::GetOptions().PredictionSource -eq 'HistoryAndPlugin') {
            Set-PSReadLineOption -PredictionSource History
        }
        $script:ChangedSource = $false
    }
}

function Enable-OverComplete {
    [CmdletBinding()]
    param(
        [ArgumentCompleter({param($cmd,$param,$word) OverComplete\Get-OverCompleteTheme -Name $word -Completion})][string]$Theme,
        [ValidateSet('Luxe','Neon','Minimal','Compact','Clean')][string]$Style,
        [ValidateSet('Unicode','Minimal','NerdFont','Brand')][string]$Icons,
        [ValidateSet('Comfortable','Compact')][string]$Density,
        [ValidatePattern('^(?i:(?:Ctrl\+|Alt\+|Shift\+)+[\w/]+|F(?:[1-9]|1[0-9]|2[0-4]))$')][string]$ToggleKey,
        [ValidatePattern('^(?i:(?:Ctrl\+|Alt\+|Shift\+)+[\w/]+|F(?:[1-9]|1[0-9]|2[0-4]))$')][string]$MenuKey,
        [switch]$Manual, [switch]$NoMedia, [switch]$Sixel, [switch]$Carapace, [switch]$NoPredictor
    )
    $options = $script:Settings.Clone()
    foreach ($name in @($options.Keys)) {
        if ($PSBoundParameters.ContainsKey($name)) { $options[$name] = $PSBoundParameters[$name] }
    }
    $appearance = $script:Themes.Configure($options.Theme, $options.Style, $options.Icons, $options.Density)
    if ($options.MenuKey -eq $options.ToggleKey) { throw 'MenuKey and ToggleKey must be different.' }
    if (!(Get-Module PSReadLine)) { Import-Module PSReadLine -MinimumVersion 2.2.0 -ErrorAction Stop }
    $readerOptions = [Microsoft.PowerShell.PSConsoleReadLine]::GetOptions()
    $binding = Get-Binding $options.ToggleKey
    if ($binding -and $binding.Function -ne 'OverCompleteToggle') {
        throw "$($options.ToggleKey) is already in use. Select a free key with -ToggleKey."
    }
    Disable-OverComplete -Unbind
    $script:Settings = $options
    Use-Appearance $appearance $false
    $script:Problem = $null
    try {
        $script:Session = [OverComplete.Session]::new((Read-Catalog), $options.Carapace)
        Set-SessionOptions $script:Session
        if ($script:Policy.HistoryRanking) {
            # Seed from this runspace only, without opening the history file.
            $recent = @(Get-History -Count 120 | Select-Object -ExpandProperty CommandLine)
            if ($recent.Count) { $script:Session.SeedHistory($recent) }
        }
        if (!$options.NoPredictor -and $readerOptions.PredictionSource -ne 'None') {
            $script:Session.Register()
            if ($readerOptions.PredictionSource -eq 'History') {
                Set-PSReadLineOption -PredictionSource HistoryAndPlugin -ErrorAction Stop
                $script:ChangedSource = $true
            }
        }
        if ($readerOptions.EditMode -eq 'Vi' -or ($readerOptions.PSObject.Properties['ScreenReaderModeEnabled'] -and $readerOptions.ScreenReaderModeEnabled)) {
            $script:Problem = 'Vi or screen reader mode: predictor only. Use Disable-OverComplete to pause.'
            return
        }
        if (!(Add-Binding $options.ToggleKey 'OverCompleteToggle' {
            if ($script:Session) { Disable-OverComplete } else { Enable-OverComplete }
        })) {
            throw "$($options.ToggleKey) is already in use. Try Enable-OverComplete -ToggleKey F9."
        }
        try {
            $script:Editor = [OverComplete.Menu.Editor]::new($script:Session, [Microsoft.PowerShell.PSConsoleReadLine],
                $ExecutionContext, $appearance, !$options.NoMedia, $options.Sixel, $options.ToggleKey)
        } catch {
            $script:Problem = "Predictor only. Menu unavailable: $($_.Exception.Message)"
            return
        }
        if (!(Add-Binding $options.MenuKey 'OverCompleteMenu' $script:Editor.Open)) {
            $script:Problem = "$($options.MenuKey) already has a binding. Select another with -MenuKey."
        } elseif ($options.MenuKey -eq 'Ctrl+Spacebar') {
            # Some VT hosts encode Ctrl+Space as NUL, reported as Ctrl+@.
            [void](Add-Binding 'Ctrl+@' 'OverCompleteMenu' $script:Editor.Open)
        }
        if (!$options.Manual -and $script:Policy.AutoOpen) {
            foreach ($key in 'Spacebar','-','@') { [void](Add-Binding $key 'OverCompleteAuto' $script:Editor.Automatic) }
        }
    } catch {
        Disable-OverComplete -Unbind
        throw
    }
}

function Get-OverCompleteStatus {
    [CmdletBinding()]
    param()
    [pscustomobject]@{
        Enabled = $null -ne $script:Session
        Predictor = $null -ne $script:Session -and $script:Session.PredictorRegistered
        Theme = $script:Settings.Theme
        Style = $script:Settings.Style
        Icons = $script:Settings.Icons
        Density = $script:Settings.Density
        ThemeDirectory = $script:Themes.DirectoryPath
        ThemeErrors = $script:Themes.Errors
        Options = Get-OverCompleteOption
        IndexedSpecs = $script:Index.tools.Count
        Providers = $script:Providers.Names
        TrustedProjects = if ($script:Session) { $script:Session.Catalog.Projects }
        Media = if ($script:Settings.NoMedia) { 'Off' } elseif ($script:Settings.Sixel) { 'Sixel' } else { 'Cells' }
        Bindings = @($script:Keys.Keys | Sort-Object)
        SpecDirectory = $script:SpecPath
        Specs = if ($script:Session) { $script:Session.Catalog.Names } else { @() }
        SpecErrors = if ($script:Session) { $script:Session.Catalog.Errors } else { @() }
        LastError = if ($script:Session -and $script:Session.LastError) { $script:Session.LastError } else { $script:Problem }
    }
}

function Get-OverCompletion {
    [CmdletBinding()]
    param([Parameter(Mandatory,Position=0)][AllowEmptyString()][string]$Line, [int]$Cursor = $Line.Length,
        [string]$Directory = $ExecutionContext.SessionState.Path.CurrentFileSystemLocation.ProviderPath, [switch]$Native)
    $active = $script:Session
    if (!$active) {
        $active = [OverComplete.Session]::new((Read-Catalog), $false)
        Set-SessionOptions $active
    }
    try { $active.Complete($Line, $Cursor, $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Directory), $Native.IsPresent) }
    finally { if ($active -ne $script:Session) { $active.Dispose() } }
}

function Get-OverCompleteTool {
    [CmdletBinding()]
    param([ValidateRange(1,100)][int]$Top = 10)
    if (!(Get-Module PSReadLine)) { throw 'Load PSReadLine before requesting frequent tools.' }
    $catalog = Read-Catalog
    foreach ($tool in (Read-OverCompleteUsage)) {
        if ($Top -le 0) { break }
        if (Get-Command -Name $tool.Name -CommandType Application -ErrorAction Ignore) {
            [pscustomobject]@{ Name = $tool.Name; Count = $tool.Count; HasSpec = $tool.Name -in $catalog.Names }
            $Top--
        }
    }
}

function Update-OverCompleteCatalog {
    [CmdletBinding()]
    param()
    $catalog = Read-Catalog
    if ($script:Session) {
        $script:Session.Reload($catalog)
        Set-SessionOptions $script:Session
    }
    foreach ($issue in $catalog.Errors) { Write-Warning $issue }
}

function Save-Spec([string]$Name, [string]$Text, [bool]$Force) {
    $ErrorActionPreference = 'Stop'
    [void][IO.Directory]::CreateDirectory($script:SpecPath)
    $out = Join-Path $script:SpecPath "$Name.json"
    $temp = Join-Path $script:SpecPath ([IO.Path]::GetRandomFileName())
    try {
        [IO.File]::WriteAllText($temp, $Text.Replace("`r`n", "`n"))
        if ([OverComplete.Catalog]::Validate($temp) -ne $Name) { throw 'Unexpected tool name.' }
        if ($script:BatchSpecs -and $Force) {
            $receipt = Get-SpecReceipt $Name
            if (!$receipt -or ![IO.File]::Exists($out) -or (Get-FileHash -LiteralPath $out).Hash -ne $receipt['Hash']) {
                throw 'The definition changed during setup; keeping the local file.'
            }
        }
        [IO.File]::Move($temp, $out, $Force)
    } finally { [IO.File]::Delete($temp) }
    if (!$script:BatchSpecs) { Update-OverCompleteCatalog }
    Get-Item -LiteralPath $out
}

function New-OverCompleteSpec {
    [CmdletBinding(SupportsShouldProcess, DefaultParameterSetName='Tool')]
    param(
        [Parameter(Mandatory,Position=0,ValueFromPipelineByPropertyName)][Alias('Name')][string[]]$Command,
        [Parameter(ParameterSetName='Text',Mandatory)][string]$HelpText,
        [Parameter(ParameterSetName='Tool')][ValidateSet('--help','-h','/?','-?')][string]$HelpFlag = '--help',
        [Parameter(ParameterSetName='Tool')][ValidateRange(0,2)][int]$Depth = 0,
        [switch]$Force
    )
    process {
        foreach ($name in $Command) {
            if (![OverComplete.Catalog]::ValidName($name)) { throw "Invalid command name: $name" }
            if (!$PSCmdlet.ShouldProcess($name, 'Generate completion spec from help')) { continue }
            if (!$Force -and [IO.File]::Exists((Join-Path $script:SpecPath "$name.json"))) {
                throw "A local spec for $name already exists. Use -Force to regenerate it."
            }
            if ($PSCmdlet.ParameterSetName -eq 'Text') { $text = [OverComplete.SpecGenerator]::FromHelp($name, $HelpText) }
            else {
                $app = Get-Command -Name $name -CommandType Application -ErrorAction Stop | Select-Object -First 1
                $cwd = $ExecutionContext.SessionState.Path.CurrentFileSystemLocation.ProviderPath
                $text = [OverComplete.SpecGenerator]::FromToolAsync($name, $app.Source, $cwd, $HelpFlag, $Depth).GetAwaiter().GetResult()
            }
            Save-Spec $name $text $Force.IsPresent
            if ($PSCmdlet.ParameterSetName -eq 'Tool') { Set-SpecReceipt $name Help $app.Source $HelpFlag $Depth }
        }
    }
}

function Import-OverCompleteSpec {
    [CmdletBinding(SupportsShouldProcess, DefaultParameterSetName='File')]
    param(
        [Parameter(Mandatory,Position=0,ParameterSetName='File')][string]$Path,
        [Parameter(ParameterSetName='File')][ValidateSet('Auto','Fig','Carapace','OverComplete')][string]$Format = 'Auto',
        [ArgumentCompleter({param($cmd,$param,$word) OverComplete\Find-OverCompleteTool -IndexOnly -Prefix $word})]
        [Parameter(Mandatory,ParameterSetName='Figxit')][string[]]$Figxit,
        [switch]$Force
    )
    if ($PSCmdlet.ParameterSetName -eq 'File') {
        $file = (Get-Item -LiteralPath $Path -ErrorAction Stop).FullName
        $spec = [OverComplete.DefinitionConverter]::Read($file, $Format)
        if ($PSCmdlet.ShouldProcess($spec.Name, 'Import completion spec')) { Save-Spec $spec.Name $spec.Json $Force.IsPresent }
    } else {
        foreach ($name in $Figxit) {
            if (![OverComplete.Catalog]::ValidName($name)) { throw "Invalid command name: $name" }
            $uri = "https://raw.githubusercontent.com/en3sis/figxit-specs/$($script:Index.revision)/tools/$name/generated.json"
            if ($PSCmdlet.ShouldProcess($uri, 'Download and import a Figxit definition')) {
                $response = Invoke-WebRequest -Uri $uri -TimeoutSec 15 -ErrorAction Stop
                $text = if ($response.Content -is [byte[]]) { [Text.Encoding]::UTF8.GetString($response.Content) } else { $response.Content }
                Save-Spec $name $text $Force.IsPresent
                $app = Get-Command -Name $name -CommandType Application -ErrorAction Ignore | Select-Object -First 1
                Set-SpecReceipt $name Figxit $(if ($app) { $app.Source })
            }
        }
    }
}

$ExecutionContext.SessionState.Module.OnRemove = { Disable-OverComplete -Unbind }
if ($Host.Name -eq 'ConsoleHost' -and ![Console]::IsInputRedirected -and ![Console]::IsOutputRedirected) {
    try { Enable-OverComplete } catch { Write-Warning $_.Exception.Message }
}
