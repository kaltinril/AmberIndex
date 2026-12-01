<#
.SYNOPSIS
    Fails unless a package's dependency groups are exactly the allowed ones (T16.2.1, T20.3.1).

.DESCRIPTION
    The core may depend on nothing beyond the .NET base library, plus the System.Text.Json package on
    netstandard2.0 (project_decisions.md, Platforms and targets); AmberIndex.Reflection may depend on the
    core alone (Phase 20). This script reads the nuspec inside a packed .nupkg, picks the allowed groups by
    its package ID, and fails unless:
      - the dependency groups are exactly the allowed ones: for AmberIndex, net10.0 (empty) and
        .NETStandard2.0 (System.Text.Json only); for AmberIndex.Reflection, net10.0 and .NETStandard2.0
        (AmberIndex only);
      - there are no ungrouped dependencies, framework assemblies or framework references;
      - AmberIndex's System.Text.Json dependency is major version 10 or lower. net8.0 and net9.0 consumers get the
        netstandard2.0 asset and this dependency, and System.Text.Json 11.0.0 and its dependencies warn "doesn't support
        net8.0" (and net9.0), which fails a consumer built with warnings as errors (project_facts.md, Stack).
    A new PackageReference without PrivateAssets="all", a new target framework or a dropped one all fail it,
    and so does a package ID the check does not know.

    Runs on PowerShell 7 (pwsh) on Windows, Linux and macOS, and on Windows PowerShell 5.1; it needs no
    tool beyond the .NET class library. Locally, one package per folder:
      dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o artifacts/pack-check
      pwsh eng/Test-PackageDependencies.ps1 artifacts/pack-check
      dotnet pack src/AmberIndex.Reflection/AmberIndex.Reflection.csproj -c Release -o artifacts/pack-check-reflection
      pwsh eng/Test-PackageDependencies.ps1 artifacts/pack-check-reflection

.PARAMETER Path
    A .nupkg file, a directory holding exactly one AmberIndex .nupkg (the .snupkg is ignored), or a bare
    .nuspec file (useful for testing the check itself).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string] $Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The allowed dependency groups per package ID: target framework -> package IDs. Change this only with the
# owner (project_decisions.md, Platforms and targets). Framework names and package IDs compare
# case-insensitively, as NuGet treats them.
$allowedByPackage = @{
    'AmberIndex'            = [ordered]@{
        'net10.0'         = @()
        '.NETStandard2.0' = @('System.Text.Json')
    }
    'AmberIndex.Reflection' = [ordered]@{
        'net10.0'         = @('AmberIndex')
        '.NETStandard2.0' = @('AmberIndex')
    }
}

# The highest major version allowed for a dependency, per package ID. System.Text.Json 11 dropped net8.0 and net9.0, the
# frameworks that get the core's netstandard2.0 asset; 8.0.x, 9.0.x and 10.0.x build clean there (project_facts.md, Stack).
$maxMajorByPackage = @{
    'AmberIndex' = @{ 'System.Text.Json' = 10 }
}

function Read-NuspecText([string] $packagePath) {
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop
    }
    catch {
        Add-Type -AssemblyName System.IO.Compression
    }

    $zip = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
    try {
        $entries = @($zip.Entries | Where-Object { $_.FullName -notmatch '[/\\]' -and $_.FullName -like '*.nuspec' })
        if ($entries.Count -ne 1) {
            throw "Expected exactly one .nuspec at the root of '$packagePath' but found $($entries.Count)."
        }

        $reader = New-Object System.IO.StreamReader($entries[0].Open())
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally {
        $zip.Dispose()
    }
}

if (-not (Test-Path -LiteralPath $Path)) {
    throw "Path '$Path' does not exist."
}

$resolved = (Resolve-Path -LiteralPath $Path).ProviderPath
if (Test-Path -LiteralPath $resolved -PathType Container) {
    $packages = @(Get-ChildItem -LiteralPath $resolved -File -Filter 'AmberIndex.*.nupkg' |
        Where-Object { $_.Name -notlike '*.symbols.nupkg' })
    if ($packages.Count -ne 1) {
        throw "Expected exactly one AmberIndex .nupkg in '$resolved' but found $($packages.Count)."
    }
    $resolved = $packages[0].FullName
}

if ($resolved -like '*.nuspec') {
    $nuspecText = [System.IO.File]::ReadAllText($resolved)
}
else {
    $nuspecText = Read-NuspecText $resolved
}

$nuspec = New-Object System.Xml.XmlDocument
$nuspec.LoadXml($nuspecText)

# local-name() keeps the check independent of the nuspec schema namespace NuGet writes. Every
# SelectNodes result is wrapped in @() so zero or one match is still an array.
$problems = New-Object System.Collections.Generic.List[string]
$metadata = @($nuspec.SelectNodes("/*[local-name()='package']/*[local-name()='metadata']"))
if ($metadata.Count -ne 1) {
    throw "The nuspec in '$resolved' has no <metadata> element."
}
$metadata = $metadata[0]

