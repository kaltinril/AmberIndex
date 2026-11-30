using System;
using System.Collections.Generic;
using System.Text;

namespace AmberIndex.Reading;

/// <summary>
/// <c>$ref</c> JSON Pointer syntax (RFC 6901; spec 7.1.2, 7.4.1) under conformance matrix A06: same
/// document only, the <c>#/</c> prefix required, <c>~0</c> and <c>~1</c> the only escapes, and no
/// percent-decoding, so <c>#/brand colors/primary</c> works as spec 7.4.6 shows. A reference to another
/// file or URL is reported, kept raw by the caller, and never opened.
/// </summary>
internal static class JsonPointer
{
    private const string ValueMember = "$value";
    private const string RootMember = "$root";

    /// <summary>
    /// Parses a same-document pointer such as <c>#/colors/blue/$value</c> into its decoded reference
    /// tokens. Empty tokens are legal (<c>#/</c> names the member <c>""</c>; A06 (3)).
    /// </summary>
    internal static bool TryParse(string reference, out string[] tokens, out PathSyntaxError error)
    {
        ArgumentNullException.ThrowIfNull(reference);
        tokens = Array.Empty<string>();
        error = Classify(reference);
        if (error != PathSyntaxError.None)
        {
            return false;
        }

        var parts = reference.Substring(2).Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            if (!TryUnescape(parts[i], out parts[i]))
            {
                error = PathSyntaxError.InvalidPointerEscape;
                return false;
            }
        }

        tokens = parts;
        return true;
    }

    /// <summary>
    /// Maps reference tokens onto the token they address, by syntax alone: the path runs up to the first
    /// <c>$</c> member other than <c>$root</c>. The resolver then checks the tree (A07): a
    /// <see cref="JsonPointerTargetKind.Token"/> path that names a group, or lies inside a token, is
    /// PointerTargetNotToken; a missing one is MissingPointerTarget.
    /// </summary>
    internal static JsonPointerTarget ToTarget(IReadOnlyList<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var pathCount = 0;
        while (pathCount < tokens.Count && !IsMemberOtherThanRoot(tokens[pathCount]))
        {
            pathCount++;
        }

        if (pathCount == tokens.Count)
        {
            return TokenPath.TryCreate(tokens, pathCount, out var wholePath, out var wholeError)
                ? new JsonPointerTarget(JsonPointerTargetKind.Token, wholePath, Array.Empty<string>(), PathSyntaxError.None)
                : JsonPointerTarget.Unaddressable(wholeError);
        }

        var owner = default(TokenPath);
        if (pathCount > 0 && !TokenPath.TryCreate(tokens, pathCount, out owner, out var ownerError))
        {
            return JsonPointerTarget.Unaddressable(ownerError);
        }

        if (pathCount > 0 && string.Equals(tokens[pathCount], ValueMember, StringComparison.Ordinal))
        {
            var tail = new string[tokens.Count - pathCount - 1];
            for (var i = 0; i < tail.Length; i++)
            {
                tail[i] = tokens[pathCount + 1 + i];
            }

            return new JsonPointerTarget(JsonPointerTargetKind.Value, owner, tail, PathSyntaxError.None);
        }

        // `$type`, `$description`, `$extensions`, `$defs` and the like; at the root (no owner) also
        // `$value`, since the root object is never a token (A20).
        return new JsonPointerTarget(JsonPointerTargetKind.Metadata, owner, Array.Empty<string>(), PathSyntaxError.None);
    }

    private static PathSyntaxError Classify(string reference)
    {
        if (reference.Length == 0)
        {
            return PathSyntaxError.Empty;
        }

        if (reference[0] != '#')
        {
            // A bare RFC 6901 pointer is a same-document pointer missing its "#"; anything else names
            // another file or a URL.
            return reference[0] == '/' ? PathSyntaxError.MissingPointerPrefix : PathSyntaxError.ExternalReference;
        }

        if (reference.Length == 1)
        {
            return PathSyntaxError.WholeDocumentPointer;
        }

        return reference[1] == '/' ? PathSyntaxError.None : PathSyntaxError.MissingPointerPrefix;
    }

    private static bool TryUnescape(string token, out string unescaped)
    {
        var tilde = token.AsSpan().IndexOf('~');
        if (tilde < 0)
        {
            unescaped = token;
            return true;
        }

        // One left-to-right pass is RFC 6901's "~1 then ~0" order: "~01" becomes "~1", never "/".
        var text = new StringBuilder(token.Length);
        text.Append(token, 0, tilde);
        for (var i = tilde; i < token.Length; i++)
        {
            var c = token[i];
            if (c != '~')
            {
                text.Append(c);
                continue;
            }

            var next = i + 1 < token.Length ? token[i + 1] : '\0';
            if (next != '0' && next != '1')
            {
                unescaped = string.Empty;
                return false;
            }

            text.Append(next == '0' ? '~' : '/');
            i++;
        }

        unescaped = text.ToString();
        return true;
    }

    private static bool IsMemberOtherThanRoot(string token) =>
        token.Length > 0 && token[0] == '$' && !string.Equals(token, RootMember, StringComparison.Ordinal);
}

