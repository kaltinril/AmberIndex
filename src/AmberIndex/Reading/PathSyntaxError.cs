namespace AmberIndex.Reading;

/// <summary>
/// Why a token path, a member name, a curly-brace reference or a <c>$ref</c> JSON Pointer is not
/// well formed. These are content problems, reported and never thrown; the error-reporting code maps
/// them onto <c>TokenErrorKind</c> (InvalidName, EmptyName, InvalidAliasSyntax, InvalidPointer,
/// ExternalReference). "Spec" is the DTCG Format Module 2025.10; "A" numbers are the rulings in
/// plan/done/phase-01-appendix/dtcg-conformance-matrix.md.
/// </summary>
internal enum PathSyntaxError
{
    /// <summary>Well formed.</summary>
    None,

    /// <summary>
    /// Nothing to parse: an empty dot path, an empty <c>$ref</c> string, or the curly reference
    /// <c>{}</c> (object model section 3 parse rules; A16).
    /// </summary>
    Empty,

    /// <summary>
    /// An empty segment in a dot path or curly reference: <c>a..b</c>, <c>.a</c>, <c>a.</c>
    /// (object model section 3 parse rules; A16: an invalid-reference error).
    /// </summary>
    EmptySegment,

    /// <summary>
    /// A member named <c>""</c>. Legal under spec 5.1 (any valid JSON string), but no dot path or alias
    /// can reach it, so it is an Advisory warning, not an error (A16; object model section 5,
    /// <c>EmptyName</c>). Reported distinctly so the caller can keep the member.
    /// </summary>
    EmptyName,

    /// <summary>
    /// A name or path segment that begins with <c>$</c> (spec 5.1.1: names "MUST NOT begin with the $
    /// character"; A09). <c>$root</c> is the one segment that may, and only as the last one.
    /// </summary>
    LeadingDollar,

    /// <summary>
    /// A name or path segment containing <c>{</c>, <c>}</c> or <c>.</c> (spec 5.1.1: they "MUST NOT be
    /// used anywhere in a token or group name"), including a whole-brace string with another brace
    /// inside, such as <c>{a{b}</c> or <c>{a}{b}</c> (A16).
    /// </summary>
    InvalidCharacter,

    /// <summary>
    /// <c>$root</c> anywhere but the last segment: a root token has no children (spec 6.2, 6.7.2;
    /// object model section 3).
    /// </summary>
    MisplacedRoot,

    /// <summary>
    /// A same-document <c>$ref</c> whose fragment is not a pointer: <c>#</c> not followed by <c>/</c>, as
    /// in <c>#a</c> (spec 7.4.1 "Root reference: #/"; A06 (2)).
    /// </summary>
    MissingPointerPrefix,

    /// <summary><c>#</c> alone, a pointer to the whole document (A06 (2)).</summary>
    WholeDocumentPointer,

    /// <summary>
    /// A <c>$ref</c> that does not start with <c>#</c>, so it names another resource
    /// (<c>other.tokens.json#/a</c>, <c>https://...</c>, and <c>/a</c>, an absolute-path reference under
    /// RFC 3986): kept raw and never opened or fetched (A06 (1); object model section 3).
    /// </summary>
    ExternalReference,

    /// <summary>
    /// A <c>~</c> in a pointer not followed by <c>0</c> or <c>1</c> (RFC 6901 section 3; spec 7.4.1;
    /// A06 (3)).
    /// </summary>
    InvalidPointerEscape,
}
