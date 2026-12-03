using System.IO;
using System.Linq;

namespace AmberIndex.Cli;

/// <summary><c>amberindex get</c>: one token's resolved value through the files as one stack, the later layer winning.</summary>
internal static class GetCommand
{
    public static int Run(CommandLine line, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        var pathIndex = line.Operands.FindIndex(operand => !operand.IsLayer);
        var path = line.Operands[pathIndex].Text;
        var paths = line.Operands.Where((_, index) => index != pathIndex).Select(operand => operand.Text).ToArray();
        if (Inputs.Read(paths, files, line.Strict, stderr) is not { } documents)
        {
            return 2;
        }

        var set = Inputs.Stack(documents);
        if (!set.TryGetInfo(path, out var info))
        {
            stderr.WriteLine("amberindex: no token '" + path + "'");
            return 1;
        }

        if (info.IsGroup)
        {
            stderr.WriteLine("amberindex: '" + path + "' is a group, not a token");
            return 1;
        }

        if (!set.TryGetRaw(path, out var value))
        {
            stderr.WriteLine("amberindex: '" + path + "' has no value");
            foreach (var error in set.Errors.Where(error => error.Path == path))
            {
                stderr.WriteLine(Inputs.Describe(error, paths));
            }

            return 1;
        }

        var text = JsonText.Compact(value);
        if (line.Json)
        {
            JsonText.WriteDocument(stdout, writer =>
            {
                writer.WriteStartObject();
                writer.WriteString("path", path);
                writer.WriteString("type", info.Type);
                writer.WritePropertyName("value");
                writer.WriteRawValue(text);
                writer.WriteString("file", paths[info.LayerIndex]);
                writer.WriteEndObject();
            });
        }
        else
        {
            stdout.WriteLine(text);
        }

        return 0;
    }
}
