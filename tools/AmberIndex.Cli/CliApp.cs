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
          set <path> <value> <file>...          Set a token's value, as JSON, in the file that writes
                                                it last
          rename <path> <name> <file>...        Rename a token or group; every reference follows
          move <path> <group> <file>...         Move a token or group into a group ("" for the root);
                                                every reference follows

        list, get, set, rename and move read their files as one layer stack: a later file
        overrides an earlier one. An edit writes each file it changes and prints its name;
        a refused edit writes nothing. A file name may hold * and ?, which match the files
        of its folder when no file has that name.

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
          1  check found errors, diff found differences, get found no value, or an edit
             was refused
          2  bad usage, or a file could not be read or written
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
            stderr.WriteLine("amberindex: " + TerminalText.Escape(error!));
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
            "diff" => DiffCommand.Run(line, stdout, stderr, files),
            _ => EditCommand.Run(line, stdout, stderr, files),
        };
    }
}
