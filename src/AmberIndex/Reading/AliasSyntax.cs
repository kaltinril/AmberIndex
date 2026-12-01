using System;

namespace AmberIndex.Reading;

/// <summary>What <see cref="AliasSyntax.Parse"/> found in a JSON string.</summary>
internal enum CurlyReferenceKind
{
    /// <summary>Plain text: the string is not wholly <c>{</c>...<c>}</c> (A16: braces elsewhere are text).</summary>
    NotAReference,

    /// <summary>A well-formed curly-brace reference.</summary>
    Reference,

    /// <summary>
    /// Wholly braced but malformed (<c>{}</c>, <c>{a..b}</c>, <c>{a{b}</c>): an invalid-reference error,
    /// spec 7.4.5 "Malformed curly braces"; the reason is in the <see cref="PathSyntaxError"/>.
    /// </summary>
    Invalid,
}

/// <summary>
/// Curly-brace reference syntax (spec 7.1.1, 7.4.4, 7.4.6; conformance matrix A16), applied to a JSON
/// string after unescaping, so <c>"{a.b}"</c> is <c>{a.b}</c>.
/// </summary>
/// <remarks>
/// Only the string's form is decided here. The caller applies it only where a curly reference counts
/// (A18): a whole <c>$value</c>, a composite sub-value, an element of a composite array, and
/// <c>$extends</c> (A10, where the target is a group). Whether the target exists, is a token, or is a
/// group with <c>$root</c> (A15) is decided at resolution, not here.
/// </remarks>
internal static class AliasSyntax
{
    /// <summary>
    /// Decides whether <paramref name="value"/> is a curly-brace reference and parses its path. The whole
    /// string must be <c>{</c>, a dot path, <c>}</c>: no surrounding whitespace, no partial references, and
    /// the inside is split on <c>.</c> with no trimming, because names may contain spaces.
    /// </summary>
    internal static CurlyReferenceKind Parse(string value, out TokenPath path, out PathSyntaxError error)
    {
        ArgumentNullException.ThrowIfNull(value);
        path = default;
        error = PathSyntaxError.None;
        if (!IsBraced(value.AsSpan()))
        {
            return CurlyReferenceKind.NotAReference;
        }

        // A brace inside (`{a{b}`, `{a}{b}`) fails the segment rules as InvalidCharacter (A16).
        return TokenPath.TryParse(value.AsSpan(1, value.Length - 2), out path, out error)
            ? CurlyReferenceKind.Reference
            : CurlyReferenceKind.Invalid;
    }

    /// <summary>Whether a string is wholly in braces, <c>{}</c> included: the form a whole-value reference takes.</summary>
    internal static bool IsBraced(ReadOnlySpan<char> text) => text.Length >= 2 && text[0] == '{' && text[text.Length - 1] == '}';

    /// <summary>Whether a string's UTF-8 text, as written, is wholly in braces, <c>{}</c> included.</summary>
    internal static bool IsBraced(ReadOnlySpan<byte> text) =>
        text.Length >= 2 && text[0] == (byte)'{' && text[text.Length - 1] == (byte)'}';
}
