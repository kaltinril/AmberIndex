namespace AmberIndex;

/// <summary>The cause of a <see cref="TokenError"/>.</summary>
/// <remarks>Members are only ever appended, so existing values never change.</remarks>
public enum TokenErrorKind
{
    /// <summary>
    /// The input is not JSON, is truncated, holds more than one root value, has a root value that is not an
    /// object, or has a byte order mark anywhere but at the start.
    /// </summary>
    MalformedJson,

    /// <summary>The input is empty or holds only whitespace and comments: there is no JSON value at all.</summary>
    MissingRootValue,

    /// <summary>
    /// The input bytes are not well-formed UTF-8, or a string input holds an unpaired surrogate that has no
    /// UTF-8 form.
    /// </summary>
    InvalidUtf8,

    /// <summary>The input starts with a UTF-16 or UTF-32 byte order mark; token files must be UTF-8.</summary>
    UnsupportedEncoding,

    /// <summary>
    /// A <c>//</c> or <c>/* */</c> comment or a trailing comma, which standard JSON does not allow. The text is
    /// always accepted and kept; it is reported only when <see cref="TokenLoadOptions.Strict"/> is set.
    /// </summary>
    StrictJsonViolation,

    /// <summary>Objects and arrays are nested more than 64 levels deep.</summary>
    NestingTooDeep,
}
