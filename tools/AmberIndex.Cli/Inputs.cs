using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AmberIndex.Cli;

/// <summary>Reads the files a command names and resolves them as layer stacks.</summary>
internal static class Inputs
{
    /// <summary>
    /// Reads every file before any is used, so an unreadable one stops the run before any output; each unreadable file
    /// is named on stderr.
    /// </summary>
    /// <returns>The documents in the order of <paramref name="paths"/>, or null when any file could not be read.</returns>
    public static TokenDocument[]? Read(IReadOnlyList<string> paths, IFileSource files, bool strict, TextWriter stderr)
    {
        var documents = new TokenDocument[paths.Count];
        var readAll = true;
        for (var i = 0; i < paths.Count; i++)
        {
            try
            {
                using var stream = files.OpenRead(paths[i]);
                documents[i] = TokenDocument.Load(stream, new TokenLoadOptions { Strict = strict });
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                stderr.WriteLine("amberindex: cannot read '" + paths[i] + "': " + exception.Message);
                readAll = false;
            }
        }

        return readAll ? documents : null;
    }

    /// <summary>Resolves documents as one stack, the later overriding the earlier.</summary>
    public static TokenSet Stack(IEnumerable<TokenDocument> documents)
    {
        var set = new TokenSet();
        set.SetLayers(documents);
        return set;
    }

    public static int CountErrors(IEnumerable<TokenError> errors) => errors.Count(error => error.Severity == TokenErrorSeverity.Error);

    /// <summary>Formats one problem as <c>file:line:column: severity Kind path: message</c>.</summary>
    /// <param name="paths">The stack's files, indexed by <see cref="TokenError.LayerIndex"/>.</param>
    public static string Describe(TokenError error, IReadOnlyList<string> paths) =>
        FileOf(error, paths) + ":" + error.Line + ":" + error.Column + ": " + SeverityOf(error) + " " + ErrorKindNames.Of(error.Kind) + " " +
        (error.Path is null ? "(document)" : error.Path.Length == 0 ? "(root)" : error.Path) + ": " + error.Message;

    public static string FileOf(TokenError error, IReadOnlyList<string> paths) => error.LayerIndex is { } layer ? paths[layer] : "(stack)";

    public static string SeverityOf(TokenError error) => error.Severity == TokenErrorSeverity.Error ? "error" : "warning";

    /// <summary>Returns <c>1 error</c>, <c>2 errors</c> and the like.</summary>
    public static string Count(int count, string noun) => count + " " + noun + (count == 1 ? string.Empty : "s");
}
