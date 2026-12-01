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
        var values = new TokenSet();
        values.AddLayer(Load(source.ToUtf8Bytes()));

        // The edits run on a copy, so a refusal part way leaves this document unchanged; the copy's text then applies as
        // one edit, which changes only the bytes the edits changed.
        var start = state;
        var work = Load(start.Source, new TokenLoadOptions { Strict = strict });
        var changed = new List<string>();
        var added = new List<string>();
        var removed = new List<string>();
        var sourcePaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var info in values.GetTokens())
        {
            sourcePaths.Add(info.Path);
            if (info.IsGroup)
            {
                if (work.FindNode(info.Path) is null && Fail(work.AddGroup(info.Path)) is { } groupError)
                {
                    return TokenUpdateResult.Refused(groupError);
                }

                continue;
            }

            var node = work.FindNode(info.Path);
            var before = work.Version;
            TokenEditResult result;
            if (node is null)
            {
                result = work.AddToken(info.Path, info.Type, Written(source, info.Path), info.Description);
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
                result = SetFrom(work, source, values, info);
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
            var present = new TokenSet();
            present.AddLayer(Load(work.ToUtf8Bytes()));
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

    // A value as the source document writes it: its $value text.
    private static string Written(TokenDocument source, string path) =>
        source.FindNode(path)?.RawValue is { } raw ? raw.GetRawText() : "null";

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

    // The source token's value, edited in with the edit for its type: a number, a typed value, or its JSON as written.
    // A number the source writes as a plain integer is set from its digits, so an integer a double cannot hold keeps every
    // digit (and is edited when the file's integer only reads as the same double).
    private static TokenEditResult SetFrom(TokenDocument work, TokenDocument source, TokenSet values, TokenInfo info) => info.Kind switch
    {
        TokenValueKind.Number when PlainInteger(Written(source, info.Path)) is { } digits => work.SetNumber(info.Path, digits, integer: true),
        TokenValueKind.Number => work.SetValue(info.Path, values.GetDouble(info.Path)),
        TokenValueKind.Dimension => work.SetValue(info.Path, values.GetDimension(info.Path)),
        TokenValueKind.Duration => work.SetValue(info.Path, values.GetDuration(info.Path)),
        TokenValueKind.Color => work.SetValue(info.Path, values.GetColor(info.Path)),
        TokenValueKind.FontWeight => work.SetValue(info.Path, values.GetFontWeight(info.Path)),
        TokenValueKind.FontFamily => work.SetValue(info.Path, values.GetFontFamily(info.Path)),
        TokenValueKind.CubicBezier => work.SetValue(info.Path, values.GetCubicBezier(info.Path)),
        TokenValueKind.StrokeStyle => work.SetValue(info.Path, values.GetStrokeStyle(info.Path)),
        TokenValueKind.Border => work.SetValue(info.Path, values.GetBorder(info.Path)),
        TokenValueKind.Transition => work.SetValue(info.Path, values.GetTransition(info.Path)),
        TokenValueKind.Shadow => work.SetValue(info.Path, values.GetShadow(info.Path)),
        TokenValueKind.Gradient => work.SetValue(info.Path, values.GetGradient(info.Path)),
        TokenValueKind.Typography => work.SetValue(info.Path, values.GetTypography(info.Path)),
        _ => work.SetRawValue(info.Path, values.GetRaw(info.Path).GetRawText()),
    };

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

    /// <summary>Gets the paths of the tokens added.</summary>
    public IReadOnlyList<string> Added { get; }

    /// <summary>Gets the paths of the tokens deleted.</summary>
    public IReadOnlyList<string> Removed { get; }

    internal static TokenUpdateResult Refused(TokenError error) => new(error, [], [], []);
}
