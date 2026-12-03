using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AmberIndex.Cli;

/// <summary><c>amberindex check</c>: every problem, each positional file resolved alone and the <c>--layer</c> files as one stack.</summary>
internal static class CheckCommand
{
    public static int Run(CommandLine line, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        var alone = Inputs.Expand(line.Operands.Where(operand => !operand.IsLayer).Select(operand => operand.Text), files, stderr);
        var layers = Inputs.Expand(line.Operands.Where(operand => operand.IsLayer).Select(operand => operand.Text), files, stderr);
        if (alone is null || layers is null)
        {
            return 2;
        }

        var stacks = alone.Select(path => new[] { path }).ToList();
        if (layers.Length > 0)
        {
            stacks.Add(layers);
        }

        var paths = stacks.SelectMany(stack => stack).ToArray();
        if (Inputs.Read(paths, files, line.Strict, stderr) is not { } documents)
        {
            return 2;
        }

        var found = new List<(TokenError Error, string[] Paths)>();
        var next = 0;
        foreach (var stack in stacks)
        {
            var set = Inputs.Stack(documents.Skip(next).Take(stack.Length));
            next += stack.Length;
            found.AddRange(set.Errors.Select(error => (error, stack)));
        }

        if (line.Json)
        {
            JsonText.WriteDocument(stdout, writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("files");
                foreach (var path in paths)
                {
                    writer.WriteStringValue(path);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("errors");
                foreach (var (error, stack) in found)
                {
                    writer.WriteStartObject();
                    writer.WriteString("file", Inputs.FileOf(error, stack));
                    writer.WriteString("path", error.Path);
                    writer.WriteString("kind", ErrorKindNames.Of(error.Kind));
                    writer.WriteString("severity", Inputs.SeverityOf(error));
                    writer.WriteNumber("line", error.Line);
                    writer.WriteNumber("column", error.Column);
                    writer.WriteString("message", error.Message);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            });
        }
        else
        {
            foreach (var (error, stack) in found)
            {
                stdout.WriteLine(Inputs.Describe(error, stack));
            }
        }

        var errors = Inputs.CountErrors(found.Select(entry => entry.Error));
        stderr.WriteLine(
            Inputs.Count(paths.Length, "file") + " checked: " + Inputs.Count(errors, "error") + ", " + Inputs.Count(found.Count - errors, "warning"));
        return errors > 0 ? 1 : 0;
    }
}
