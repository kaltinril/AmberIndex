namespace AmberIndex;

/// <summary>
/// A <c>strokeStyle</c> keyword (spec 9.3.1), in the spec's order. Each has the meaning of the CSS line style of the
/// same name, so its exact rendering is up to the platform.
/// </summary>
public enum TokenStrokeStyleKeyword
{
    /// <summary><c>solid</c>.</summary>
    Solid,

    /// <summary><c>dashed</c>.</summary>
    Dashed,

    /// <summary><c>dotted</c>.</summary>
    Dotted,

    /// <summary><c>double</c>.</summary>
    Double,

    /// <summary><c>groove</c>.</summary>
    Groove,

    /// <summary><c>ridge</c>.</summary>
    Ridge,

    /// <summary><c>outset</c>.</summary>
    Outset,

    /// <summary><c>inset</c>.</summary>
    Inset,
}
