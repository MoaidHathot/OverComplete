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
$long = 'src/Features/Operations and Reporting/BackOfficeHost/Northwind.Reporting.Pipeline.Worker'
foreach ($n in 0..13) {
    $path = "$folder/$long$($n.ToString('00')).csproj"
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    $about = "Processes jobs from queue $($n.ToString('00'))."
    if ($n % 2) { $about += ' This is a long project description that will overflow the details pane.' * 9 }
    [IO.File]::WriteAllText($path, @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><Description>$about</Description></PropertyGroup>
  <ItemGroup><ProjectReference Include="Core.csproj"/><PackageReference Include="Quartz"/></ItemGroup>
</Project>
"@)
}
[IO.File]::WriteAllText("$folder/Makefile", @'
##@ Development
dev: ## Start the stack with hot reload
dev-down: ## Stop the stack
lint: ## Run the linters
##@ Tests
test: ## Run unit tests
test-e2e: ## Run end-to-end tests
##@ Release
build: ## Build the production image
deploy: ## Deploy to production
'@)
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
$fixture = @{name='ocfixture'; commands=@{
    build=@{about='Build the application'}; format=@{about='Format source files'}
    release=@{about='Package a new **preview** in `artifacts`'; example='ocfixture release'}
    test=@{about='Run the regression suite. ' * 28}
}}
[IO.File]::WriteAllText("$folder/specs/ocfixture.json", ($fixture | ConvertTo-Json -Depth 4))
$code = @'
$ErrorActionPreference='Stop'
try {
    $env:OVERCOMPLETE_HOME='__temp__'
    Set-Location -LiteralPath $env:OVERCOMPLETE_HOME
    Set-PSReadLineOption -HistorySaveStyle SaveNothing -HistorySavePath "$env:OVERCOMPLETE_HOME/history.txt"
    Set-PSReadLineKeyHandler -Chord F6 -Function CancelLine
    function global:prompt { 'test> ' }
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
    while ($clock.Elapsed.TotalSeconds -lt 40 -and !$process.HasExited) {
        if (Test-Path "$folder/fail") { throw [IO.File]::ReadAllText("$folder/fail") }
        if (Test-Path "$folder/pass") {
            Copy-Item "$folder/native*.png" "$root/artifacts/" -Force
            Write-Host 'PASS: OverShell focus, mouse acceptance, execution boundary, stable project navigation, Clean groups and F1 scrolling'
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
