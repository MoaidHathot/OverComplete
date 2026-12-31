#requires -Version 7.4
[CmdletBinding()]
param([ValidateRange(50,10000)][int]$Iterations = 500, [double]$MaxP95Milliseconds = 20)
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/../artifacts/OverComplete/OverComplete.psd1"
$session = [OverComplete.Session]::new([OverComplete.Catalog]::Load("$PSScriptRoot/../specs"))
try {
    foreach ($line in 'dnx OverShell -- --up','git ch','dotnet build --configuration=Re','npm exec -- git sw') {
        $null = $session.Complete($line, $line.Length, $PWD.Path)
        $samples = foreach ($i in 1..$Iterations) {
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $rows = $session.Complete($line, $line.Length, $PWD.Path)
            $clock.Stop()
            if (!$rows.Count) { throw "No results for $line" }
            $clock.Elapsed.TotalMilliseconds
        }
        $sorted = $samples | Sort-Object
        $p95 = $sorted[[int][Math]::Floor(.95 * ($Iterations - 1))]
        [pscustomobject]@{ Line=$line; Samples=$Iterations; MedianMs=$sorted[[int]($Iterations / 2)]; P95Ms=$p95 }
        if ($p95 -gt $MaxP95Milliseconds) { throw "Warm completion exceeded $MaxP95Milliseconds ms." }
    }
} finally { $session.Dispose() }
