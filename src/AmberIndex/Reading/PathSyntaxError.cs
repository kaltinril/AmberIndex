namespace AmberIndex.Reading;

/// <summary>
/// Why a token path, a member name, a curly-brace reference or a <c>$ref</c> JSON Pointer is not well formed. Content
/// problems are reported, never thrown: the caller maps them onto <c>TokenErrorKind</c> (InvalidName, EmptyName,
/// InvalidAliasSyntax, InvalidPointer, ExternalReference).
/// </summary>
internal enum PathSyntaxError
{
    /// <summary>Well formed.</summary>
    None,

    /// <summary>Nothing to parse: an empty dot path, an empty <c>$ref</c> or the reference <c>{}</c>.</summary>
    Empty,

    /// <summary>An empty segment in a path or reference: <c>a..b</c>, <c>.a</c>, <c>a.</c>.</summary>
    EmptySegment,

    /// <summary>A member named <c>""</c>: legal (spec 5.1) but unreachable, so a warning and the member is kept.</summary>
    EmptyName,

    /// <summary>A name or segment beginning with <c>$</c> (spec 5.1.1); <c>$root</c> may, as the last segment only.</summary>
    LeadingDollar,

    /// <summary>A name or segment containing <c>{</c>, <c>}</c> or <c>.</c> (spec 5.1.1), such as <c>{a{b}</c>.</summary>
    InvalidCharacter,

    /// <summary><c>$root</c> anywhere but the last segment (spec 6.2).</summary>
    MisplacedRoot,

    /// <summary>A fragment that is not a pointer: <c>#</c> not followed by <c>/</c> (spec 7.4.1).</summary>
    MissingPointerPrefix,

    /// <summary><c>#</c> alone, a pointer to the whole document.</summary>
    WholeDocumentPointer,

    /// <summary>A <c>$ref</c> not starting with <c>#</c>, which names another resource (RFC 3986), never opened.</summary>
    ExternalReference,

    /// <summary>A <c>~</c> in a pointer not followed by <c>0</c> or <c>1</c> (RFC 6901 section 3).</summary>
    InvalidPointerEscape,
}
