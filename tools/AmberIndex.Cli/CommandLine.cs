using System;
using System.Collections.Generic;

namespace AmberIndex.Cli;

/// <summary>One file named on the command line: positionally, or after <c>--layer</c>.</summary>
internal readonly record struct Operand(string Text, bool IsLayer);

/// <summary>The parsed arguments of one run. Parsed by hand, so nothing is bound by reflection.</summary>
internal sealed class CommandLine
{
    private static readonly string[] Commands = ["check", "list", "get", "diff", "set", "rename", "move"];

    private CommandLine(string command) => Command = command;

    public string Command { get; }

    /// <summary>Gets the positional arguments and <c>--layer</c> files, in the order given; <see cref="Split"/> tells them apart.</summary>
    public List<Operand> Operands { get; } = [];

    public List<string> From { get; } = [];

    public List<string> To { get; } = [];

    public string? Type { get; private set; }

    public bool Json { get; private set; }

    public bool Strict { get; private set; }

    public bool Help { get; private set; }

    /// <summary>Parses the arguments after the program name.</summary>
    /// <returns>The parsed command line, or null with <paramref name="error"/> saying what is wrong.</returns>
    public static CommandLine? Parse(string[] args, out string? error)
    {
        error = null;
        if (args[0] is "--help" or "-h" or "help")
        {
            return new CommandLine("help") { Help = true };
        }

        if (Array.IndexOf(Commands, args[0]) < 0)
        {
            error = "unknown command '" + args[0] + "'";
            return null;
        }

        var line = new CommandLine(args[0]);
        var optionsEnded = false;
        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            // A negative number, such as set's value -0.5, is an argument, not an option.
            if (optionsEnded || arg.Length < 2 || arg[0] != '-' || char.IsAsciiDigit(arg[1]))
            {
                line.Operands.Add(new Operand(arg, IsLayer: false));
                continue;
            }

            switch (arg)
            {
                case "--":
                    optionsEnded = true;
                    continue;
                case "--help" or "-h":
                    line.Help = true;
                    return line;
                case "--json":
                    line.Json = true;
                    continue;
                case "--strict":
                    line.Strict = true;
                    continue;
                case "--type" or "--layer" or "--from" or "--to":
                    break;
                default:
                    error = "unknown option '" + arg + "'";
                    return null;
            }

            if (!line.Takes(arg))
            {
                error = line.Command + " does not take " + arg;
                return null;
            }

            if (++i == args.Length)
            {
                error = arg + " needs a value";
                return null;
            }

            switch (arg)
            {
                case "--type":
                    line.Type = args[i];
                    break;
                case "--layer":
                    line.Operands.Add(new Operand(args[i], IsLayer: true));
                    break;
                case "--from":
                    line.From.Add(args[i]);
                    break;
                default:
                    line.To.Add(args[i]);
                    break;
            }
        }

        error = line.Validate();
        return error is null ? line : null;
    }

    /// <summary>
    /// Splits the operands into the command's own arguments (get's token path; set's path and value, rename's path and new
    /// name, move's path and group path), the first positional ones, and the files, in the order given.
    /// </summary>
    public void Split(out string[] arguments, out string[] files)
    {
        var count = ArgumentCount;
        var taken = new List<string>(count);
        var rest = new List<string>();
        foreach (var operand in Operands)
        {
            (taken.Count < count && !operand.IsLayer ? taken : rest).Add(operand.Text);
        }

        arguments = [.. taken];
        files = [.. rest];
    }

    private int ArgumentCount => Command switch
    {
        "get" => 1,
        "set" or "rename" or "move" => 2,
        _ => 0,
    };

    private bool Takes(string option) => option switch
    {
        "--type" => Command == "list",
        "--layer" => Command != "diff",
        _ => Command == "diff",
    };

    private string? Validate()
    {
        switch (Command)
        {
            case "get":
                if (!Operands.Exists(operand => !operand.IsLayer))
                {
                    return "get needs a token path";
                }

                return Operands.Count < 2 ? "get needs at least one file" : null;
            case "set" or "rename" or "move":
                if (Operands.FindAll(operand => !operand.IsLayer).Count < 2)
                {
                    return Command + " needs a token path and " + (Command == "set" ? "a value" : Command == "rename" ? "a new name" : "a group path");
                }

                return Operands.Count < 3 ? Command + " needs at least one file" : null;
            case "diff":
                var pair = Operands.Count == 2 && From.Count == 0 && To.Count == 0;
                var stacks = Operands.Count == 0 && From.Count > 0 && To.Count > 0;
                return pair || stacks ? null : "diff needs two files, or --from and --to";
            default:
                return Operands.Count == 0 ? Command + " needs at least one file" : null;
        }
    }
}
