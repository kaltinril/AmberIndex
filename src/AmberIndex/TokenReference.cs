using System;
using System.Diagnostics.CodeAnalysis;

namespace AmberIndex;

/// <summary>
/// A content file's reference to a token in a file named by an alias: <c>{Alias:Token.Path}</c>, optionally bound to a
/// property as <c>Property = {Alias:Token.Path}</c>. A <see cref="TokenReferenceContext"/> maps the alias to a token file
/// and resolves the path in it.
/// </summary>
/// <remarks>
/// The alias ends at the first <c>:</c>, so it holds no <c>:</c>; neither part holds a brace, and a property holds no
/// <c>=</c>. Whitespace around each part is allowed when parsing and dropped.
/// </remarks>
public sealed class TokenReference : IEquatable<TokenReference>
{
    private static readonly char[] PropertyReserved = ['=', '{', '}'];
    private static readonly char[] AliasReserved = [':', '{', '}'];
    private static readonly char[] PathReserved = ['{', '}'];

    /// <summary>Creates a reference to <paramref name="path"/> in the file named <paramref name="alias"/>, bound to <paramref name="property"/>.</summary>
    /// <param name="property">The bound property, such as <c>RelativeX</c>, or <see langword="null"/> for a bare reference.</param>
    /// <param name="alias">The token file's alias, such as <c>Boss</c>.</param>
    /// <param name="path">The token's dot path, such as <c>Shubby.Eye.SpreadRight</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> or <paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A part is empty or whitespace at either end, or holds a character the syntax reserves.</exception>
    public TokenReference(string? property, string alias, string path)
    {
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentNullException.ThrowIfNull(path);
        if (property is not null && !IsValidProperty(property))
        {
            throw new ArgumentException("A property is not empty, has no whitespace at either end and holds no '=', '{' or '}'.", nameof(property));
        }

        if (!IsValidAlias(alias))
        {
            throw new ArgumentException("An alias is not empty, has no whitespace at either end and holds no ':', '{' or '}'.", nameof(alias));
        }

        if (!IsValidPath(path))
        {
            throw new ArgumentException("A path is not empty, has no whitespace at either end and holds no '{' or '}'.", nameof(path));
        }

        Property = property;
        Alias = alias;
        Path = path;
    }

    /// <summary>Creates a bare reference, <c>{Alias:Token.Path}</c>, bound to no property.</summary>
    /// <param name="alias">The token file's alias.</param>
    /// <param name="path">The token's dot path.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> or <paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A part is empty or whitespace at either end, or holds a character the syntax reserves.</exception>
    public TokenReference(string alias, string path)
        : this(null, alias, path)
    {
    }

    /// <summary>Gets the bound property, or <see langword="null"/> for a bare reference.</summary>
    public string? Property { get; }

    /// <summary>Gets the alias of the token file.</summary>
    public string Alias { get; }

    /// <summary>Gets the token's dot path in that file.</summary>
    public string Path { get; }

    /// <summary>Gets the reference without its property: <c>{Alias:Token.Path}</c>.</summary>
    public string ReferenceText => "{" + Alias + ":" + Path + "}";

    /// <summary>
    /// Tries to read <c>Property = {Alias:Token.Path}</c> or a bare <c>{Alias:Token.Path}</c>. Text that starts with
    /// <c>{</c> after whitespace is the bare form.
    /// </summary>
    /// <param name="text">The text to read.</param>
    /// <param name="reference">The reference, or <see langword="null"/> when the method returns false.</param>
    /// <returns>False when the text is <see langword="null"/> or not one of the two forms.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out TokenReference? reference)
    {
        reference = null;
        if (text is null)
        {
            return false;
        }

        var trimmed = text.Trim();
        string? property = null;
        var value = trimmed;
        if (trimmed.Length == 0 || trimmed[0] != '{')
        {
            var equals = trimmed.AsSpan().IndexOf('=');
            if (equals < 0)
            {
                return false;
            }

            property = trimmed.Substring(0, equals).Trim();
            value = trimmed.Substring(equals + 1).Trim();
            if (!IsValidProperty(property))
            {
                return false;
            }
        }

        if (value.Length < 2 || value[0] != '{' || value[value.Length - 1] != '}')
        {
            return false;
        }

        var inner = value.Substring(1, value.Length - 2);
        var colon = inner.AsSpan().IndexOf(':');
        if (colon < 0)
        {
            return false;
        }

        var alias = inner.Substring(0, colon).Trim();
        var path = inner.Substring(colon + 1).Trim();
        if (!IsValidAlias(alias) || !IsValidPath(path))
        {
            return false;
        }

        reference = new TokenReference(property, alias, path);
        return true;
    }

    /// <summary>Formats the reference as it is stored: <c>Property = {Alias:Token.Path}</c>, or <see cref="ReferenceText"/> when bare.</summary>
    /// <returns>The text <see cref="TryParse"/> reads back to an equal reference.</returns>
    public override string ToString() => Property is null ? ReferenceText : Property + " = " + ReferenceText;

    /// <inheritdoc/>
    public bool Equals(TokenReference? other) =>
        other is not null
        && string.Equals(Property, other.Property, StringComparison.Ordinal)
        && string.Equals(Alias, other.Alias, StringComparison.Ordinal)
        && string.Equals(Path, other.Path, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as TokenReference);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(
        Property is null ? 0 : StringComparer.Ordinal.GetHashCode(Property),
        StringComparer.Ordinal.GetHashCode(Alias),
        StringComparer.Ordinal.GetHashCode(Path));

    private static bool IsValidProperty(string property) => IsTrimmedNonEmpty(property) && property.IndexOfAny(PropertyReserved) < 0;

    internal static bool IsValidAlias(string alias) => IsTrimmedNonEmpty(alias) && alias.IndexOfAny(AliasReserved) < 0;

    private static bool IsValidPath(string path) => IsTrimmedNonEmpty(path) && path.IndexOfAny(PathReserved) < 0;

    private static bool IsTrimmedNonEmpty(string text) =>
        text.Length > 0 && !char.IsWhiteSpace(text[0]) && !char.IsWhiteSpace(text[text.Length - 1]);
}
