using System.IO;
using System.Linq;

namespace AmberIndex.Cli;

/// <summary><c>amberindex list</c>: each token's path and type through the files as one stack; groups are not listed.</summary>
internal static class ListCommand
{
    public static int Run(CommandLine line, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        var paths = Inputs.Expand(line.Operands.Select(operand => operand.Text), files, stderr);
        if (paths is null || Inputs.Read(paths, files, line.Strict, stderr) is not { } documents)
        {
            return 2;
        }

        var set = Inputs.Stack(documents);
        var tokens = line.Type is { } type ? set.GetTokens(type) : set.GetTokens().Where(info => !info.IsGroup).ToList();
        if (line.Json)
        {
            JsonText.WriteDocument(stdout, writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("tokens");
                foreach (var info in tokens)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", info.Path);
                    writer.WriteString("type", info.Type);
                    writer.WriteString("file", paths[info.LayerIndex]);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            });
        }
        else
        {
            foreach (var info in tokens)
            {
                stdout.WriteLine(TerminalText.Escape(info.Path) + "\t" + (info.Type is { } typeName ? TerminalText.Escape(typeName) : "-"));
            }
        }

        return 0;
    }
}
