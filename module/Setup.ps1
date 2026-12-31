# Discovery is explicit. Only the optional Carapace catalog runs during listing.
function Get-ToolStamp([string]$Path) {
    if (!$Path -or ![IO.File]::Exists($Path)) { return $null }
    $item = [IO.FileInfo]::new($Path)
    return "$($item.Length):$($item.LastWriteTimeUtc.Ticks)"
}

function Get-SpecReceipt([string]$Name) {
    $receipt = Join-Path $script:Root "receipts/$Name.json"
    if (![IO.File]::Exists($receipt)) { return }
    try { [IO.File]::ReadAllText($receipt) | ConvertFrom-Json -AsHashtable -ErrorAction Stop }
    catch { Write-Warning "Ignoring invalid receipt for $Name" }
}

function Write-OverCompleteJson([string]$Path, $Data) {
    $ErrorActionPreference = 'Stop'
    $dir = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    $temp = Join-Path $dir.FullName ([IO.Path]::GetRandomFileName())
    try {
        $json = ConvertTo-Json -InputObject $Data -Depth 12
        [IO.File]::WriteAllText($temp, $json.ReplaceLineEndings("`n") + "`n")
        [IO.File]::Move($temp, $Path, $true)
    } finally { [IO.File]::Delete($temp) }
}

function Set-SpecReceipt([string]$Name, [string]$Source, [string]$Application, [string]$Flag = '--help', [int]$Depth = 0) {
    $spec = Join-Path $script:SpecPath "$Name.json"
    $data = @{
        Source = $Source; Path = $Application; Stamp = Get-ToolStamp $Application; HelpFlag = $Flag; Depth = $Depth
        Revision = $script:Index.revision; Hash = (Get-FileHash -LiteralPath $spec -Algorithm SHA256).Hash
    }
    Write-OverCompleteJson (Join-Path $script:Root "receipts/$Name.json") $data
}

function Find-OverCompleteTool {
    [CmdletBinding(DefaultParameterSetName='Installed')]
    param([Parameter(Position=0,ParameterSetName='Installed')][string[]]$Command,
          [Parameter(ParameterSetName='Installed')][switch]$NoHistory, [Parameter(ParameterSetName='Installed')][switch]$Offline,
          [Parameter(Mandatory,ParameterSetName='Index')][switch]$IndexOnly, [Parameter(ParameterSetName='Index')][string]$Prefix='')
    if ($IndexOnly) {
        foreach ($name in $script:Index.tools) {
            if ($name.StartsWith($Prefix, [StringComparison]::OrdinalIgnoreCase)) { $name }
        }
        return
    }
    $apps = @{}
    foreach ($app in Get-Command -CommandType Application -All -ErrorAction Ignore) {
        if ($IsWindows -and $app.Extension -notin '.exe','.cmd','.bat','.com') { continue }
        $name = [IO.Path]::GetFileNameWithoutExtension($app.Name)
        if (!$IsWindows) { $name = $app.Name }
        if ([OverComplete.Catalog]::ValidName($name) -and !$apps.ContainsKey($name)) { $apps[$name] = $app.Source }
    }
    $uses = @{}
    if (!$NoHistory -and (Get-Module PSReadLine)) {
        foreach ($entry in (Read-OverCompleteUsage)) { $uses[$entry.Name] = $entry.Count }
    }
    $builtins = [OverComplete.Catalog]::Load((Join-Path $PSScriptRoot 'specs')).Names
    $figxit = @{}
    foreach ($name in $script:Index.tools) { $figxit[$name] = $name }
    $bridge = @{}
    if (!$Offline -and $apps.ContainsKey('carapace')) {
        try {
            $list = [OverComplete.SpecGenerator]::ListCarapaceAsync($apps.carapace).GetAwaiter().GetResult()
            foreach ($name in $list) { $bridge[$name] = $true }
        } catch { Write-Verbose 'Carapace listing unavailable.' }
    }
    $choices = if ($Command) { $Command } else { $apps.Keys }
    $plan = foreach ($name in $choices) {
        if (![OverComplete.Catalog]::ValidName($name)) { throw "Invalid command name: $name" }
        $path = $apps[$name]
        $spec = Join-Path $script:SpecPath "$name.json"
        $source = 'Local'
        $action = 'Ready'
        $stamp = $null
        $modified = $false
        if ([IO.File]::Exists($spec)) {
            $r = Get-SpecReceipt $name
            if ($r -and $r['Source'] -in 'Figxit','Help') {
                $source = $r['Source']
                $stamp = Get-ToolStamp $path
                $modified = $r['Hash'] -ne (Get-FileHash -LiteralPath $spec -Algorithm SHA256).Hash
                if ($modified) { $action = 'Edited' }
                elseif ($source -eq 'Figxit' -and $r['Revision'] -ne $script:Index.revision) { $action = 'Refresh' }
                elseif ($path -and ($r['Stamp'] -ne $stamp -or $r['Path'] -ne $path)) {
                    $action = if ($source -eq 'Help') { 'Generate' } else { 'Refresh' }
                }
            }
        } elseif ($name -in $builtins) { $source = 'Bundled' }
        elseif ($figxit.ContainsKey($name) -and !$Offline) { $source = 'Figxit'; $action = 'Download'; $name = $figxit[$name] }
        elseif ($bridge.ContainsKey($name)) {
            $source = 'Carapace'
            if ($name -notin $script:Policy.Bridge) { $action = 'Connect' }
        } elseif ($path) { $source = 'Help'; $action = 'Generate' }
        else { $source = 'Unavailable'; $action = 'Missing' }
        [OverComplete.Menu.ToolPlan]::new($name,$source,$action,[int]$uses[$name],$path,$stamp,$modified)
    }
    $plan | Sort-Object @{ Expression='Uses'; Descending=$true },@{ Expression={ $_.Action -in 'Generate','Missing' } }, Name
}

