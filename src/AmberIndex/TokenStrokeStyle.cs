using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using AmberIndex.Internal.Values;

namespace AmberIndex;

/// <summary>
/// A resolved <c>strokeStyle</c> value (spec 9.3): either a keyword (<see cref="Keyword"/>), or a dash pattern
/// (<see cref="DashArray"/>) with a <see cref="LineCap"/>. The two forms are mutually exclusive and are not
/// converted into each other (9.3.3).
/// </summary>
/// <remarks>
/// <para>
/// The dash pattern is kept as written: the spec repeats an odd-length list to make it even (9.3.2), which is left to
/// the renderer, and dash lengths are not range-checked (a <c>dimension</c> may be negative, spec 8.2).
/// </para>
/// <para>
/// Equality compares the form and every member as written. <c>default(TokenStrokeStyle)</c> is the keyword
/// <c>solid</c>.
/// </para>
/// </remarks>
public readonly struct TokenStrokeStyle : IEquatable<TokenStrokeStyle>
{
    private static readonly ReadOnlyCollection<TokenDimension> NoDashes = new(Array.Empty<TokenDimension>());

    private readonly TokenStrokeStyleKeyword _keyword;
    private readonly ReadOnlyCollection<TokenDimension>? _dashArray;
    private readonly TokenLineCap _lineCap;

    /// <summary>Creates a keyword stroke style.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyword"/> is not a defined keyword.</exception>
    public TokenStrokeStyle(TokenStrokeStyleKeyword keyword)
    {
        if (keyword < TokenStrokeStyleKeyword.Solid || keyword > TokenStrokeStyleKeyword.Inset)
        {
            throw new ArgumentOutOfRangeException(nameof(keyword), keyword, "Not a stroke style keyword of spec 9.3.1.");
        }

        _keyword = keyword;
        _dashArray = null;
        _lineCap = default;
    }

    /// <summary>Creates a dash-pattern stroke style. The dashes are copied.</summary>
    /// <param name="dashArray">The lengths of alternating dashes and gaps; at least one.</param>
    /// <param name="lineCap">The shape of each dash's ends.</param>
    /// <exception cref="ArgumentNullException"><paramref name="dashArray"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="dashArray"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lineCap"/> is not a defined line cap.</exception>
    public TokenStrokeStyle(IEnumerable<TokenDimension> dashArray, TokenLineCap lineCap)
    {
        var dashes = ValueLists.CopyNonEmpty(dashArray, nameof(dashArray));
        if (lineCap < TokenLineCap.Round || lineCap > TokenLineCap.Square)
        {
            throw new ArgumentOutOfRangeException(nameof(lineCap), lineCap, "Not a line cap of spec 9.3.2.");
        }

        _keyword = default;
        _dashArray = dashes;
        _lineCap = lineCap;
    }

    // Private, so that InternalsVisibleTo callers never bind to it instead of the validating constructor.
    private TokenStrokeStyle(ReadOnlyCollection<TokenDimension> dashes, TokenLineCap lineCap)
    {
        _keyword = default;
        _dashArray = dashes;
        _lineCap = lineCap;
    }

    // The parser's factory: dashes is a fresh non-empty list nobody else holds.
    internal static TokenStrokeStyle FromParsed(ReadOnlyCollection<TokenDimension> dashes, TokenLineCap lineCap) => new(dashes, lineCap);

    /// <summary>Gets the keyword, or <see langword="null"/> for a dash-pattern stroke style.</summary>
    public TokenStrokeStyleKeyword? Keyword => _dashArray is null ? _keyword : null;

    /// <summary>Gets the dash and gap lengths in file order, read-only; empty for a keyword stroke style.</summary>
    public IReadOnlyList<TokenDimension> DashArray => _dashArray ?? NoDashes;

    /// <summary>Gets the line cap, or <see langword="null"/> for a keyword stroke style.</summary>
    public TokenLineCap? LineCap => _dashArray is null ? null : _lineCap;

    /// <summary>Compares two stroke styles; see <see cref="Equals(TokenStrokeStyle)"/>.</summary>
    /// <param name="left">The first stroke style.</param>
    /// <param name="right">The second stroke style.</param>
    /// <returns><see langword="true"/> if the form and every member are equal.</returns>
    public static bool operator ==(TokenStrokeStyle left, TokenStrokeStyle right) => left.Equals(right);

    /// <summary>Compares two stroke styles; see <see cref="Equals(TokenStrokeStyle)"/>.</summary>
    /// <param name="left">The first stroke style.</param>
    /// <param name="right">The second stroke style.</param>
    /// <returns><see langword="true"/> if the form or any member differs.</returns>
    public static bool operator !=(TokenStrokeStyle left, TokenStrokeStyle right) => !left.Equals(right);

    /// <summary>
    /// Returns whether <paramref name="other"/> has the same form and members: the same keyword, or the same dashes in
    /// the same order and the same line cap.
    /// </summary>
    /// <param name="other">The stroke style to compare with.</param>
    /// <returns><see langword="true"/> if the form and every member are equal.</returns>
    public bool Equals(TokenStrokeStyle other) =>
        _dashArray is null
            ? other._dashArray is null && _keyword == other._keyword
            : other._dashArray is not null && _lineCap == other._lineCap && ValueLists.SequenceEqual(_dashArray, other._dashArray);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenStrokeStyle"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenStrokeStyle"/> with the same form and members.</returns>
    public override bool Equals(object? obj) => obj is TokenStrokeStyle other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenStrokeStyle)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        _dashArray is null ? HashCode.Combine(_keyword) : HashCode.Combine(_lineCap, ValueLists.GetHashCode(_dashArray));

    /// <summary>Returns the keyword (<c>dashed</c>), or the dashes and the line cap (<c>[0.5rem, 0.25rem] round</c>), for display.</summary>
    /// <returns>The stroke style as text.</returns>
    public override string ToString() =>
        _dashArray is null
            ? KeywordName(_keyword)
            : "[" + string.Join(", ", _dashArray) + "] " + LineCapName(_lineCap);

    /// <summary>Returns the spec's string for <paramref name="keyword"/>.</summary>
    internal static string KeywordName(TokenStrokeStyleKeyword keyword) => keyword switch
    {
        TokenStrokeStyleKeyword.Solid => "solid",
        TokenStrokeStyleKeyword.Dashed => "dashed",
        TokenStrokeStyleKeyword.Dotted => "dotted",
        TokenStrokeStyleKeyword.Double => "double",
        TokenStrokeStyleKeyword.Groove => "groove",
        TokenStrokeStyleKeyword.Ridge => "ridge",
        TokenStrokeStyleKeyword.Outset => "outset",
        TokenStrokeStyleKeyword.Inset => "inset",
        _ => throw new ArgumentOutOfRangeException(nameof(keyword), keyword, "Not a stroke style keyword of spec 9.3.1."),
    };

    /// <summary>Returns the spec's string for <paramref name="lineCap"/>.</summary>
    internal static string LineCapName(TokenLineCap lineCap) => lineCap switch
    {
        TokenLineCap.Round => "round",
        TokenLineCap.Butt => "butt",
        TokenLineCap.Square => "square",
        _ => throw new ArgumentOutOfRangeException(nameof(lineCap), lineCap, "Not a line cap of spec 9.3.2."),
    };
}
