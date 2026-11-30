namespace AmberIndex.Internal.Values;

/// <summary>
/// Why <see cref="TokenValueParsers"/> did not produce a typed value, or the one warning a successful parse can
/// carry. The resolver turns these into <c>TokenError</c>s; the intended mapping onto <c>TokenErrorKind</c> is in
/// plan/phase-10-more-value-types.md (Decisions).
/// </summary>
/// <remarks>
/// <para>
/// A parse fails with one reason. When a value has several problems, the parser checks its members in a fixed order,
/// not the order they appear in the file: <c>dimension</c> and <c>duration</c> check <c>value</c>, then <c>unit</c>;
/// <c>color</c> checks <c>colorSpace</c>, <c>components</c>, <c>alpha</c>, then the component count and ranges.
/// Inside an array the first bad element in document order wins. Throughout, an error-class reason replaces a
/// Violation-class one (<see cref="UnknownUnit"/>, <see cref="UnknownColorSpace"/>), so an "unknown but maybe
/// future" spelling never hides a real error. Duplicate members are read last one wins (D-07), so an earlier bad
/// duplicate is not reported.
/// </para>
/// <para>
/// <see cref="LegacyStringForm"/> and <see cref="InvalidHex"/> are warnings that accompany a successful parse;
/// every other member except <see cref="None"/> is a failure.
/// </para>
/// </remarks>
internal enum ValueParseError
{
    /// <summary>The value parsed and needs no warning.</summary>
    None,

    /// <summary>
    /// The value parsed, but from a pre-2025.10 string form (<c>"#ff0000"</c> color, <c>"16px"</c> dimension,
    /// <c>"200ms"</c> duration): spec 6.8 asks for warnings on deprecated patterns (conformance matrix A27). A
    /// warning: the parse succeeds.
    /// </summary>
    LegacyStringForm,

    /// <summary>
    /// The raw text is not exactly one well-formed JSON value, or is <c>default(RawTokenValue)</c>. A reader-produced
    /// value never is; this keeps the parsers total.
    /// </summary>
    MalformedJson,

    /// <summary>
    /// A string or member name in the value cannot be decoded: an escaped lone surrogate (<c>"\ud800"</c>) or bytes
    /// that are not UTF-8. RFC 8259 8.1 and 8.2; the text is kept, but no typed value can be read from it.
    /// </summary>
    InvalidString,

    /// <summary>
    /// The value or one of its members has the wrong JSON kind: a <c>dimension</c> that is not an object (8.2), a
    /// <c>value</c> or <c>alpha</c> that is not a number (8.2, 8.5, Color Module 4.1), <c>components</c> that is not
    /// an array, a <c>fontFamily</c> entry that is not a string (8.3), a <c>cubicBezier</c> element that is not a
    /// number (8.6).
    /// </summary>
    WrongJsonKind,

    /// <summary>
    /// A required member is absent: <c>value</c> or <c>unit</c> (8.2, 8.2.1 "still required even if
    /// <c>$value.value</c> is 0", 8.5), <c>colorSpace</c> or <c>components</c> (Color Module 4.1).
    /// </summary>
    MissingProperty,

    /// <summary>
    /// A <c>dimension</c> unit other than <c>px</c> and <c>rem</c> (8.2), or a <c>duration</c> unit other than
    /// <c>ms</c> and <c>s</c> (8.5); compared case-sensitively. Violation class: the token is kept raw.
    /// </summary>
    UnknownUnit,

    /// <summary>
    /// A <c>colorSpace</c> the Color Module does not list (4.2; 4.3 says later versions may add spaces); compared
    /// case-sensitively. Violation class: the token is kept raw.
    /// </summary>
    UnknownColorSpace,

    /// <summary>
    /// A string that is not one of the allowed keywords: a <c>fontWeight</c> name not in the table of 8.4, which
    /// "MUST be rejected" including case variants; a color component string other than <c>"none"</c> (Color
    /// Module 4.1).
    /// </summary>
    InvalidKeyword,

    /// <summary>
    /// A number outside the range the spec sets: a <c>fontWeight</c> outside [1, 1000] (8.4), a <c>cubicBezier</c>
    /// x coordinate outside [0, 1] (8.6), a color component outside its space's range or an <c>alpha</c> outside
    /// [0, 1] (Color Module 4.1, 4.2). Checked on the nearest <see cref="double"/> to the lexeme (A30).
    /// </summary>
    OutOfRange,

    /// <summary>
    /// An array of the wrong length: <c>components</c> not of three entries (Color Module 4.2, every space has three),
    /// a <c>cubicBezier</c> not of four numbers (8.6), an empty <c>fontFamily</c> array (8.3).
    /// </summary>
    WrongArrayLength,

    /// <summary>
    /// A <c>hex</c> fallback that is not a string of <c>#</c> and six hex digits (Color Module 4.1: "6 digit CSS hex
    /// color notation"). A warning: AmberIndex never uses the fallback, so the color parses from its components with
    /// <see cref="TokenColor.Hex"/> null.
    /// </summary>
    InvalidHex,

    /// <summary>A number lexeme with no finite <see cref="double"/> (<c>1e400</c>): an implementation limit (A30), not a spec error.</summary>
    NumberOutOfRange,

    /// <summary>
    /// A curly-brace reference string (<c>"{a.b}"</c>) inside a non-composite value, such as a dimension's
    /// <c>value</c> or a color component. Spec 7.3: property-level references need <c>$ref</c>; matrix A18 reads it
    /// as an invalid value, not a reference.
    /// </summary>
    ReferenceNotAllowed,

    /// <summary>
    /// The value is a whole-value alias (<c>"{a.b}"</c>), or holds a <c>{"$ref": ...}</c> object at the top or at a
    /// position spec 7.3 allows; the resolver must substitute the reference before parsing. Not a spec error.
    /// </summary>
    UnresolvedReference,
}
