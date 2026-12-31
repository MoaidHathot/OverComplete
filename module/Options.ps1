$script:OptionPath = Join-Path $script:Root 'options.json'
$script:Policy = @{ Delay=0; AutoOpen=$true; NativePopup=$true; HistoryRanking=$true; Disabled=@(); Manual=@(); Bridge=@(); Aliases=@{} }
if ([IO.File]::Exists($script:OptionPath)) {
    try {
        $json = [IO.File]::ReadAllText($script:OptionPath)
        [void][OverComplete.Behavior]::Parse($json, [string[]]@())
        $saved = $json | ConvertFrom-Json -AsHashtable -ErrorAction Stop
        foreach ($name in @($script:Policy.Keys)) {
            if ($saved.ContainsKey($name)) { $script:Policy[$name] = $saved[$name] }
        }
    } catch { Write-Warning "Ignoring invalid OverComplete options: $($_.Exception.Message)" }
}
$script:SavedPolicy = $script:Policy.Clone()

function Set-SessionOptions($Session) {
    $Session.Providers = $script:Providers
    $aliases = @(Get-Alias | ForEach-Object { "$($_.Name)=$($_.Definition)" })
    $Session.Configure([OverComplete.Behavior]::Parse(($script:Policy | ConvertTo-Json -Depth 5), $aliases))
}

function Get-OverCompleteOption {
    [CmdletBinding()]
    param()
    $script:Policy | ConvertTo-Json -Depth 5 | ConvertFrom-Json
}

function Set-OverCompleteOption {
    [CmdletBinding(SupportsShouldProcess)]
    param([ValidateRange(0,1500)][int]$Delay, [bool]$AutoOpen, [bool]$NativePopup, [bool]$HistoryRanking,
        [AllowEmptyCollection()][string[]]$Disabled, [AllowEmptyCollection()][string[]]$Manual,
        [AllowEmptyCollection()][string[]]$Bridge, [hashtable]$Aliases, [switch]$SessionOnly)
    $next = $script:Policy.Clone()
    foreach ($k in @($next.Keys)) { if ($PSBoundParameters.ContainsKey($k)) { $next[$k] = $PSBoundParameters[$k] } }
    [void][OverComplete.Behavior]::Parse(($next | ConvertTo-Json -Depth 5), [string[]]@())
    if (!$PSCmdlet.ShouldProcess('OverComplete','Change options')) { return }
    if (!$SessionOnly) {
        # Never promote an earlier -SessionOnly override into the saved options.
        $saved = $script:SavedPolicy.Clone()
        foreach ($k in @($saved.Keys)) { if ($PSBoundParameters.ContainsKey($k)) { $saved[$k] = $next[$k] } }
        Write-OverCompleteJson $script:OptionPath $saved
        $script:SavedPolicy = $saved
    }
    $rebind = $script:Policy.AutoOpen -ne $next.AutoOpen
    $script:Policy = $next
    if ($script:Session) {
        if ($rebind) { Enable-OverComplete } else { Set-SessionOptions $script:Session }
    }
}