$idNodes = @($metadata.SelectNodes("*[local-name()='id']"))
$packageId = if ($idNodes.Count -eq 1) { $idNodes[0].InnerText.Trim() } else { '' }
$knownIds = @($allowedByPackage.Keys | Where-Object { [string]::Equals($_, $packageId, [System.StringComparison]::OrdinalIgnoreCase) })
if ($knownIds.Count -ne 1) {
    throw "The nuspec in '$resolved' is for package '$packageId', which this check does not know; known: $(@($allowedByPackage.Keys) -join ', ')."
}
$allowed = $allowedByPackage[$knownIds[0]]
$maxMajor = if ($maxMajorByPackage.ContainsKey($knownIds[0])) { $maxMajorByPackage[$knownIds[0]] } else { @{} }
Write-Host "Package '$packageId'"

foreach ($forbidden in @('frameworkAssemblies', 'frameworkReferences')) {
    if (@($metadata.SelectNodes("*[local-name()='$forbidden']")).Count -gt 0) {
        $problems.Add("The package declares <$forbidden>; no AmberIndex package adds framework dependencies.")
    }
}

$dependencies = @($metadata.SelectNodes("*[local-name()='dependencies']"))
$ungrouped = @()
$groups = @()
foreach ($dependencyList in $dependencies) {
    $ungrouped += @($dependencyList.SelectNodes("*[local-name()='dependency']"))
    $groups += @($dependencyList.SelectNodes("*[local-name()='group']"))
}

foreach ($dependency in $ungrouped) {
    $problems.Add("Ungrouped dependency '$($dependency.GetAttribute('id'))'; every dependency must sit in a target framework group.")
}

$seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
foreach ($group in $groups) {
    $framework = $group.GetAttribute('targetFramework')
    $dependencyNodes = @($group.SelectNodes("*[local-name()='dependency']"))
    $ids = @($dependencyNodes | ForEach-Object { $_.GetAttribute('id') })
    foreach ($node in $dependencyNodes) {
        $limitKey = @($maxMajor.Keys | Where-Object { [string]::Equals($_, $node.GetAttribute('id'), [System.StringComparison]::OrdinalIgnoreCase) })
        if ($limitKey.Count -eq 0) { continue }

        # A nuspec version is a minimum ("10.0.15") or a range ("[10.0.15, )"); its lower bound is what NuGet resolves.
        $version = $node.GetAttribute('version')
        $lower = $version.Trim().TrimStart('[', '(').Split(',')[0].Trim()
        $major = 0
        if (-not [int]::TryParse($lower.Split('.')[0], [ref] $major)) {
            $problems.Add("Dependency group '$framework' lists '$($node.GetAttribute('id'))' with version '$version', which has no readable major version.")
        }
        elseif ($major -gt $maxMajor[$limitKey[0]]) {
            $problems.Add("Dependency group '$framework' depends on '$($node.GetAttribute('id'))' $version; the highest allowed major version is $($maxMajor[$limitKey[0]]), because later versions warn on the net8.0 and net9.0 consumers that get this asset.")
        }
    }
    $shown = if ($ids.Count -eq 0) { '(none)' } else { $ids -join ', ' }
    Write-Host "Dependency group '$framework': $shown"

    if (-not $seen.Add($framework)) {
        $problems.Add("Dependency group '$framework' appears more than once.")
        continue
    }

    $allowedKey = @($allowed.Keys | Where-Object { [string]::Equals($_, $framework, [System.StringComparison]::OrdinalIgnoreCase) })
    if ($allowedKey.Count -eq 0) {
        $problems.Add("Unexpected dependency group '$framework'; allowed groups: $(@($allowed.Keys) -join ', ').")
        continue
    }

    $expectedIds = @($allowed[$allowedKey[0]])
    foreach ($id in $ids) {
        if (@($expectedIds | Where-Object { [string]::Equals($_, $id, [System.StringComparison]::OrdinalIgnoreCase) }).Count -eq 0) {
            $problems.Add("Dependency group '$framework' has unexpected dependency '$id'; allowed: $(if ($expectedIds.Count -eq 0) { '(none)' } else { $expectedIds -join ', ' }).")
        }
    }
    foreach ($id in $expectedIds) {
        $found = @($ids | Where-Object { [string]::Equals($_, $id, [System.StringComparison]::OrdinalIgnoreCase) })
        if ($found.Count -ne 1) {
            $problems.Add("Dependency group '$framework' must list '$id' exactly once but lists it $($found.Count) times.")
        }
    }
}

foreach ($framework in $allowed.Keys) {
    if (-not $seen.Contains($framework)) {
        $problems.Add("Missing dependency group '$framework'.")
    }
}

if ($problems.Count -gt 0) {
    foreach ($problem in $problems) {
        if ($env:GITHUB_ACTIONS -eq 'true') {
            Write-Host "::error title=Package dependency check::$problem"
        }
        else {
            Write-Host "ERROR: $problem"
        }
    }
    Write-Host "Package dependency check FAILED for '$resolved' ($($problems.Count) problem(s))."
    exit 1
}

Write-Host "Package dependency check passed for '$resolved'."
exit 0
