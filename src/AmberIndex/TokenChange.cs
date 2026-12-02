namespace AmberIndex;

/// <summary>One resolved value as a change event carries it.</summary>
public readonly struct TokenValue
{
    internal TokenValue(TokenValueKind kind, double number, float single, RawTokenValue raw, object? typed = null)
    {
        Kind = kind;
        Number = number;
        Single = single;
        Raw = raw;
        Typed = typed;
    }

    /// <summary>Gets what the value resolves to: <see cref="TokenValueKind.Number"/> for a <c>number</c>, else raw.</summary>
    public TokenValueKind Kind { get; }

    /// <summary>Gets the token's type as written, such as <c>number</c> or <c>color</c>.</summary>
    public string? Type => Raw.Type;

    /// <summary>Gets the number when <see cref="Kind"/> is <see cref="TokenValueKind.Number"/>.</summary>
    public double Number { get; }

    // The float the number's text rounds to (ResolvedToken.Single): two texts can read as one double but different floats.
    internal float Single { get; }

    /// <summary>Gets the value as written where it resolves; always set.</summary>
    public RawTokenValue Raw { get; }

    // The resolved typed value (ResolvedToken.Typed), shared by every token resolving to the same place, so a diff compares
    // what the value resolves to, not its text.
    internal object? Typed { get; }
}

/// <summary>How a token's resolved value changed.</summary>
public enum TokenChangeKind
{
    /// <summary>The path has a value now and had none before.</summary>
    Added,

    /// <summary>The path had a value before and has none now.</summary>
    Removed,

    /// <summary>The path's value, type or kind differs.</summary>
    Updated,
}

/// <summary>One path whose resolved value changed, with its old and new value.</summary>
public readonly struct TokenChange
{
    internal TokenChange(string path, TokenChangeKind kind, TokenValue? oldValue, TokenValue? newValue)
    {
        Path = path;
        Kind = kind;
        OldValue = oldValue;
        NewValue = newValue;
    }

    /// <summary>Gets the dot path of the token.</summary>
    public string Path { get; }

    /// <summary>Gets how the value changed.</summary>
    public TokenChangeKind Kind { get; }

    /// <summary>Gets the value before the change; null when <see cref="Kind"/> is <see cref="TokenChangeKind.Added"/>.</summary>
    public TokenValue? OldValue { get; }

    /// <summary>Gets the value after the change; null when <see cref="Kind"/> is <see cref="TokenChangeKind.Removed"/>.</summary>
    public TokenValue? NewValue { get; }
}
