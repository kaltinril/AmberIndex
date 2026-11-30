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
    /// Maps reference tokens onto the node they address, by syntax alone: the path runs up to the first
    /// <c>$</c> member other than <c>$root</c>. The caller then checks the tree (A07; see
    /// <see cref="JsonPointerTargetKind"/>).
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
                ? new JsonPointerTarget(JsonPointerTargetKind.Node, wholePath, Array.Empty<string>(), PathSyntaxError.None, default)
                : Unaddressable(tokens, pathCount, wholeError);
        }

        var owner = default(TokenPath);
        if (pathCount > 0 && !TokenPath.TryCreate(tokens, pathCount, out owner, out var ownerError))
        {
            return Unaddressable(tokens, pathCount, ownerError);
        }

        if (pathCount > 0 && string.Equals(tokens[pathCount], ValueMember, StringComparison.Ordinal))
        {
            var tail = new string[tokens.Count - pathCount - 1];
            for (var i = 0; i < tail.Length; i++)
            {
                tail[i] = tokens[pathCount + 1 + i];
            }

            return new JsonPointerTarget(JsonPointerTargetKind.Value, owner, tail, PathSyntaxError.None, default);
        }

        // `$type`, `$description`, `$extensions`, `$defs` and the like; at the root (no owner) also
        // `$value`, since the root object is never a token (A20).
        return new JsonPointerTarget(JsonPointerTargetKind.Metadata, owner, Array.Empty<string>(), PathSyntaxError.None, default);
    }

    private static JsonPointerTarget Unaddressable(IReadOnlyList<string> tokens, int pathCount, PathSyntaxError error)
    {
        // The longest leading run of segments a path can spell; nothing may follow `$root`.
        var valid = 0;
        while (valid < pathCount)
        {
            var token = tokens[valid];
            if (string.Equals(token, RootMember, StringComparison.Ordinal))
            {
                valid++;
                break;
            }

            if (!TokenPath.IsValidName(token.AsSpan(), out _))
            {
                break;
            }

            valid++;
        }

        var prefix = default(TokenPath);
        if (valid > 0)
        {
            TokenPath.TryCreate(tokens, valid, out prefix, out _);
        }

        return new JsonPointerTarget(JsonPointerTargetKind.Unaddressable, default, Array.Empty<string>(), error, prefix);
    }

    private static PathSyntaxError Classify(string reference)
    {
        if (reference.Length == 0)
        {
            return PathSyntaxError.Empty;
        }

        if (reference[0] != '#')
        {
            // RFC 3986: without a leading "#" this is a reference to another resource, "/a" included.
            return PathSyntaxError.ExternalReference;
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
    /// A whole object by path (<c>#/colors/blue</c>). The caller decides by context: for a value
    /// reference a token is read as its value (spec 7.4.6, Example 21; A07 (3)), and a group or non-token
    /// data is PointerTargetNotToken; for <c>$extends</c> (A10) a group is the target and a token is
    /// ExtendsTargetNotGroup. A missing path is MissingPointerTarget.
    /// </summary>
    Node,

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
    /// <c>}</c>, or <c>$root</c> before a child. Legal pointer syntax (A06 (3));
    /// <see cref="JsonPointerTarget.Error"/> says which rule failed. The resolver walks
    /// <see cref="JsonPointerTarget.Prefix"/> as far as it exists (object model section 3: the walk stops
    /// at the first token node): reaching a token is PointerTargetNotToken (non-token data inside it,
    /// A07 (3)); otherwise MissingPointerTarget.
    /// </summary>
    Unaddressable,
}

/// <summary>The node a pointer addresses, plus where inside it (see <see cref="JsonPointer.ToTarget"/>).</summary>
internal readonly struct JsonPointerTarget
{
    private readonly IReadOnlyList<string>? _tail;

    internal JsonPointerTarget(JsonPointerTargetKind kind, TokenPath path, IReadOnlyList<string> tail, PathSyntaxError error, TokenPath prefix)
    {
        Kind = kind;
        Path = path;
        _tail = tail;
        Error = error;
        Prefix = prefix;
    }

    /// <summary>What the pointer addresses.</summary>
    public JsonPointerTargetKind Kind { get; }

    /// <summary>
    /// The addressed node (<see cref="JsonPointerTargetKind.Node"/>) or token (<see cref="JsonPointerTargetKind.Value"/>)
    /// or the owner of the metadata member (<see cref="JsonPointerTargetKind.Metadata"/>; the default path
    /// for the document root); the default path when <see cref="JsonPointerTargetKind.Unaddressable"/>.
    /// </summary>
    public TokenPath Path { get; }

    /// <summary>For <see cref="JsonPointerTargetKind.Value"/>, the reference tokens after <c>$value</c>; otherwise empty.</summary>
    public IReadOnlyList<string> Tail => _tail ?? Array.Empty<string>();

    /// <summary>For <see cref="JsonPointerTargetKind.Unaddressable"/>, the name rule that failed; otherwise None.</summary>
    public PathSyntaxError Error { get; }

    /// <summary>
    /// For <see cref="JsonPointerTargetKind.Unaddressable"/>, the longest leading run of reference tokens
    /// a path can spell (<c>#/tok/x.y</c> gives <c>tok</c>), or the default path if the first token already
    /// fails; otherwise the default path.
    /// </summary>
    public TokenPath Prefix { get; }
}
