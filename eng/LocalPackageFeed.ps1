<#
.SYNOPSIS
    Shared by the package checks (Test-GeneratorPackage.ps1, Test-PackageSpike.ps1): pack projects into a temporary feed
    and build and run a consumer restored from that feed alone. Dot-source it; it defines functions and runs nothing.
#>

Set-StrictMode -Version Latest

function Invoke-Dotnet([string[]] $arguments) {
    # To the host, not the pipeline, so a function that calls this returns only its own result.
    & dotnet @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

# Packs each project into <work>/feed and writes <work>/nuget.config naming that feed alone, so the machine's sources and
# package source mapping play no part. Restores go to <work>/packages, so an earlier pack of the same version is never
# reused from the global packages folder.
function New-LocalPackageFeed([string] $work, [string] $configuration, [string[]] $projects) {
    $feed = Join-Path $work 'feed'
    $packages = Join-Path $work 'packages'
    New-Item -ItemType Directory -Path $feed, $packages | Out-Null
    foreach ($project in $projects) {
        Invoke-Dotnet @('pack', $project, '-c', $configuration, '-o', $feed)
    }

    $config = Join-Path $work 'nuget.config'
    $configText = '<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear /><add key="feed" value="{0}" /></packageSources><packageSourceMapping><clear /></packageSourceMapping></configuration>'
    [System.IO.File]::WriteAllText($config, ($configText -f [System.Security.SecurityElement]::Escape($feed)))
    return [pscustomobject]@{ Feed = $feed; Config = $config; Packages = $packages }
}

# Restores a consumer project from the feed alone, builds it, runs it, and fails unless it exits 0 and prints the
# expected text. Returns what it printed.
function Invoke-PackageConsumer([string] $project, $feed, [string] $configuration, [string] $expected) {
    Invoke-Dotnet @('restore', $project, '--force', '--configfile', $feed.Config, '--packages', $feed.Packages)
    Invoke-Dotnet @('build', $project, '-c', $configuration, '--no-restore')
    $output = & dotnet run --project $project -c $configuration --no-build
    if ($LASTEXITCODE -ne 0 -or -not ($output -match [regex]::Escape($expected))) {
        throw "$project failed: $output"
    }

    return $output
}
