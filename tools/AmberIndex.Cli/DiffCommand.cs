using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AmberIndex.Cli;

/// <summary>
/// <c>amberindex diff</c>: the paths whose resolved values differ between two files or two layer stacks, from the
/// set's own snapshot diff (its <see cref="TokenSet.Changed"/> event), so formatting alone never differs.
/// </summary>
internal static class DiffCommand
{
    public static int Run(CommandLine line, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        string[] from = line.From.Count > 0 ? [.. line.From] : [line.Operands[0].Text];
        string[] to = line.To.Count > 0 ? [.. line.To] : [line.Operands[1].Text];

        // Each side reads its own documents: a document belongs to one stack at a time, and a file may be on both sides.
        var fromDocuments = Inputs.Read(from, files, line.Strict, stderr);
        var toDocuments = Inputs.Read(to, files, line.Strict, stderr);
        if (fromDocuments is null || toDocuments is null)
        {
            return 2;
        }

        var set = Inputs.Stack(fromDocuments);
        var fromErrors = Inputs.CountErrors(set.Errors);
        var changes = new List<TokenChange>();
        set.Changed += e => changes.AddRange(e.Changes);
        set.SetLayers(toDocuments);
        var toErrors = Inputs.CountErrors(set.Errors);

        // A token in error is compared by the last good value the set gave it, so a side with errors can hide a change.
        NoteErrors(stderr, from, fromErrors);
        NoteErrors(stderr, to, toErrors);

        if (line.Json)
        {
            JsonText.WriteDocument(stdout, writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("changes");
                foreach (var change in changes)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", change.Path);
                    writer.WriteString("kind", KindOf(change.Kind));
                    WriteValue(writer, "old", change.OldValue);
                    WriteValue(writer, "new", change.NewValue);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            });
        }
        else
        {
            foreach (var change in changes)
            {
                var text = KindOf(change.Kind) + " " + change.Path + ": ";
                stdout.WriteLine(change.Kind switch
                {
                    TokenChangeKind.Added => text + ValueText(change.NewValue),
                    TokenChangeKind.Removed => text + ValueText(change.OldValue),
                    _ => text + ValueText(change.OldValue) + " -> " + ValueText(change.NewValue),
                });
            }
        }

        return changes.Count > 0 ? 1 : 0;
    }

    private static string KindOf(TokenChangeKind kind) => kind switch
    {
        TokenChangeKind.Added => "added",
        TokenChangeKind.Removed => "removed",
        _ => "changed",
    };

    // The change kind says which side has a value; the other side is never read.
    private static string ValueText(TokenValue? value) => JsonText.Compact(value.GetValueOrDefault().Raw);

    private static void WriteValue(Utf8JsonWriter writer, string name, TokenValue? value)
    {
        if (value is not { } present)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteStartObject(name);
        writer.WriteString("type", present.Type);
        writer.WritePropertyName("value");
        writer.WriteRawValue(JsonText.Compact(present.Raw));
        writer.WriteEndObject();
    }

    private static void NoteErrors(TextWriter stderr, string[] paths, int errors)
    {
        if (errors > 0)
        {
            stderr.WriteLine("amberindex: " + string.Join(" + ", paths) + " has " + Inputs.Count(errors, "error") + "; run amberindex check");
        }
    }
}
