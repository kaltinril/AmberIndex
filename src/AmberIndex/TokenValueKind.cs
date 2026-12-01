namespace AmberIndex;

/// <summary>What a token's resolved value is: a typed value, or the raw JSON of a type not resolved yet.</summary>
/// <remarks>
/// Members are only ever appended, as more types are resolved; a <c>switch</c> over this enum needs a default arm, and code
/// that must not change behavior when a type starts resolving branches on the <c>$type</c> string instead.
/// </remarks>
public enum TokenValueKind
{
    /// <summary>The value is read as raw JSON only: an official type not resolved yet, or a non-standard or vendor type.</summary>
    Raw,

    /// <summary>A <c>number</c> (spec 8.7), resolved to a <see cref="double"/>.</summary>
    Number,

    /// <summary>A <c>dimension</c> (spec 8.2), resolved to a <see cref="TokenDimension"/>.</summary>
    Dimension,

    /// <summary>A <c>duration</c> (spec 8.5), resolved to a <see cref="TokenDuration"/>.</summary>
    Duration,

    /// <summary>A <c>fontWeight</c> (spec 8.4), resolved to a <see cref="TokenFontWeight"/>.</summary>
    FontWeight,

    /// <summary>A <c>fontFamily</c> (spec 8.3), resolved to a <see cref="TokenFontFamily"/>.</summary>
    FontFamily,

    /// <summary>A <c>color</c> (spec 8.1), resolved to a <see cref="TokenColor"/>.</summary>
    Color,

    /// <summary>A <c>cubicBezier</c> (spec 8.6), resolved to a <see cref="TokenCubicBezier"/>.</summary>
    CubicBezier,
}
