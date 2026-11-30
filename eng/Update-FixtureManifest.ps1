<#
.SYNOPSIS
    Records the SHA-256 of every non-vendored test fixture in tests/AmberIndex.Tests/Fixtures/fixtures.sha256 (T03.1.3).

.DESCRIPTION
    The corpus-drift guard (tests/AmberIndex.Tests/RoundTrip/CorpusDriftTests.cs) fails, naming the fixture, when an
    embedded fixture's bytes no longer match this manifest, or when a fixture is new and unlisted. Tests never write the
    manifest; the author runs this script explicitly and commits the manifest with the fixture.

    By default the script only ADDS new fixtures. If an existing fixture's bytes changed, or a listed fixture is gone,
    it writes nothing and fails, listing them: that is exactly the drift the guard exists to catch (an editor that
    converted line endings, for example), so accepting it must be deliberate. Pass -AcceptChanges only after checking
    with git diff that the change is intended.

    Files skipped, matching the EmbeddedResource item in tests/AmberIndex.Tests/AmberIndex.Tests.csproj: README.md and
    .gitkeep in any folder, and the manifest itself. Vendored sets (the folders below, the same list as
    VendoredFixtures.Folders in tests/AmberIndex.Tests/Support/VendoredFixtures.cs) are skipped too: their bytes are
    checked against upstream git blob ids instead. Keep all three lists in sync; the guard fails if they disagree.

    Output is sha256sum format (lowercase hex, two spaces, path relative to Fixtures/ with '/' separators), sorted
    ordinally, UTF-8 without a BOM, LF line endings. So `sha256sum -c fixtures.sha256` run inside the Fixtures folder
    also verifies it. Runs on PowerShell 7 (pwsh) on Windows, Linux and macOS, and on Windows PowerShell 5.1.
      pwsh eng/Update-FixtureManifest.ps1
      pwsh eng/Update-FixtureManifest.ps1 -AcceptChanges

.PARAMETER AcceptChanges
    Also record new hashes for changed fixtures and drop entries for removed ones.
#>
[CmdletBinding()]
param(
    [switch] $AcceptChanges
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$vendoredFolders = @('dtcg-test-suite/', 'terrazzo/')
$skippedNames = @('README.md', '.gitkeep')

$repoRoot = Split-Path -Parent $PSScriptRoot
$fixturesDir = [System.IO.Path]::GetFullPath((Join-Path $repoRoot 'tests/AmberIndex.Tests/Fixtures'))
$manifestPath = Join-Path $fixturesDir 'fixtures.sha256'
$manifestName = 'fixtures.sha256'

if (-not (Test-Path -LiteralPath $fixturesDir -PathType Container)) {
    throw "Fixtures folder not found: $fixturesDir"
}

function Get-Sha256Hex([string] $path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash([System.IO.File]::ReadAllBytes($path))
    }
    finally {
        $sha.Dispose()
    }
    $hex = New-Object System.Text.StringBuilder ($hash.Length * 2)
    foreach ($b in $hash) {
        [void] $hex.Append($b.ToString('x2', [System.Globalization.CultureInfo]::InvariantCulture))
    }
    return $hex.ToString()
}

# Current fixtures on disk.
$current = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([System.StringComparer]::Ordinal)
foreach ($file in Get-ChildItem -LiteralPath $fixturesDir -Recurse -File -Force) {
    $relative = $file.FullName.Substring($fixturesDir.Length).TrimStart('\', '/').Replace('\', '/')
    if ($relative -ceq $manifestName) { continue }
    if ($skippedNames -ccontains $file.Name) { continue }
    $isVendored = $false
    foreach ($folder in $vendoredFolders) {
        if ($relative.StartsWith($folder, [System.StringComparison]::Ordinal)) { $isVendored = $true; break }
    }
    if ($isVendored) { continue }
    $current[$relative] = Get-Sha256Hex $file.FullName
}

# Recorded entries.
$recorded = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([System.StringComparer]::Ordinal)
if (Test-Path -LiteralPath $manifestPath -PathType Leaf) {
    $text = [System.IO.File]::ReadAllText($manifestPath, (New-Object System.Text.UTF8Encoding $false, $true))
    $lineNumber = 0
    foreach ($rawLine in $text.Split("`n")) {
        $lineNumber++
        $line = $rawLine.TrimEnd("`r")
        if ($line.Length -eq 0) { continue }
        if ($line -cnotmatch '^([0-9a-f]{64})  (.+)$') {
            throw "$manifestPath line ${lineNumber} is not '<64 lowercase hex digits>  <path>': '$line'"
        }
        $recorded[$Matches[2]] = $Matches[1]
    }
}

$added = @()
$changed = @()
$removed = @()
foreach ($name in $current.Keys) {
    if (-not $recorded.ContainsKey($name)) { $added += $name }
    elseif ($recorded[$name] -cne $current[$name]) { $changed += $name }
}
foreach ($name in $recorded.Keys) {
    if (-not $current.ContainsKey($name)) { $removed += $name }
}

if (($changed.Count -gt 0 -or $removed.Count -gt 0) -and -not $AcceptChanges) {
    $lines = @()
    foreach ($name in $changed) { $lines += "  changed: $name" }
    foreach ($name in $removed) { $lines += "  removed: $name" }
    Write-Host "These recorded fixtures no longer match the files on disk:"
    $lines | ForEach-Object { Write-Host $_ }
    Write-Host "Nothing was written. If an editor or formatter changed a fixture, restore it with"
    Write-Host "  git checkout -- tests/AmberIndex.Tests/Fixtures/<name>"
    Write-Host "If the change is deliberate (check git diff first), run"
    Write-Host "  pwsh eng/Update-FixtureManifest.ps1 -AcceptChanges"
    exit 1
}

$names = [string[]] @($current.Keys)
[System.Array]::Sort($names, [System.StringComparer]::Ordinal)
$builder = New-Object System.Text.StringBuilder
foreach ($name in $names) {
    [void] $builder.Append($current[$name]).Append('  ').Append($name).Append("`n")
}
$content = $builder.ToString()

$existing = $null
if (Test-Path -LiteralPath $manifestPath -PathType Leaf) {
    $existing = [System.IO.File]::ReadAllText($manifestPath, (New-Object System.Text.UTF8Encoding $false, $true))
}
if ($existing -ceq $content) {
    Write-Host "fixtures.sha256 is up to date ($($names.Count) fixtures)."
    exit 0
}

[System.IO.File]::WriteAllText($manifestPath, $content, (New-Object System.Text.UTF8Encoding $false))
foreach ($name in $added) { Write-Host "  added: $name" }
foreach ($name in $changed) { Write-Host "  changed: $name" }
foreach ($name in $removed) { Write-Host "  removed: $name" }
Write-Host "Wrote tests/AmberIndex.Tests/Fixtures/fixtures.sha256 ($($names.Count) fixtures). Commit it with the fixtures."
