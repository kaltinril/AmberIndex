using System.IO;

namespace AmberIndex.Cli.Tests.Support;

/// <summary>One run of the tool in process: its exit code and everything it wrote to each stream.</summary>
internal sealed record CliResult(int ExitCode, string Stdout, string Stderr);

internal static class Tool
{
    public static CliResult Run(InMemoryFiles files, params string[] args)
    {
        // "\n" on every OS, so expected output is written once.
        using var stdout = new StringWriter { NewLine = "\n" };
        using var stderr = new StringWriter { NewLine = "\n" };
        var exitCode = CliApp.Run(args, stdout, stderr, files);
        return new CliResult(exitCode, stdout.ToString(), stderr.ToString());
    }
}
