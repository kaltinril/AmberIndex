namespace AmberIndex.Internal.Values;

/// <summary>
/// One sub-value of a composite value that the resolver must resolve before the value can parse. The composite
/// parsers of <see cref="TokenValueParsers"/> list these exactly when they fail with
/// <see cref="ValueParseError.UnresolvedReference"/>, in member order (the spec's order, not the file's), array
/// elements in document order.
/// </summary>
/// <remarks>
/// A curly-brace alias counts as a reference where the spec lets one stand for the sub-value (a composite sub-value or
/// an element of a composite array, matrix A18); a <c>{"$ref": ...}</c> object counts anywhere (spec 7.3). A
/// reference inside a nested composite (a <c>border</c>'s <c>style</c>) is listed with its full pointer, not as the
/// nested value.
/// </remarks>
internal readonly struct ValueReference
{
    public ValueReference(string pointer, string? type, bool isReference, ValueReferenceSyntax syntax, int start, int length)
    {
        Pointer = pointer;
        Type = type;
        IsReference = isReference;
        Syntax = syntax;
        Start = start;
        Length = length;
    }

    /// <summary>
    /// Gets the RFC 6901 JSON Pointer from the token's <c>$value</c> to the sub-value: <c>""</c> for the whole value,
    /// <c>/color</c>, <c>/dashArray/0</c>, <c>/1/position</c>, <c>/style/dashArray/0</c>. Member names need no escaping.
    /// </summary>
    public string Pointer { get; }

    /// <summary>
    /// Gets the DTCG type the resolved sub-value must have (spec 9.3 to 9.8): the type an alias must name, and the type
    /// to parse the substituted value as. For an element of a <c>shadow</c> or <c>gradient</c> array it is that
    /// composite's own type: an alias must name a token of that type (9.6, 9.7), and a <c>$ref</c> must point at one
    /// shadow object or gradient stop. <see langword="null"/> where no DTCG type fits (<c>inset</c>, <c>lineCap</c>, a
    /// whole <c>dashArray</c>), which only a <c>$ref</c> can fill.
    /// </summary>
    public string? Type { get; }

    /// <summary>
    /// Gets whether the sub-value is itself a reference (an alias string or a <c>$ref</c> object) to substitute whole;
    /// <see langword="false"/> when it is a value of <see cref="Type"/> that holds <c>$ref</c> objects inside (spec
    /// 7.3), to resolve as a token of that type would be.
    /// </summary>
    public bool IsReference { get; }

    /// <summary>
    /// Gets how the reference is written: a curly-brace alias, or a <c>$ref</c> object. A sub-value that only holds
    /// references (<see cref="IsReference"/> false) is <see cref="ValueReferenceSyntax.Pointer"/>, the only kind that
    /// can sit inside a single-value type (matrix A18).
    /// </summary>
    public ValueReferenceSyntax Syntax { get; }

    /// <summary>Gets the offset of the sub-value's first byte within the parsed value's <see cref="RawTokenValue.Utf8"/>.</summary>
    public int Start { get; }

    /// <summary>Gets the sub-value's length in bytes.</summary>
    public int Length { get; }

    /// <summary>Returns the pointer, type and form, for test and debug output.</summary>
    public override string ToString() =>
        "'" + Pointer + "' " + (Type ?? "(untyped)") + " " + Syntax + (IsReference ? " reference" : " holding references");
}

/// <summary>How a <see cref="ValueReference"/> is written.</summary>
internal enum ValueReferenceSyntax
{
    /// <summary>A curly-brace alias string, <c>"{a.b}"</c> (spec 7.1.1).</summary>
    Curly,

    /// <summary>A JSON Pointer object whose one member is a string <c>$ref</c>, <c>{"$ref": "#/a/$value"}</c> (spec 7.1.2).</summary>
    Pointer,
}
