namespace AmberIndex;

/// <summary>The cause of a <see cref="TokenError"/>.</summary>
/// <remarks>
/// <para>
/// Severity: a kind is always an <see cref="TokenErrorSeverity.Error"/> unless its summary says otherwise. "A warning"
/// means a <see cref="TokenErrorSeverity.Warning"/> that <see cref="TokenLoadOptions.Strict"/> turns into an error;
/// "always a warning" stays a warning under <see cref="TokenLoadOptions.Strict"/> too. Content an error names is kept
/// as written. A token with an error about its value, type or references has no value; its handles keep their last
/// good one.
/// </para>
/// <para>A refused edit reports, in <see cref="TokenEditResult.Error"/>, the kind of the problem it would have created.</para>
/// <para>Members are only ever appended, so existing values never change.</para>
/// </remarks>
public enum TokenErrorKind
{
    /// <summary>Not JSON, truncated, more than one root value, a root that is not an object, or a byte order mark after the start.</summary>
    MalformedJson,

    /// <summary>The input is empty or holds only whitespace and comments.</summary>
    MissingRootValue,

    /// <summary>
    /// Bytes that are not well-formed UTF-8 or a string input with an unpaired surrogate (the document is unreadable),
    /// or a name or string escaping an unpaired surrogate (<c>"\ud800"</c>; only that token or group is affected).
    /// </summary>
    InvalidUtf8,

    /// <summary>The input starts with a UTF-16 or UTF-32 byte order mark; token files must be UTF-8.</summary>
    UnsupportedEncoding,

    /// <summary>A comment or trailing comma, always accepted and kept; reported only under <see cref="TokenLoadOptions.Strict"/>.</summary>
    StrictJsonViolation,

    /// <summary>Objects and arrays are nested more than 64 levels deep.</summary>
    NestingTooDeep,

    /// <summary>An object holds the same member name twice after unescaping; the last one is used. A warning.</summary>
    DuplicateKey,

    /// <summary>A token or group name contains <c>{</c>, <c>}</c> or <c>.</c> (spec 5.1.1); no path reaches it or its content.</summary>
    InvalidName,

    /// <summary>Two token or group names in one object differ only by case (spec 5.1); both load. Always a warning.</summary>
    CaseOnlyNameCollision,

    /// <summary>A token or group is named with the empty string, which no alias or path can reach. Always a warning.</summary>
    EmptyName,

    /// <summary>A token also holds child tokens or groups (spec 6.1); the children are kept but not listed.</summary>
    ValueAndChildren,

    /// <summary>A <c>$root</c> that is not a token or has children (spec 6.2), or a <c>$value</c> on the document's root object.</summary>
    InvalidRootToken,

    /// <summary>A group with no children that looks like a token missing its <c>$value</c> (spec 6.5). Always a warning.</summary>
    IncompleteToken,

    /// <summary>
    /// A non-<c>$</c> member whose value is not an object (such as <c>"comment"</c>), or a member a composite value does
    /// not define (spec 9.2). A warning.
    /// </summary>
    InvalidMember,

    /// <summary>A <c>$</c> member that is not a DTCG property for its position (spec 5.1.1); root <c>$schema</c> is accepted. A warning.</summary>
    UnknownProperty,

    /// <summary>
    /// <c>$description</c>, <c>$type</c>, <c>$deprecated</c> or <c>$extensions</c> of the wrong JSON kind (spec 5.2); a
    /// non-string <c>$type</c> leaves the tokens it would type with <see cref="MissingType"/>.
    /// </summary>
    InvalidPropertyValue,

    /// <summary>A token has no type of its own, from its reference target or from a group above it; a type is never guessed (spec 5.2.2, 6.3, 8).</summary>
    MissingType,

    /// <summary>A type the DTCG format does not define, such as <c>boolean</c> or <c>string</c>; the token is read as raw JSON. A warning.</summary>
    UnknownType,

    /// <summary>
    /// A value that does not fit its token's type, or a reference whose target has another type (spec 7.4.5, 8, 9). A
    /// string for a <c>color</c>, <c>dimension</c> or <c>duration</c> is a warning instead, and the token stays raw.
    /// </summary>
    TypeMismatch,