/// <summary>What a pointer addresses, by syntax (see <see cref="JsonPointer.ToTarget"/>).</summary>
internal enum JsonPointerTargetKind
{
    /// <summary>
    /// A whole object by path (<c>#/colors/blue</c>): read as that token's value if it is a token
    /// (spec 7.4.6, Example 21; A07 (3)); a group or non-token data is PointerTargetNotToken.
    /// </summary>
    Token,

    /// <summary>
    /// A token's <c>$value</c> (<c>#/colors/blue/$value</c>, the same edge as <c>{colors.blue}</c>, spec
    /// 7.1.2), or a location inside it when <see cref="JsonPointerTarget.Tail"/> is non-empty (spec 7.3).
    /// </summary>
    Value,

    /// <summary>
    /// A metadata member such as <c>$type</c> or <c>$description</c>, or anything under one: always
    /// PointerTargetNotToken (A07 (3); DTCG suite <c>json-pointer-to-metadata</c>).
    /// </summary>
    Metadata,

    /// <summary>
    /// Reference tokens no token path can spell: an empty token, one containing <c>.</c>, <c>{</c> or
    /// <c>}</c>, or <c>$root</c> before a child. Legal pointer syntax (A06 (3)) that can only end as a
    /// missing target; <see cref="JsonPointerTarget.Error"/> says which rule failed.
    /// </summary>
    Unaddressable,
}

/// <summary>The token a pointer addresses, plus where inside it (see <see cref="JsonPointer.ToTarget"/>).</summary>
internal readonly struct JsonPointerTarget
{
    private readonly IReadOnlyList<string>? _tail;

    internal JsonPointerTarget(JsonPointerTargetKind kind, TokenPath path, IReadOnlyList<string> tail, PathSyntaxError error)
    {
        Kind = kind;
        Path = path;
        _tail = tail;
        Error = error;
    }

    /// <summary>What the pointer addresses.</summary>
    public JsonPointerTargetKind Kind { get; }

    /// <summary>
    /// The addressed token (<see cref="JsonPointerTargetKind.Token"/>, <see cref="JsonPointerTargetKind.Value"/>)
    /// or the owner of the metadata member (<see cref="JsonPointerTargetKind.Metadata"/>; the default path
    /// for the document root); the default path when <see cref="JsonPointerTargetKind.Unaddressable"/>.
    /// </summary>
    public TokenPath Path { get; }

    /// <summary>For <see cref="JsonPointerTargetKind.Value"/>, the reference tokens after <c>$value</c>; otherwise empty.</summary>
    public IReadOnlyList<string> Tail => _tail ?? Array.Empty<string>();

    /// <summary>For <see cref="JsonPointerTargetKind.Unaddressable"/>, the name rule that failed; otherwise None.</summary>
    public PathSyntaxError Error { get; }

    internal static JsonPointerTarget Unaddressable(PathSyntaxError error) =>
        new(JsonPointerTargetKind.Unaddressable, default, Array.Empty<string>(), error);
}
