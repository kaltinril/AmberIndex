namespace AmberIndex;

/// <summary>The JSON kind of a <see cref="RawTokenValue"/>, taken from the first byte of its text.</summary>
public enum RawValueKind
{
    /// <summary>A JSON object (<c>{</c>).</summary>
    Object,

    /// <summary>A JSON array (<c>[</c>).</summary>
    Array,

    /// <summary>A JSON string (<c>"</c>).</summary>
    String,

    /// <summary>A JSON number (<c>-</c> or a digit).</summary>
    Number,

    /// <summary>The literal <c>true</c>.</summary>
    True,

    /// <summary>The literal <c>false</c>.</summary>
    False,

    /// <summary>The literal <c>null</c>.</summary>
    Null,
}
