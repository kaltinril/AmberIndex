using System;
using System.Collections.Generic;
using AmberIndex.Internal;
using AmberIndex.Reading;
using AmberIndex.Writing;

namespace AmberIndex;

/// <content>Updating a document from another (Phase 05, F05.6): what the generated <c>Update</c> methods apply.</content>
public sealed partial class TokenDocument
{
    /// <summary>
    /// Updates this document from <paramref name="source"/>, changing only what differs: a token whose value differs gets
    /// its value edited (only its value text changes), a token this document lacks is added beside its siblings in the
    /// file's own style, and every other byte is kept. All of it applies as one edit, or none of it.
    /// </summary>
    /// <param name="source">The document holding the values to write, such as one a generated <c>ToDocument</c> built.</param>
    /// <param name="options">What to do with tokens <paramref name="source"/> lacks and with references; null for the defaults.</param>
    /// <returns>
    /// The result: the paths changed, added and removed, or, with nothing applied, the error of the first edit refused
    /// (a token whose type differs from the source token's, a delete of a token something references, and the other
    /// reasons of <see cref="SetValue(string, double)"/>, <see cref="AddToken(string, string, string, string)"/> and
    /// <see cref="Delete(string)"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is this document.</exception>
    /// <exception cref="InvalidOperationException">The document was edited on another thread while the update was prepared; nothing was applied.</exception>
    /// <remarks>
    /// <para>
    /// By default a token whose value is an alias or a <c>$ref</c> is left as it is (so a file's references survive an
    /// update from an object), and a token <paramref name="source"/> lacks is kept; <see cref="TokenUpdateOptions"/>
    /// changes both. A token's type is taken from <paramref name="source"/>, resolved on its own.
    /// </para>
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied update updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenUpdateResult UpdateFrom(TokenDocument source, TokenUpdateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
        {
            throw new ArgumentException("A document cannot be updated from itself.", nameof(source));
        }

        options ??= new TokenUpdateOptions();
        var loadOptions = Options;

        // The source is read with its own options (a source larger than this document's limit is still valid), and an
        // unreadable copy refuses the update: read as empty, it would add nothing and, with DeleteMissing, delete everything.
        var copy = Load(source.ToUtf8Bytes(), source.Options);
        if (Unreadable(copy) is { } sourceError)
        {
            return TokenUpdateResult.Refused(sourceError);
        }

        var values = new TokenSet();
        values.AddLayer(copy);
        Resolving.ResolvedTokens? sourceTokens = null;

        // The edits run on a copy, so a refusal part way leaves this document unchanged; the copy's text then applies as
        // one edit, which changes only the bytes the edits changed.
        var start = state;
        var work = Load(start.Source, loadOptions);
        if (Unreadable(work) is { } workError)
        {
            return TokenUpdateResult.Refused(workError);
        }

        var inherits = new Inheritance(work);
        var same = new Resolving.SnapshotDiff.SameValues();
        var changed = new List<string>();
        var added = new List<string>();
        var removed = new List<string>();
        var sourcePaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var info in values.GetTokens())
        {
            sourcePaths.Add(info.Path);
            if (info.IsGroup)
            {
                if (work.FindNode(info.Path) is null && (!TokenPath.TryParse(info.Path, out var groupPath) || inherits.Current().FindGroup(groupPath) is null))
                {
                    if (Fail(work.AddGroup(info.Path)) is { } groupError)
                    {
                        return TokenUpdateResult.Refused(groupError);
                    }

                    added.Add(info.Path);
                }

                continue;
            }

            var node = work.FindNode(info.Path);
            var before = work.Version;
            TokenEditResult result;
            if (node is null)
            {
                // A path this document inherits through $extends (spec 6.4.2) is not missing: a local override would pin it,
                // so one is written only when the value it resolves to now, after the edits so far, differs.
                sourceTokens ??= copy.Resolve();
                if (!sourceTokens.TryGet(info.Path, out var wanted) || wanted.Good() is not { } value)
                {
                    return TokenUpdateResult.Refused(ErrorOf(values, info.Path));
                }

                if (inherits.Current().TryGet(info.Path, out var inherited) && inherited.Good() is { } has && same.Same(has, value))
                {
                    continue;
                }

                result = work.AddToken(info.Path, info.Type, Written(wanted.Node), info.Description);
                if (result.Applied)
                {
                    added.Add(info.Path);
                }
            }
            else if (!options.OverwriteReferences && IsReference(node))
            {
                continue;
            }
            else
            {
                sourceTokens ??= copy.Resolve();
                var written = sourceTokens.TryGet(info.Path, out var from) ? Written(from.Node) : string.Empty;
                if (SetFrom(work, values, info, written) is not { } set)
                {
                    return TokenUpdateResult.Refused(ErrorOf(values, info.Path));
                }

                result = set;
                if (result.Applied && work.Version != before)
                {
                    changed.Add(info.Path);
                }
            }

            if (Fail(result) is { } error)
            {
                return TokenUpdateResult.Refused(error);
            }
        }

