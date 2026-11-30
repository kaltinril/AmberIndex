using System;

namespace AmberIndex;

/// <summary>
/// One shadow of a <see cref="TokenShadow"/> (a "shadow object", spec 9.6): a color, horizontal and vertical offsets,
/// a blur radius, a spread and whether it is drawn inside the shape.
/// </summary>
/// <remarks>
/// The dimensions are not range-checked (a <c>dimension</c> may be negative, spec 8.2), so a negative spread
/// contracts the shadow. Equality compares every member with its own type's equality, so as written; a file's absent
/// <c>inset</c> and <c>"inset": false</c> are the same value. <c>default(TokenShadowItem)</c> holds the default of each
/// member.
/// </remarks>
public readonly struct TokenShadowItem : IEquatable<TokenShadowItem>
{
    /// <summary>Creates a drop shadow, drawn outside the shape (<see cref="Inset"/> is <see langword="false"/>).</summary>
    /// <param name="color">The shadow's color.</param>
    /// <param name="offsetX">The horizontal offset from the element.</param>
    /// <param name="offsetY">The vertical offset from the element.</param>
    /// <param name="blur">The blur radius.</param>
    /// <param name="spread">How far the shadow is expanded (positive) or contracted (negative).</param>
    public TokenShadowItem(TokenColor color, TokenDimension offsetX, TokenDimension offsetY, TokenDimension blur, TokenDimension spread)
        : this(color, offsetX, offsetY, blur, spread, inset: false)
    {
    }

    /// <summary>Creates a shadow, inner or drop.</summary>
    /// <param name="color">The shadow's color.</param>
    /// <param name="offsetX">The horizontal offset from the element.</param>
    /// <param name="offsetY">The vertical offset from the element.</param>
    /// <param name="blur">The blur radius.</param>
    /// <param name="spread">How far the shadow is expanded (positive) or contracted (negative).</param>
    /// <param name="inset"><see langword="true"/> for an inner shadow; <see langword="false"/> for a drop shadow.</param>
    public TokenShadowItem(TokenColor color, TokenDimension offsetX, TokenDimension offsetY, TokenDimension blur, TokenDimension spread, bool inset)
    {
        Color = color;
        OffsetX = offsetX;
        OffsetY = offsetY;
        Blur = blur;
        Spread = spread;
        Inset = inset;
    }

    /// <summary>Gets the shadow's color.</summary>
    public TokenColor Color { get; }

    /// <summary>Gets the horizontal offset from the element.</summary>
    public TokenDimension OffsetX { get; }

    /// <summary>Gets the vertical offset from the element.</summary>
    public TokenDimension OffsetY { get; }

    /// <summary>Gets the blur radius.</summary>
    public TokenDimension Blur { get; }

    /// <summary>Gets how far the shadow is expanded (positive) or contracted (negative).</summary>
    public TokenDimension Spread { get; }

    /// <summary>Gets whether the shadow is inside the shape (an inner shadow) rather than outside it (a drop shadow).</summary>
    public bool Inset { get; }

    /// <summary>Compares two shadows; see <see cref="Equals(TokenShadowItem)"/>.</summary>
    /// <param name="left">The first shadow.</param>
    /// <param name="right">The second shadow.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public static bool operator ==(TokenShadowItem left, TokenShadowItem right) => left.Equals(right);

    /// <summary>Compares two shadows; see <see cref="Equals(TokenShadowItem)"/>.</summary>
    /// <param name="left">The first shadow.</param>
    /// <param name="right">The second shadow.</param>
    /// <returns><see langword="true"/> if any member differs.</returns>
    public static bool operator !=(TokenShadowItem left, TokenShadowItem right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same color, offsets, blur, spread and inset.</summary>
    /// <param name="other">The shadow to compare with.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public bool Equals(TokenShadowItem other) =>
        Color.Equals(other.Color)
        && OffsetX.Equals(other.OffsetX)
        && OffsetY.Equals(other.OffsetY)
        && Blur.Equals(other.Blur)
        && Spread.Equals(other.Spread)
        && Inset == other.Inset;

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenShadowItem"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenShadowItem"/> with equal members.</returns>
    public override bool Equals(object? obj) => obj is TokenShadowItem other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenShadowItem)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Color, OffsetX, OffsetY, Blur, Spread, Inset);

    /// <summary>
    /// Returns <c>inset</c> when it applies, then the offsets, blur, spread and color, such as
    /// <c>0px 2px 4px 0px srgb(0 0 0 / 0.5)</c>, for display; not CSS.
    /// </summary>
    /// <returns>The shadow as text.</returns>
    public override string ToString() =>
        (Inset ? "inset " : string.Empty) + OffsetX + " " + OffsetY + " " + Blur + " " + Spread + " " + Color;
}
