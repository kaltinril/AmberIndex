using System;

namespace AmberIndex;

/// <summary>A resolved <c>border</c> value (spec 9.4): a color, a width and a stroke style.</summary>
/// <remarks>
/// Equality compares every member with its own type's equality, so as written. <c>default(TokenBorder)</c> holds the
/// default of each member.
/// </remarks>
public readonly struct TokenBorder : IEquatable<TokenBorder>
{
    /// <summary>Creates a border.</summary>
    /// <param name="color">The border's color.</param>
    /// <param name="width">The border's width or thickness.</param>
    /// <param name="style">The border's stroke style.</param>
    public TokenBorder(TokenColor color, TokenDimension width, TokenStrokeStyle style)
    {
        Color = color;
        Width = width;
        Style = style;
    }

    /// <summary>Gets the border's color.</summary>
    public TokenColor Color { get; }

    /// <summary>Gets the border's width or thickness.</summary>
    public TokenDimension Width { get; }

    /// <summary>Gets the border's stroke style.</summary>
    public TokenStrokeStyle Style { get; }

    /// <summary>Compares two borders; see <see cref="Equals(TokenBorder)"/>.</summary>
    /// <param name="left">The first border.</param>
    /// <param name="right">The second border.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public static bool operator ==(TokenBorder left, TokenBorder right) => left.Equals(right);

    /// <summary>Compares two borders; see <see cref="Equals(TokenBorder)"/>.</summary>
    /// <param name="left">The first border.</param>
    /// <param name="right">The second border.</param>
    /// <returns><see langword="true"/> if any member differs.</returns>
    public static bool operator !=(TokenBorder left, TokenBorder right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="other"/> has the same color, width and style.</summary>
    /// <param name="other">The border to compare with.</param>
    /// <returns><see langword="true"/> if every member is equal.</returns>
    public bool Equals(TokenBorder other) => Color.Equals(other.Color) && Width.Equals(other.Width) && Style.Equals(other.Style);

    /// <summary>Returns whether <paramref name="obj"/> is an equal <see cref="TokenBorder"/>.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="TokenBorder"/> with equal members.</returns>
    public override bool Equals(object? obj) => obj is TokenBorder other && Equals(other);

    /// <summary>Returns a hash consistent with <see cref="Equals(TokenBorder)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Color, Width, Style);

    /// <summary>Returns the width, style and color, such as <c>3px solid srgb(0 0 0)</c>, for display; not CSS.</summary>
    /// <returns>The border as text.</returns>
    public override string ToString() => Width + " " + Style + " " + Color;
}
