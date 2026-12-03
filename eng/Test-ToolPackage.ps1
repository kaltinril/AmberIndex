<#
.SYNOPSIS
    Installs the AmberIndex.Cli .NET tool package from a local folder and runs the installed amberindex command (T12.4.1).

.DESCRIPTION
    Without -PackageFolder the script packs tools/AmberIndex.Cli into a new temporary feed; with it, it installs the
    package already in that folder (the release workflow passes its pack output). The tool is installed with
    `dotnet tool install --tool-path` into a temporary folder, from a NuGet config naming that folder alone (so
    nuget.org, the machine's sources and package source mapping play no part), with a temporary global packages folder
    (so an earlier pack of the same version is never reused). The version is <Version> in Directory.Build.props. It
    fails unless the command is installed as `amberindex`, `amberindex --help` exits 0 and prints the usage, and
    `amberindex check` on docs/articles/examples/game.tokens.json exits 0 with its clean summary; then it prints
    "Tool package smoke OK". The temporary folder is removed at the end.

    Runs on PowerShell 7 (pwsh) on Windows, Linux and macOS. Locally:
      pwsh eng/Test-ToolPackage.ps1

.PARAMETER PackageFolder
    A folder that already holds AmberIndex.Cli.<Version>.nupkg; when omitted, the script packs one.

.PARAMETER Configuration
    The build configuration to pack; Release by default. Ignored with -PackageFolder.
#>
[CmdletBinding()]
param(
    [string] $PackageFolder,
    [string] $Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'LocalPackageFeed.ps1')

$root = Split-Path -Parent $PSScriptRoot
$props = @(Select-Xml -Path (Join-Path $root 'Directory.Build.props') -XPath '/Project/PropertyGroup/Version')
if ($props.Count -ne 1) {
    throw "Expected exactly one <Version> in Directory.Build.props but found $($props.Count)."
}
$version = $props[0].Node.InnerText.Trim()

$work = Join-Path ([System.IO.Path]::GetTempPath()) ('amberindex-tool-package-' + [guid]::NewGuid().ToString('N'))

try {
    if ($PackageFolder) {
        $folder = (Resolve-Path -LiteralPath $PackageFolder).Path
        $package = Join-Path $folder "AmberIndex.Cli.$version.nupkg"
        if (-not (Test-Path -LiteralPath $package)) {
            throw "$package does not exist."
        }
        New-Item -ItemType Directory -Path $work | Out-Null
        $config = Join-Path $work 'nuget.config'
        $configText = '<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear /><add key="feed" value="{0}" /></packageSources><packageSourceMapping><clear /></packageSourceMapping></configuration>'
        [System.IO.File]::WriteAllText($config, ($configText -f [System.Security.SecurityElement]::Escape($folder)))
    }
    else {
        $feed = New-LocalPackageFeed $work $Configuration @((Join-Path $root (Join-Path 'tools' (Join-Path 'AmberIndex.Cli' 'AmberIndex.Cli.csproj'))))
        $config = $feed.Config
    }

    $toolPath = Join-Path $work 'tool'
    $previousPackages = $env:NUGET_PACKAGES
    $env:NUGET_PACKAGES = Join-Path $work 'nuget-packages'
    try {
        Invoke-Dotnet @('tool', 'install', 'AmberIndex.Cli', '--version', $version, '--tool-path', $toolPath, '--configfile', $config)
    }
    finally {
        $env:NUGET_PACKAGES = $previousPackages
    }

    $command = Join-Path $toolPath 'amberindex'
    if ([System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT) {
        $command += '.exe'
    }
    if (-not (Test-Path -LiteralPath $command)) {
        throw "The tool did not install the command $command."
    }

    $help = (& $command --help 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0 -or -not $help.Contains('Usage: amberindex <command> [options]')) {
        throw "amberindex --help exited $LASTEXITCODE and printed: $help"
    }

    $example = Join-Path $root (Join-Path 'docs' (Join-Path 'articles' (Join-Path 'examples' 'game.tokens.json')))
    $check = (& $command check $example 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0 -or -not $check.Contains('1 file checked: 0 errors, 0 warnings')) {
        throw "amberindex check exited $LASTEXITCODE and printed: $check"
    }

    Write-Host "amberindex $version installed from a local feed: --help and check ran."
    Write-Host 'Tool package smoke OK'
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
