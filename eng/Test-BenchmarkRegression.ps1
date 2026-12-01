<#
.SYNOPSIS
    Compares a benchmark run with the recorded baseline and fails on a regression beyond the stated tolerance (T14.4.1).

.DESCRIPTION
    Reads the BenchmarkDotNet full JSON reports of a run (--exporters json) and compares each benchmark with
    benchmarks/regression-baseline.json. It compares allocated bytes per operation only, which are deterministic: a
    benchmark fails when it allocates more than the baseline times AllocationTolerance plus 64 bytes, and one whose
    baseline is zero (the per-frame reads) fails on any byte. Times are not compared: short-job timings on a shared
    runner are too noisy for a gate (a time ratio check with a 1.5x tolerance was removed for that reason).
    A benchmark in the baseline that the run lacks fails the check; a new one is reported and passes.

    Runs on PowerShell 7 (pwsh) on Windows, Linux and macOS, as a /release step and on demand (also the manual
    Benchmarks workflow, .github/workflows/benchmarks.yml). The run and the check:
      dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*.ReadBenchmarks.*' '*.ResolveBenchmarks.*' '*.EditBenchmarks.*' '*.ReloadBenchmarks.*' '*.LoadBenchmarks.*' --job short --exporters json --artifacts artifacts/benchmarks
      pwsh eng/Test-BenchmarkRegression.ps1 artifacts/benchmarks/results

.PARAMETER Results
    The BenchmarkDotNet results directory holding the *-report-full*.json files.

.PARAMETER Baseline
    The baseline file; benchmarks/regression-baseline.json by default.

.PARAMETER Update
    Writes the run as the new baseline instead of comparing. Do it only for a change that is meant to cost more (or
    after an optimization), and commit the file with that change.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string] $Results,

    [string] $Baseline = (Join-Path (Join-Path $PSScriptRoot '..') (Join-Path 'benchmarks' 'regression-baseline.json')),

    [switch] $Update
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$allocationTolerance = 1.10
$allocationSlackBytes = 64

$files = @(Get-ChildItem -Path $Results -Filter '*-report-full*.json' -File)
if ($files.Count -eq 0) {
    throw "No BenchmarkDotNet full JSON report in '$Results'. Run the benchmarks with --exporters json."
}

# Every benchmark of the run, keyed by Class.Method(Parameters).
$run = [ordered]@{}
foreach ($file in $files) {
    $report = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    foreach ($benchmark in $report.Benchmarks) {
        if ($null -eq $benchmark.Statistics) {
            throw "$($benchmark.FullName) has no statistics: it failed in this run."
        }

        $parameters = if ([string]::IsNullOrEmpty($benchmark.Parameters)) { '' } else { "($($benchmark.Parameters))" }
        $key = "$($benchmark.Type).$($benchmark.Method)$parameters"
        $run[$key] = [pscustomobject]@{
            Type       = $benchmark.Type
            Method     = $benchmark.Method
            Parameters = $parameters
            Allocated  = [long] $benchmark.Memory.BytesAllocatedPerOperation
        }
    }
}

if ($Update) {
    $entries = [ordered]@{}
    foreach ($key in $run.Keys) {
        $entries[$key] = [ordered]@{
            allocatedBytes = $run[$key].Allocated
        }
    }

    $document = [ordered]@{
        note       = 'Written by eng/Test-BenchmarkRegression.ps1 -Update from a net10.0 --job short run; see benchmarks/README.md, Regression check.'
        benchmarks = $entries
    }
    $document | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $Baseline -Encoding utf8NoBOM
    Write-Host "Wrote $($entries.Count) benchmarks to $Baseline."
    exit 0
}

$recorded = (Get-Content -LiteralPath $Baseline -Raw | ConvertFrom-Json).benchmarks
$failures = [System.Collections.Generic.List[string]]::new()
foreach ($property in $recorded.PSObject.Properties) {
    $key = $property.Name
    $expected = $property.Value
    if (-not $run.Contains($key)) {
        $failures.Add("$key is in the baseline but not in this run.")
        continue
    }

    $actual = $run[$key]
    $allowed = if ($expected.allocatedBytes -eq 0) { 0 } else { [long]($expected.allocatedBytes * $allocationTolerance) + $allocationSlackBytes }
    if ($actual.Allocated -gt $allowed) {
        $failures.Add("$key allocates $($actual.Allocated) B per operation; the baseline is $($expected.allocatedBytes) B (allowed $allowed B).")
    }
}

foreach ($key in $run.Keys) {
    if (-not $recorded.PSObject.Properties[$key]) {
        Write-Host "New benchmark, not in the baseline: $key"
    }
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "REGRESSION: $_" }
    throw "$($failures.Count) benchmark regression(s) beyond the tolerance (allocation x$allocationTolerance + $allocationSlackBytes B)."
}

Write-Host "No regression: $($recorded.PSObject.Properties.Name.Count) benchmarks within allocation x$allocationTolerance + $allocationSlackBytes B."