        if (options.DeleteMissing)
        {
            var reread = Load(work.ToUtf8Bytes(), loadOptions);
            if (Unreadable(reread) is { } presentError)
            {
                return TokenUpdateResult.Refused(presentError);
            }

            var present = new TokenSet();
            present.AddLayer(reread);
            foreach (var info in present.GetTokens())
            {
                if (!info.IsGroup && !sourcePaths.Contains(info.Path) && !info.IsInherited && work.FindNode(info.Path) is not null)
                {
                    if (Fail(work.Delete(info.Path)) is { } error)
                    {
                        return TokenUpdateResult.Refused(error);
                    }

                    removed.Add(info.Path);
                }
            }
        }

        if (changed.Count == 0 && added.Count == 0 && removed.Count == 0)
        {
            return new TokenUpdateResult(null, changed, added, removed);
        }

        var applied = ApplyText(start, work.state.Source);
        return applied.Applied ? new TokenUpdateResult(null, changed, added, removed) : TokenUpdateResult.Refused(applied.Error!);
    }

    private static TokenError? Fail(TokenEditResult result) => result.Error;

    // The load error of a copy that could not be read at all (malformed JSON, past MaxFileSize, too deep), or null.
    private static TokenError? Unreadable(TokenDocument copy)
    {
        if (copy.Root is not null)
        {
            return null;
        }

        foreach (var error in copy.Errors)
        {
            if (error.Severity == TokenErrorSeverity.Error)
            {
                return error;
            }
        }

        return new TokenError(TokenErrorKind.MalformedJson, TokenErrorSeverity.Error, null, "The document could not be read.", 1, 1);
    }

    // A source token's value as written: its $value text, or for a $ref token the same reference as a {"$ref"} value (spec
    // 7.3), since references are kept (Phase 05) and AddToken writes a $value.
    private static string Written(ObjectNode node) =>
        node.RawValue is { } raw ? raw.GetRawText()
        : node.RefMember is { } pointer ? "{\"$ref\": " + node.Raw(pointer).GetRawText() + "}"
        : "null";

    // Why a source token has no value to write: its first error.
    private static TokenError ErrorOf(TokenSet values, string path)
    {
        foreach (var error in values.Errors)
        {
            if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
            {
                return error;
            }
        }

        return new TokenError(TokenErrorKind.PathNotFound, TokenErrorSeverity.Error, path, "The source document has no value for '" + Excerpt.Of(path) + "'.", 0, 0);
    }

    // A token whose whole value is a reference: a $ref token, an alias string, or a {"$ref"} object (spec 7.3, matrix A07).
    private static bool IsReference(ObjectNode node)
    {
        if (node.Kind == NodeKind.Reference)
        {
            return true;
        }

        if (node.ValueMember is not { } value)
        {
            return false;
        }

        if (value.ValueKind == RawValueKind.String)
        {
            return value.Text is { Length: > 2 } text && text[0] == '{' && text[text.Length - 1] == '}';
        }

        if (value.ValueKind != RawValueKind.Object)
        {
            return false;
        }

        var reader = new System.Text.Json.Utf8JsonReader(node.Raw(value).Utf8.Span, new System.Text.Json.JsonReaderOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return reader.Read() && reader.Read() && reader.TokenType == System.Text.Json.JsonTokenType.PropertyName && reader.ValueTextEquals("$ref"u8)
            && reader.Read() && reader.TokenType == System.Text.Json.JsonTokenType.String
            && reader.Read() && reader.TokenType == System.Text.Json.JsonTokenType.EndObject;
    }

    // The source token's value, edited in with the edit for its type: a number, a typed value, or its JSON as written; null
    // when the source token has no value. A number the source writes as a plain integer is set from its digits, so an
    // integer a double cannot hold keeps every digit (and is edited when the file's integer only reads as the same double).
    private static TokenEditResult? SetFrom(TokenDocument work, TokenSet values, TokenInfo info, string written)
    {
        var path = info.Path;
        return info.Kind switch
        {
            TokenValueKind.Number when PlainInteger(written) is { } digits => work.SetNumber(path, digits, integer: true),
            TokenValueKind.Number => values.TryGetDouble(path, out var number) ? work.SetValue(path, number) : null,
            TokenValueKind.Dimension => values.TryGetDimension(path, out var dimension) ? work.SetValue(path, dimension) : null,
            TokenValueKind.Duration => values.TryGetDuration(path, out var duration) ? work.SetValue(path, duration) : null,
            TokenValueKind.Color => values.TryGetColor(path, out var color) ? work.SetValue(path, color) : null,
            TokenValueKind.FontWeight => values.TryGetFontWeight(path, out var weight) ? work.SetValue(path, weight) : null,
            TokenValueKind.FontFamily => values.TryGetFontFamily(path, out var family) ? work.SetValue(path, family) : null,
            TokenValueKind.CubicBezier => values.TryGetCubicBezier(path, out var bezier) ? work.SetValue(path, bezier) : null,
            TokenValueKind.StrokeStyle => values.TryGetStrokeStyle(path, out var stroke) ? work.SetValue(path, stroke) : null,
            TokenValueKind.Border => values.TryGetBorder(path, out var border) ? work.SetValue(path, border) : null,
            TokenValueKind.Transition => values.TryGetTransition(path, out var transition) ? work.SetValue(path, transition) : null,
            TokenValueKind.Shadow => values.TryGetShadow(path, out var shadow) ? work.SetValue(path, shadow) : null,
            TokenValueKind.Gradient => values.TryGetGradient(path, out var gradient) ? work.SetValue(path, gradient) : null,
            TokenValueKind.Typography => values.TryGetTypography(path, out var typography) ? work.SetValue(path, typography) : null,
            _ => values.TryGetRaw(path, out var raw) ? work.SetRawValue(path, raw.GetRawText()) : null,
        };
    }

    // The working copy resolved, again only after an edit changed it, so an update that edits nothing resolves it once.
    private sealed class Inheritance
    {
        private readonly TokenDocument work;
        private Resolving.ResolvedTokens? resolved;
        private int version = -1;

        public Inheritance(TokenDocument work) => this.work = work;

        public Resolving.ResolvedTokens Current()
        {
            if (resolved is null || version != work.Version)
            {
                resolved = work.Resolve();
                version = work.Version;
            }

            return resolved;
        }
    }

    // The UTF-8 digits of a plain JSON integer (an optional minus, then digits with no leading zero; not -0), or null.
    private static byte[]? PlainInteger(string text)
    {
        var start = text.Length > 0 && text[0] == '-' ? 1 : 0;
        if (text.Length == start || (text[start] == '0' && text.Length > start + 1) || (start == 1 && text == "-0"))
        {
            return null;
        }

        for (var i = start; i < text.Length; i++)
        {
            if (text[i] is < '0' or > '9')
            {
                return null;
            }
        }

        return JsonText.Utf8(text);
    }

    // Applies new text as one edit: the bytes between the common start and end of the two texts.
    private TokenEditResult ApplyText(DocumentState expected, byte[] text)
    {
        using (EnterEdit())
        {
            var current = state;
            if (!ReferenceEquals(current, expected))
            {
                throw new InvalidOperationException("The document was edited on another thread while the update was prepared; nothing was applied.");
            }

            var old = current.Source;
            var head = 0;
            while (head < old.Length && head < text.Length && old[head] == text[head])
            {
                head++;
            }

            var tail = 0;
            while (tail < old.Length - head && tail < text.Length - head && old[old.Length - 1 - tail] == text[text.Length - 1 - tail])
            {
                tail++;
            }

            var replacement = new byte[text.Length - head - tail];
            Array.Copy(text, head, replacement, 0, replacement.Length);
            return Apply(null, current, [new Splice(TextSpan.FromBounds(head, old.Length - tail), replacement)], verify: null, resolves: true, structural: true);
        }
    }
}

