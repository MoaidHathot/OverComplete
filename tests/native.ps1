#requires -Version 7.4
[CmdletBinding()]
param([string]$OverShell = (Join-Path $PSScriptRoot '../../OverShell'), [string]$OverShellDir)
$ErrorActionPreference='Stop'
$root = (Resolve-Path "$PSScriptRoot/..").Path
if (!$OverShellDir) { $OverShellDir = Join-Path $OverShell 'artifacts/bin/OverShell.App/release_win-x64' }
$exe = (Resolve-Path "$OverShellDir/OverShell.exe").Path
& "$OverShell/tools/Invoke-SelfTest.ps1" -LoadDesktopOnly
foreach ($project in 'extension/OverComplete.OverShell.csproj','tests/OverShellFixture/OverShellFixture.csproj') {
    dotnet build "$root/$project" -c Release "-p:OverShellDir=$OverShellDir" -v quiet --nologo
    if ($LASTEXITCODE) { throw "Build failed: $project" }
}
$name = 'oc-' + [guid]::NewGuid().ToString('N')
$folder = [IO.Directory]::CreateDirectory("$root/artifacts/$name").FullName
foreach ($sub in 'config','state','specs') { [void][IO.Directory]::CreateDirectory("$folder/$sub") }
$settings = @{
    session = @{ onWindowClose='terminate'; confirmCloseWithAgents=$false; confirmCloseBusyTabs=$false }
    protocol = @{register=$false}; compatibility=@{reloadEnvironmentVariables=$false}
    extensions = @{
        summon = @{enabled=$false}
        overcomplete = @{enabled=$true; assembly=@{path="$root/extension/bin/Release/net10.0-windows/OverComplete.OverShell.dll"; type='OverComplete.OverShell.Extension'}}
        'oc.fixture' = @{enabled=$true; assembly=@{path="$root/tests/OverShellFixture/bin/Release/net10.0-windows/OverShellFixture.dll"; type='Probe'}}
    }
}
[IO.File]::WriteAllText("$folder/config/settings.jsonc", ($settings | ConvertTo-Json -Depth 8))
[IO.File]::WriteAllText("$folder/specs/ocfixture.json", '{"name":"ocfixture","commands":{"build":{"about":"Build the application"},"format":{"about":"Format source files"},"release":{"about":"Package a new **preview** in `artifacts`","example":"ocfixture release"},"test":{"about":"Run tests"}}}')
$code = @'
$ErrorActionPreference='Stop'
try {
    $env:OVERCOMPLETE_HOME='__temp__'
    Set-PSReadLineOption -HistorySaveStyle SaveNothing -HistorySavePath "$env:OVERCOMPLETE_HOME/history.txt"
    function global:ocfixture([string]$word) { [IO.File]::WriteAllText("$env:OVERCOMPLETE_HOME/answer", $word) }
    Import-Module '__root__/artifacts/OverComplete/OverComplete.psd1'
    [IO.File]::WriteAllText("$env:OVERCOMPLETE_HOME/ready", ($env:OVERSHELL_TAB_ID + ' ' + (Get-OverCompleteStatus | ConvertTo-Json -Compress)))
} catch { [IO.File]::WriteAllText("$env:OVERCOMPLETE_HOME/fail", $_.Exception.Message) }
'@
$code=$code.Replace('__root__',$root.Replace("'","''")).Replace('__temp__',$folder.Replace("'","''"))
$encoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
$profiles=@{defaultProfile='QA';profiles=@{list=@(@{name='QA';guid='302a0b80-f71f-49ed-83d2-057c26d389db';commandline="pwsh.exe -NoLogo -NoProfile -NoExit -EncodedCommand $encoded"})}}
[IO.File]::WriteAllText("$folder/profiles.json",($profiles | ConvertTo-Json -Depth 6))
$envs=@{OVERSHELL_CONFIG_DIR="$folder/config";OVERSHELL_STATE_DIR="$folder/state";OVERSHELL_WT_SETTINGS="$folder/profiles.json";
    OVERSHELL_SELFTEST_INSTANCE=$name;OVERSHELL_TRACE_AGENTS='1';OC_FIXTURE=$folder;TEMP=$folder;TMP=$folder}
$desktop=[OverShellSelfTest.Desktop]::Create($name)
Write-Host "Private desktop evidence: $folder"
$process=$null
try {
    $child=[OverShellSelfTest.Desktop]::Start($name,$exe,@('--no-detach','--host',$name,'--fresh'),$envs)
    $process=[Diagnostics.Process]::GetProcessById($child)
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalSeconds -lt 25 -and !$process.HasExited) {
        if (Test-Path "$folder/fail") { throw [IO.File]::ReadAllText("$folder/fail") }
        if (Test-Path "$folder/pass") {
            Copy-Item "$folder/native.png" "$root/artifacts/native.png" -Force
            Write-Host 'PASS: OverShell private desktop, native WPF popup, retained focus, mouse selection and PowerShell execution boundary'
            return
        }
        Start-Sleep -Milliseconds 120
    }
    throw 'Native verification did not reach the completion marker.'
} finally {
    if ($process -and !$process.HasExited) {
        [void][OverShellSelfTest.Desktop]::CloseWindows($name,$child,@())
        if (!$process.WaitForExit(7000)) { $process.Kill($true) }
    }
    [OverShellSelfTest.Desktop]::Close($desktop)
}
