<#
.SYNOPSIS
    Packs AmberIndex and AmberIndex.Generators, checks the generator package's layout, and builds and runs a consumer of
    it (T09.5.1).

.DESCRIPTION
    Both packages go to a new temporary feed. The script fails unless the generator package holds:
      - analyzers/dotnet/roslyn4.4/cs: the default build, the core and System.Text.Json with its dependencies, and none
        of the compiler's own assemblies (Microsoft.CodeAnalysis*, System.Collections.Immutable,
        System.Reflection.Metadata, System.Text.Encoding.CodePages);
      - analyzers/dotnet/roslyn3.8/cs: the Unity build alone (it compiles the core in and uses the System.Text.Json
        Unity's compiler provides; phase-09 Decisions, T09.1.2);
      - buildTransitive/AmberIndex.Generators.props and .targets, and no lib folder;
      - a dependency on the AmberIndex package, which the generated code calls.
    Then it restores tests/AmberIndex.Generators.PackageSmoke from that feed alone (a NuGet config of its own, so the
    machine's sources and package source mapping play no part), into a temporary packages folder (so an earlier pack of
    the same version is never reused), runs it, and fails unless it prints
    "Generator package smoke OK". The temporary folder is removed at the end.

    Runs on PowerShell 7 (pwsh) on Windows, Linux and macOS. Locally:
      pwsh eng/Test-GeneratorPackage.ps1

.PARAMETER Configuration
    The build configuration to pack and run; Release by default.
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'LocalPackageFeed.ps1')

$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('amberindex-generator-package-' + [guid]::NewGuid().ToString('N'))

try {
    $feed = New-LocalPackageFeed $work $Configuration @(
        (Join-Path $root (Join-Path 'src' (Join-Path 'AmberIndex' 'AmberIndex.csproj'))),
        (Join-Path $root (Join-Path 'src' (Join-Path 'AmberIndex.Generators' 'AmberIndex.Generators.csproj'))))

    $package = @(Get-ChildItem -LiteralPath $feed.Feed -File -Filter 'AmberIndex.Generators.*.nupkg' | Where-Object { $_.Name -notlike '*.symbols.nupkg' })
    if ($package.Count -ne 1) {
        throw "Expected exactly one AmberIndex.Generators .nupkg in '$($feed.Feed)' but found $($package.Count)."
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($package[0].FullName)
    try {
        $entries = @($zip.Entries | ForEach-Object { $_.FullName })
        $nuspecEntry = @($zip.Entries | Where-Object { $_.FullName -notmatch '/' -and $_.FullName -like '*.nuspec' })[0]
        $reader = New-Object System.IO.StreamReader($nuspecEntry.Open())
        try { $nuspec = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally {
        $zip.Dispose()
    }

    $problems = New-Object System.Collections.Generic.List[string]
    $modern = 'analyzers/dotnet/roslyn4.4/cs/'
    $unity = 'analyzers/dotnet/roslyn3.8/cs/'
    foreach ($required in @("$($modern)AmberIndex.Generators.dll", "$($modern)AmberIndex.dll", "$($modern)System.Text.Json.dll",
            "$($unity)AmberIndex.Generators.dll", 'buildTransitive/AmberIndex.Generators.props', 'buildTransitive/AmberIndex.Generators.targets')) {
        if ($entries -notcontains $required) {
            $problems.Add("Missing $required.")
        }
    }

    foreach ($entry in $entries) {
        if ($entry -like 'lib/*') {
            $problems.Add("Unexpected $entry; the generator is an analyzer, never a library reference.")
        }
        elseif ($entry -like "$($modern)*" -and $entry -match '/(Microsoft\.CodeAnalysis[^/]*|System\.Collections\.Immutable|System\.Reflection\.Metadata|System\.Text\.Encoding\.CodePages)\.dll$') {
            $problems.Add("Unexpected $entry; the compiler provides its own.")
        }
        elseif ($entry -like "$($unity)*" -and $entry -ne "$($unity)AmberIndex.Generators.dll") {
            $problems.Add("Unexpected $entry; the Unity build ships alone.")
        }
    }

    $dependencies = @($nuspec.SelectNodes("//*[local-name()='dependency']") | ForEach-Object { $_.GetAttribute('id') })
    if ($dependencies -notcontains 'AmberIndex') {
        $problems.Add('The package does not depend on AmberIndex, which the generated code calls.')
    }

    if ($problems.Count -gt 0) {
        $problems | ForEach-Object { Write-Host $_ }
        throw "The generator package is wrong in $($problems.Count) way(s)."
    }

    Write-Host "Layout OK: $($entries.Count) entries."

    $smoke = Join-Path $root (Join-Path 'tests' (Join-Path 'AmberIndex.Generators.PackageSmoke' 'AmberIndex.Generators.PackageSmoke.csproj'))
    Write-Host (Invoke-PackageConsumer $smoke $feed $Configuration 'Generator package smoke OK')
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
