<#
.SYNOPSIS
    Packs AmberIndex and builds and runs the consumer spike against that package (Phase 08, T08.6.1).

.DESCRIPTION
    The core goes to a new temporary feed; samples/PackageSpike is restored from that feed alone (a NuGet config of its
    own) into a temporary packages folder, so it uses the package as a consumer does and an earlier pack of the same
    version is never reused. The script fails unless the spike prints "Package spike OK". The temporary folder is
    removed at the end.

    Runs on PowerShell 7 (pwsh) on Windows, Linux and macOS. Locally:
      pwsh eng/Test-PackageSpike.ps1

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
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('amberindex-package-spike-' + [guid]::NewGuid().ToString('N'))

try {
    $feed = New-LocalPackageFeed $work $Configuration @((Join-Path $root (Join-Path 'src' (Join-Path 'AmberIndex' 'AmberIndex.csproj'))))
    $spike = Join-Path $root (Join-Path 'samples' (Join-Path 'PackageSpike' 'AmberIndex.Samples.PackageSpike.csproj'))
    Write-Host (Invoke-PackageConsumer $spike $feed $Configuration 'Package spike OK')
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
