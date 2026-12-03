using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AmberIndex.Cli;

/// <summary>
/// <c>amberindex diff</c>: the paths whose resolved values differ between two files or two layer stacks, from the
/// set's own snapshot diff (its <see cref="TokenSet.Changed"/> event), so formatting alone never differs, and the tokens
/// the second side breaks.
/// </summary>
internal static class DiffCommand
{
    public static int Run(CommandLine line, TextWriter stdout, TextWriter stderr, IFileSource files)
    {
        var from = Inputs.Expand(line.From.Count > 0 ? line.From : [line.Operands[0].Text], files, stderr);
        var to = Inputs.Expand(line.To.Count > 0 ? line.To : [line.Operands[1].Text], files, stderr);
        if (from is null || to is null)
        {
            return 2;
        }

        // A pattern would otherwise turn one side of diff <a> <b> into a stack without saying so.
        if (line.From.Count == 0 && (TooMany(line.Operands[0].Text, from, stderr) | TooMany(line.Operands[1].Text, to, stderr)))
        {
            return 2;
        }

        // Each side reads its own documents: a document belongs to one stack at a time, and a file may be on both sides.
        var fromDocuments = Inputs.Read(from, files, line.Strict, stderr);
        var toDocuments = Inputs.Read(to, files, line.Strict, stderr);
        if (fromDocuments is null || toDocuments is null)
        {
            return 2;
        }

        var set = Inputs.Stack(fromDocuments);
        var fromErrors = Inputs.CountErrors(set.Errors);
        var brokenBefore = new HashSet<(string, TokenErrorKind)>();
        foreach (var error in set.Errors)
        {
            if (error is { Severity: TokenErrorSeverity.Error, Path: { } path })
            {
                brokenBefore.Add((path, error.Kind));
            }
        }

        var changes = new List<TokenChange>();
        set.Changed += e => changes.AddRange(e.Changes);
        set.SetLayers(toDocuments);
        var toErrors = Inputs.CountErrors(set.Errors);

        // The set compares a token in error by its last good value, as on a reload, so the event never reports a token the
        // second side breaks: each path's first error is reported here instead, unless the first side has it too.
        var broken = new List<TokenError>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var error in set.Errors)
        {
            if (error is { Severity: TokenErrorSeverity.Error, Path: { } path } && seen.Add(path) && !brokenBefore.Contains((path, error.Kind)))
            {
                broken.Add(error);
            }
        }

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
                    WriteValue(writer, "old", change.OldValue?.Raw);
                    WriteValue(writer, "new", change.NewValue?.Raw);
                    writer.WriteEndObject();
                }

                foreach (var error in broken)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", error.Path);
                    writer.WriteString("kind", "error");
                    WriteValue(writer, "old", set.TryGetRaw(error.Path!, out var last) ? last : null);
                    writer.WriteNull("new");
                    writer.WriteStartObject("error");
                    writer.WriteString("kind", ErrorKindNames.Of(error.Kind));
                    writer.WriteString("message", error.Message);
                    writer.WriteEndObject();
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
                var text = KindOf(change.Kind) + " " + TerminalText.Escape(change.Path) + ": ";
                stdout.WriteLine(change.Kind switch
                {
                    TokenChangeKind.Added => text + ValueText(change.NewValue),
                    TokenChangeKind.Removed => text + ValueText(change.OldValue),
                    _ => text + ValueText(change.OldValue) + " -> " + ValueText(change.NewValue),
                });
            }

            foreach (var error in broken)
            {
                stdout.WriteLine("error " + TerminalText.Escape(error.Path!) + ": " + ErrorKindNames.Of(error.Kind) + ": " + TerminalText.Escape(error.Message));
            }
        }

        return changes.Count + broken.Count > 0 ? 1 : 0;
    }

    private static string KindOf(TokenChangeKind kind) => kind switch
    {
        TokenChangeKind.Added => "added",
        TokenChangeKind.Removed => "removed",
        _ => "changed",
    };

    // The change kind says which side has a value; the other side is never read.
    private static string ValueText(TokenValue? value) => TerminalText.Escape(JsonText.Compact(value.GetValueOrDefault().Raw));

    private static void WriteValue(Utf8JsonWriter writer, string name, RawTokenValue? value)
    {
        if (value is not { } present)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteStartObject(name);
        writer.WriteString("type", present.Type);
        writer.WritePropertyName("value");
        writer.WriteRawValue(JsonText.Compact(present));
        writer.WriteEndObject();
    }

    private static bool TooMany(string operand, string[] files, TextWriter stderr)
    {
        if (files.Length < 2)
        {
            return false;
        }

        stderr.WriteLine("amberindex: '" + TerminalText.Escape(operand) + "' matches " + files.Length + " files; diff compares two files, or two stacks with --from and --to");
        return true;
    }

    private static void NoteErrors(TextWriter stderr, string[] paths, int errors)
    {
        if (errors > 0)
        {
            stderr.WriteLine("amberindex: " + TerminalText.Escape(string.Join(" + ", paths)) + " has " + Inputs.Count(errors, "error") + "; run amberindex check");
        }
    }
}
