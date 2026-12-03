using System;
using System.IO;
using System.Text;

namespace AmberIndex.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        // UTF-8 without a byte order mark whatever the console's code page, so piped JSON and values are readable anywhere.
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), encoding) { AutoFlush = true };
        using var stderr = new StreamWriter(Console.OpenStandardError(), encoding) { AutoFlush = true };
        return CliApp.Run(args, stdout, stderr, new DiskFileSource());
    }
}