function Read-OverCompleteUsage {
    try { $lines = [Microsoft.PowerShell.PSConsoleReadLine]::GetHistoryItems() | Select-Object -Last 3000 -ExpandProperty CommandLine }
    catch { $lines = Get-History -Count 3000 | Select-Object -ExpandProperty CommandLine }
    if ($lines) { [OverComplete.SpecGenerator]::Frequent([string[]]@($lines), 3000) }
}

function Initialize-OverComplete {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Position=0)][string[]]$Command, [switch]$List, [switch]$Accept,
          [switch]$Generate, [switch]$Offline, [switch]$NoHistory, [switch]$UpdatesOnly)
    $plan = @(Find-OverCompleteTool -Command $Command -NoHistory:$NoHistory -Offline:$Offline)
    if ($UpdatesOnly) { $plan = @($plan | Where-Object { $_.Action -eq 'Refresh' -or ($_.Action -eq 'Generate' -and $_.Stamp) }) }
    if ($List) { return $plan }
    if ($Accept -or $WhatIfPreference) {
        if ($Generate -and !$Command) { throw 'Supply explicit -Command names to run their help unattended.' }
        $selected = $plan | Where-Object { $_.CanApply -and ($Generate -or $_.Action -ne 'Generate') }
    } else {
        $selected = [OverComplete.Menu.SetupPicker]::Choose($plan, $script:Themes.Find($script:Settings.Theme))
    }
    $bridges = @($script:Policy.Bridge)
    try {
        $script:BatchSpecs = $true
        foreach ($choice in $selected) {
            $name = $choice.Name
            if ($Offline -and $choice.Source -eq 'Figxit') { continue }
            if (!$PSCmdlet.ShouldProcess($name, $choice.Action)) { continue }
            try {
                $receipt = Get-SpecReceipt $name
                switch ($choice.Source) {
                    'Figxit' { $null = Import-OverCompleteSpec -Figxit $name -Force:($choice.Action -eq 'Refresh') -Confirm:$false -ErrorAction Stop }
                    'Help' {
                        $argsForHelp = @{}
                        if ($choice.Stamp) { $argsForHelp = @{ Depth=[int]$receipt['Depth']; HelpFlag=$receipt['HelpFlag']; Force=$true } }
                        $null = New-OverCompleteSpec -Command $name @argsForHelp -Confirm:$false -ErrorAction Stop
                    }
                    'Carapace' { $bridges += $name }
                }
                [pscustomobject]@{ Name=$name; Source=$choice.Source; Configured=$true }
            } catch { Write-Warning "${name}: $($_.Exception.Message)" }
        }
    } finally {
        $script:BatchSpecs = $false
        if ($bridges.Count -gt $script:Policy.Bridge.Count) { Set-OverCompleteOption -Bridge ($bridges | Sort-Object -Unique) }
        if (!$WhatIfPreference -and $selected) { Update-OverCompleteCatalog }
    }
}

function Update-OverCompleteSpec {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Position=0)][string[]]$Command, [switch]$List, [switch]$Accept, [switch]$Generate)
    Initialize-OverComplete -UpdatesOnly -Command $Command -List:$List -Accept:$Accept -Generate:$Generate -WhatIf:$WhatIfPreference
}