    /// <summary>A <c>number</c> with no finite <see cref="double"/>, such as <c>1e400</c>, or an edit writing NaN or an infinity.</summary>
    NumberOutOfRange,

    /// <summary>A value or <c>$extends</c> wholly in braces that is not a valid alias, such as <c>{}</c> or <c>{a..b}</c> (spec 7.4.5).</summary>
    InvalidAliasSyntax,

    /// <summary>An alias names no token: nothing has that path, or the member there is not a token (spec 7.1.1, 7.4.5).</summary>
    MissingAliasTarget,

    /// <summary>An alias names a group; for a group with a <c>$root</c> token the message suggests <c>{group.$root}</c> (spec 6.2, 7.1.1).</summary>
    AliasToGroup,

    /// <summary>A chain of aliases and <c>$ref</c> pointers, or a typed value's references, leads back to itself (spec 7.2.3, 6.7.4).</summary>
    CircularAlias,

    /// <summary>A <c>$ref</c> or <c>$extends</c> that is not a valid same-document JSON Pointer (spec 7.1.2, 7.4.5; RFC 6901).</summary>
    InvalidPointer,

    /// <summary>A <c>$ref</c> points at a group, a property such as <c>$type</c>, or other data, not a token or a place in its value.</summary>
    PointerTargetNotToken,

    /// <summary>An object has both <c>$value</c> and <c>$ref</c>.</summary>
    RefAndValue,

    /// <summary>A <c>$ref</c> points at a location that does not exist (spec 7.2.1, 7.4.5).</summary>
    MissingPointerTarget,

    /// <summary>A <c>$ref</c> or <c>$extends</c> names another file or a URL, which is never opened or fetched.</summary>
    ExternalReference,

    /// <summary>A group's <c>$extends</c> names no written group (spec 6.4.6); the group inherits nothing.</summary>
    MissingExtendsTarget,

    /// <summary>A group's <c>$extends</c> names a token or a token's property rather than a group (spec 6.4).</summary>
    ExtendsTargetNotGroup,

    /// <summary>Groups inherit from each other in a circle, through <c>$extends</c> or by extending a group that contains them (spec 6.4.4).</summary>
    CircularExtends,

    /// <summary>The document's <c>$extends</c> would expand past a limit that grows with its size; reported once, with no path.</summary>
    ExtendsTooLarge,

    /// <summary>A token's alias leads to a token in error, or into a cycle it is not part of; the message names that token.</summary>
    DependsOnBrokenToken,

    /// <summary>No token has the path an edit names, or a token a handle reads no longer exists.</summary>
    PathNotFound,

    /// <summary>A <c>dimension</c> unit other than <c>px</c> and <c>rem</c>, or a <c>duration</c> unit other than <c>ms</c> and <c>s</c> (spec 8.2, 8.5). A warning.</summary>
    UnknownUnit,

    /// <summary>A <c>color</c> whose <c>colorSpace</c> the Color Module does not list (Color Module 4.2). A warning.</summary>
    UnknownColorSpace,

    /// <summary>A <c>color</c>'s <c>hex</c> is not <c>#</c> and six hex digits; the color is read with <see cref="TokenColor.Hex"/> null. A warning.</summary>
    InvalidColorHex,

    /// <summary>A layer's new content could not be read (a reload stream or a watched file threw); the previous content stays.</summary>
    ReadFailed,

    /// <summary>A handle cannot convert its token's value, such as a fraction for an <see cref="Int32TokenHandle"/>.</summary>
    ConversionFailed,

    /// <summary>The document, or an edit's result, is larger than <see cref="TokenLoadOptions.MaxFileSize"/>; its bytes are kept unread.</summary>
    FileTooLarge,

    /// <summary>A token's whole-value reference chain is longer than <see cref="TokenLoadOptions.MaxAliasChainLength"/>.</summary>
    AliasChainTooLong,

    /// <summary>
    /// A <c>color</c>, <c>dimension</c> or <c>duration</c> in the pre-2025.10 string form (<c>"#f00"</c>, <c>"16px"</c>); the
    /// value is used. A warning. A <c>"#rrggbb"</c> or <c>"#rrggbbaa"</c> color, the form <see cref="TokenColorForm.Hex"/>
    /// writes, is reported only under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    LegacyValueForm,
}