/// <summary>What <see cref="TokenDocument.UpdateFrom(TokenDocument, TokenUpdateOptions)"/> does beyond changing differing values and adding missing tokens.</summary>
public sealed class TokenUpdateOptions
{
    /// <summary>Gets or sets whether a token the source lacks is deleted; refused, with nothing applied, when something references it. False by default.</summary>
    public bool DeleteMissing { get; set; }

    /// <summary>Gets or sets whether a token whose value is an alias or a <c>$ref</c> gets the source's value instead of keeping its reference. False by default.</summary>
    public bool OverwriteReferences { get; set; }
}

/// <summary>The result of an update: the paths it changed, added and removed, or why nothing was applied.</summary>
public sealed class TokenUpdateResult
{
    internal TokenUpdateResult(TokenError? error, IReadOnlyList<string> changed, IReadOnlyList<string> added, IReadOnlyList<string> removed)
    {
        Error = error;
        Changed = changed;
        Added = added;
        Removed = removed;
    }

    /// <summary>Gets whether the update was applied (also when it had nothing to change).</summary>
    public bool Applied => Error is null;

    /// <summary>Gets why nothing was applied, or <see langword="null"/>.</summary>
    public TokenError? Error { get; }

    /// <summary>Gets the paths of the tokens whose value changed, in the source's order.</summary>
    public IReadOnlyList<string> Changed { get; }

    /// <summary>Gets the paths of the tokens and groups added.</summary>
    public IReadOnlyList<string> Added { get; }

    /// <summary>Gets the paths of the tokens deleted.</summary>
    public IReadOnlyList<string> Removed { get; }

    internal static TokenUpdateResult Refused(TokenError error) => new(error, [], [], []);
}
