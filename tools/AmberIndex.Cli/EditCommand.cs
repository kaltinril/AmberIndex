using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AmberIndex.Cli;

/// <summary>
/// <c>amberindex set</c>, <c>rename</c> and <c>move</c>: one of the library's atomic edits on the files as one stack,
/// then each file the edit changed written back. A refused edit writes nothing.
/// </summary>
internal static class EditCommand
{
    public static int Run(CommandLine line, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        line.Split(out var arguments, out var operands);
        if (Inputs.Expand(operands, files, stderr) is not { } paths || Inputs.Read(paths, files, line.Strict, stderr) is not { } documents)
        {
            return 2;
        }

        var set = Inputs.Stack(documents);
        var originals = documents.Select(document => document.ToUtf8Bytes()).ToArray();
        var versions = documents.Select(document => document.Version).ToArray();
        var (path, target) = (arguments[0], arguments[1]);
        var result = line.Command switch
        {
            // The layer whose value wins now; with no such token, the top layer, which refuses the path.
            "set" => documents[set.TryGetInfo(path, out var info) ? info.LayerIndex : documents.Length - 1].SetRawValue(path, target),
            "rename" => set.Rename(path, target),
            _ => set.Move(path, target),
        };

        if (result.Error is { } error)
        {
            if (line.Json)
            {
                WriteJson(stdout, [], error);
            }
            else
            {
                stderr.WriteLine("amberindex: cannot " + line.Command + " " + path + ": " + ErrorKindNames.Of(error.Kind) + ": " + error.Message);
            }

            return 1;
        }

        var changed = Enumerable.Range(0, documents.Length).Where(i => documents[i].Version != versions[i]).ToArray();
        if (!Write(changed, paths, documents, originals, files, stderr))
        {
            return 2;
        }

        var written = changed.Select(i => paths[i]).ToArray();
        if (line.Json)
        {
            WriteJson(stdout, written, error: null);
        }
        else
        {
            foreach (var file in written)
            {
                stdout.WriteLine(file);
            }
        }

        return 0;
    }

    // Writes the changed files in layer order. When one cannot be written, the ones already written get their bytes back,
    // so a rename never lands in some layers and not in others.
    private static bool Write(int[] changed, string[] paths, TokenDocument[] documents, byte[][] originals, IFileSource files, TextWriter stderr)
    {
        for (var k = 0; k < changed.Length; k++)
        {
            try
            {
                files.Write(paths[changed[k]], documents[changed[k]].ToUtf8Bytes());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                stderr.WriteLine("amberindex: cannot write '" + paths[changed[k]] + "': " + exception.Message);
                Restore(changed.Take(k), paths, originals, files, stderr);
                return false;
            }
        }

        return true;
    }

    private static void Restore(IEnumerable<int> written, string[] paths, byte[][] originals, IFileSource files, TextWriter stderr)
    {
        var restored = new List<string>();
        var failed = false;
        foreach (var i in written)
        {
            try
            {
                files.Write(paths[i], originals[i]);
                restored.Add("'" + paths[i] + "'");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                stderr.WriteLine("amberindex: cannot restore '" + paths[i] + "': " + exception.Message);
                failed = true;
            }
        }

        if (restored.Count > 0)
        {
            stderr.WriteLine("amberindex: restored " + string.Join(", ", restored) + (failed ? string.Empty : "; no file is changed"));
        }
    }

    private static void WriteJson(TextWriter stdout, string[] written, TokenError? error) => JsonText.WriteDocument(stdout, writer =>
    {
        writer.WriteStartObject();
        writer.WriteStartArray("written");
        foreach (var file in written)
        {
            writer.WriteStringValue(file);
        }

        writer.WriteEndArray();
        if (error is null)
        {
            writer.WriteNull("error");
        }
        else
        {
            writer.WriteStartObject("error");
            writer.WriteString("kind", ErrorKindNames.Of(error.Kind));
            writer.WriteString("path", error.Path);
            writer.WriteString("message", error.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    });
}
