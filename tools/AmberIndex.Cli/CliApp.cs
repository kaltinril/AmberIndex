using System.IO;

namespace AmberIndex.Cli;

/// <summary>The tool's entry point: parses the arguments, runs one command and returns its exit code.</summary>
internal static class CliApp
{
    private const string Usage = """
        Usage: amberindex <command> [options]

        Commands:
          check <file>... [--layer <file>]...   Print every error and warning: each <file> on its own,
                                                the --layer files as one stack
          list <file>... [--type <type>]        Print each token's path and type
          get <path> <file>...                  Print a token's resolved value
          diff <a> <b>                          Print the tokens whose resolved values differ
          diff --from <file>... --to <file>...  The same between two layer stacks

        list and get read their files as one layer stack: a later file overrides an earlier one.

        Options:
          --layer <file>  Add a file to the stack (repeatable; positional files are layers too)
          --from <file>   diff: add a file to the first stack (repeatable)
          --to <file>     diff: add a file to the second stack (repeatable)
          --type <type>   list: only tokens of this type, such as number or color
          --json          Print one JSON document to stdout; messages go to stderr
          --strict        Reject anything outside the DTCG format, such as comments
          -h, --help      Print this help

        Exit codes:
          0  success: check found no errors, diff found no differences
          1  check found errors, diff found differences, or get found no value
          2  bad usage, or a file could not be read
        """;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        if (args.Length == 0)
        {
            stderr.WriteLine(Usage);
            return 2;
        }

        if (CommandLine.Parse(args, out var error) is not { } line)
        {
            stderr.WriteLine("amberindex: " + error);
            stderr.WriteLine("Run 'amberindex --help' for usage.");
            return 2;
        }

        if (line.Help)
        {
            stdout.WriteLine(Usage);
            return 0;
        }

        return line.Command switch
        {
            "check" => CheckCommand.Run(line, stdout, stderr, files),
            "list" => ListCommand.Run(line, stdout, stderr, files),
            "get" => GetCommand.Run(line, stdout, stderr, files),
            _ => DiffCommand.Run(line, stdout, stderr, files),
        };
    }
}
