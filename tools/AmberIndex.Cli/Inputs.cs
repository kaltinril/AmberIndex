using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;

namespace AmberIndex.Cli;

/// <summary>Reads the files a command names and resolves them as layer stacks.</summary>
internal static class Inputs
{
    /// <summary>
    /// Expands <c>*</c> and <c>?</c> in the file name of each path that holds them and names no existing file, because
    /// Windows shells leave them to the program: the matching files of that folder, sorted ordinally, matched case-sensitively
    /// on every OS. As in a Unix shell, a name starting with <c>.</c> (such as macOS's <c>._game.tokens.json</c>) matches only
    /// a pattern that starts with <c>.</c> too. Each pattern nothing matches is named on stderr.
    /// </summary>
    /// <returns>The paths in order with each pattern replaced by its matches, or null when a pattern matched nothing.</returns>
    public static string[]? Expand(IEnumerable<string> paths, IFileSource files, TextWriter stderr)
    {
        var expanded = new List<string>();
        var matchedAll = true;
        foreach (var path in paths)
        {
            var name = Path.GetFileName(path);
            if (name.AsSpan().IndexOfAny('*', '?') < 0 || files.Exists(path))
            {
                expanded.Add(path);
                continue;
            }

            // The folder keeps the text the command line gives, separators included, so a match prints as the user wrote it.
            var folder = path[..^name.Length];
            List<string> matches;
            try
            {
                var dotted = name.StartsWith('.');
                matches = files.GetFileNames(folder)
                    .Where(file => (dotted || !file.StartsWith('.')) && FileSystemName.MatchesSimpleExpression(name, file, ignoreCase: false))
                    .ToList();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                stderr.WriteLine("amberindex: cannot list the files of '" + TerminalText.Escape(path) + "': " + TerminalText.Escape(exception.Message));
                matchedAll = false;
                continue;
            }

            if (matches.Count == 0)
            {
                stderr.WriteLine("amberindex: no file matches '" + TerminalText.Escape(path) + "'");
                matchedAll = false;
                continue;
            }

            matches.Sort(StringComparer.Ordinal);
            expanded.AddRange(matches.Select(match => folder + match));
        }

        return matchedAll ? [.. expanded] : null;
    }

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
                stderr.WriteLine("amberindex: cannot read '" + TerminalText.Escape(paths[i]) + "': " + TerminalText.Escape(exception.Message));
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

    /// <summary>Formats one problem as <c>file:line:column: severity Kind path: message</c>, escaped for plain-text output.</summary>
    /// <param name="paths">The stack's files, indexed by <see cref="TokenError.LayerIndex"/>.</param>
    public static string Describe(TokenError error, IReadOnlyList<string> paths) =>
        TerminalText.Escape(FileOf(error, paths)) + ":" + error.Line + ":" + error.Column + ": " + SeverityOf(error) + " " + ErrorKindNames.Of(error.Kind) + " " +
        (error.Path is null ? "(document)" : error.Path.Length == 0 ? "(root)" : TerminalText.Escape(error.Path)) + ": " + TerminalText.Escape(error.Message);

    public static string FileOf(TokenError error, IReadOnlyList<string> paths) => error.LayerIndex is { } layer ? paths[layer] : "(stack)";

    public static string SeverityOf(TokenError error) => error.Severity == TokenErrorSeverity.Error ? "error" : "warning";

    /// <summary>Returns <c>1 error</c>, <c>2 errors</c> and the like.</summary>
    public static string Count(int count, string noun) => count + " " + noun + (count == 1 ? string.Empty : "s");
}
