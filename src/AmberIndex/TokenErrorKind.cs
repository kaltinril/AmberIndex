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
    /// UTF-8 form; either makes the whole document unreadable. Also a name or string value written with an escaped
    /// unpaired surrogate (<c>"\ud800"</c>), which is valid JSON text but not Unicode text; that error carries the
    /// path of the token or group it is in, and the rest of the document still loads.
    /// </summary>
    InvalidUtf8,

    /// <summary>The input starts with a UTF-16 or UTF-32 byte order mark; token files must be UTF-8.</summary>
    UnsupportedEncoding,

    /// <summary>
    /// A <c>//</c> or <c>/* */</c> comment or a trailing comma, which standard JSON does not allow. The text is
    /// always accepted and kept; it is reported only when <see cref="TokenLoadOptions.Strict"/> is set, with the path
    /// of the token or group it sits in (none before or after the root object).
    /// </summary>
    StrictJsonViolation,

    /// <summary>Objects and arrays are nested more than 64 levels deep.</summary>
    NestingTooDeep,

    /// <summary>
    /// An object holds the same member name more than once, compared after unescaping. Every occurrence is kept as
    /// written and the last one is used; each earlier occurrence is reported at the one that replaces it. A warning,
    /// or an error under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    DuplicateKey,

    /// <summary>
    /// A token or group name contains <c>{</c>, <c>}</c> or <c>.</c> (spec 5.1.1). The member is kept, but no path
    /// reaches it or anything inside it. Its content is raw: only duplicate names, escaped unpaired surrogates and
    /// <see cref="TokenLoadOptions.Strict"/> comment findings inside it are reported, at the enclosing token or group.
    /// Always an error.
    /// </summary>
    InvalidName,

    /// <summary>
    /// Two token or group names in one object differ only by case. Both load as separate tokens (spec 5.1); always a
    /// warning, even under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    CaseOnlyNameCollision,

    /// <summary>
    /// A token or group is named with the empty string: legal JSON, but no alias or dot path can reach it. Its content
    /// is raw: only duplicate names, escaped unpaired surrogates and <see cref="TokenLoadOptions.Strict"/> comment
    /// findings inside it are reported, at the enclosing group. Always a warning.
    /// </summary>
    EmptyName,

    /// <summary>
    /// A token (an object with <c>$value</c>, or a <c>$ref</c> object) also holds a child token or group (spec 6.1).
    /// The children are kept but not listed, and their content is raw: only duplicate names, escaped unpaired
    /// surrogates and <see cref="TokenLoadOptions.Strict"/> comment findings inside them are reported, at the token.
    /// Always an error.
    /// </summary>
    ValueAndChildren,

    /// <summary>
    /// A <c>$root</c> member that is not a token with a value, or that holds child tokens or groups (spec 6.2), or a
    /// <c>$value</c> on the document's root object, which is a group. A <c>$root</c> object that is not a token is
    /// reported with its own path, such as <c>accent.$root</c>, which no dot path reaches; its content is raw. Always an
    /// error.
    /// </summary>
    InvalidRootToken,

    /// <summary>
    /// A group with no tokens or groups looks like a token missing its <c>$value</c>: it has <c>$type</c>, or members
    /// named <c>value</c> or <c>type</c> (spec 6.5). Always a warning.
    /// </summary>
    IncompleteToken,

    /// <summary>
    /// A member without a <c>$</c> whose value is not an object, such as a <c>"comment"</c>, in a group or a token. It
    /// is kept as written; notes belong in <c>$description</c> and tool data in <c>$extensions</c>. Also a member a
    /// composite value, shadow object or gradient stop does not define (spec 9.2): it is kept as written and the value is
    /// read without it. A warning, or an error under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    InvalidMember,

    /// <summary>
    /// A <c>$</c>-prefixed member that is not a DTCG property for its position (spec 5.1.1), kept as written and
    /// never read as a token or group. <c>$schema</c> on the document's root object is accepted silently. A warning,
    /// or an error under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    UnknownProperty,

    /// <summary>
    /// A DTCG property has the wrong JSON kind: <c>$description</c> not a string (spec 5.2.1), <c>$type</c> not a
    /// string (spec 5.2.2), <c>$deprecated</c> not <c>true</c>, <c>false</c> or a string (spec 5.2.4), or
    /// <c>$extensions</c> not an object (spec 5.2.3). The property is kept as written. The token's value is still read,
    /// except after a <c>$type</c> that is not a string: that token has no type, and the tokens of a group whose nearest
    /// <c>$type</c> it is are reported as <see cref="MissingType"/>. Always an error.
    /// </summary>
    InvalidPropertyValue,

    /// <summary>
    /// A token has no type: no <c>$type</c> of its own, no whole-value alias or <c>$ref</c> whose target has a type, and
    /// no <c>$type</c> on a group above it, or the nearest one is not a string (spec 5.2.2, 6.3, 8), including a type
    /// found only on an ancestor of an <c>$extends</c> target (conformance matrix A12). A type is never guessed from the
    /// value. Always an error. An edit is refused with this kind when the token would have no type after it, or when its
    /// reference chain ends at a token with no type.
    /// </summary>
    MissingType,

    /// <summary>
    /// A token's type is not one the DTCG format defines (spec 8, 9), such as the non-standard <c>boolean</c> and
    /// <c>string</c> or a vendor type; type names are case-sensitive. The token is kept and read as raw JSON. Reported
    /// where the token's own or inherited <c>$type</c> names it; a warning, or an error under
    /// <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    UnknownType,

    /// <summary>
    /// A value does not fit its token's resolved type: a <c>number</c> token whose value is not a number (spec 8.7), a
    /// <c>$value</c> of <c>null</c> for any type, or an alias or pointer whose token has its own <c>$type</c> and whose
    /// target has another type (spec 7.4.5; types are compared by name, for every type). The token has no value, and the
    /// finding is always an error. Also a value of a type resolved to a typed value (every official type) that does not fit it, such as a missing <c>unit</c> (spec 8.2,
    /// 8.5), a <c>fontWeight</c> name the spec does not list (8.4) or a color component out of its space's range (Color
    /// Module 4.2), a composite missing a sub-value (spec 9) or an alias in a composite naming a token of another type than
    /// its sub-value's: always an error, and the token has no value. Also any JSON string for a <c>color</c>,
    /// <c>dimension</c> or <c>duration</c>, or a composite sub-value written so, the pre-2025.10 form (<c>"16px"</c>,
    /// <c>"#ff0000"</c>) or not: those are a warning, or an error under <see cref="TokenLoadOptions.Strict"/>, and the
    /// token keeps its raw value, while typed reads keep its last good typed value. An edit is refused with this kind when the
    /// value does not fit the token's type, and when it sets a value on a token whose value comes from a <c>$ref</c>
    /// pointer.
    /// </summary>
    TypeMismatch,

    /// <summary>
    /// A <c>number</c> has no finite <see cref="double"/>: a lexeme such as <c>1e400</c>, an implementation limit rather
    /// than a spec error (conformance matrix A30). The text is kept as written. Always an error. An edit is refused with
    /// this kind when the number to write is NaN or an infinity, which JSON cannot represent (RFC 8259 section 6).
    /// </summary>
    NumberOutOfRange,

    /// <summary>
    /// A value is written wholly in braces but is not a valid alias (spec 7.4.5): <c>{}</c>, an empty segment
    /// (<c>{a..b}</c>), a brace inside (<c>{a{b}</c>), or a <c>$</c> segment other than a final <c>$root</c>
    /// (<c>{a.$value}</c>). The token has no value. Also reported at a group whose <c>$extends</c> is written so; that
    /// group inherits nothing. Always an error.
    /// </summary>
    InvalidAliasSyntax,

    /// <summary>
    /// An alias names no token: nothing has that path, or it names a member that is not a token, such as a note or an
    /// array index (spec 7.1.1, 7.4.5, 7.5.2). Reported at the alias, including an alias inside a composite value that a
    /// <c>$ref</c> pointer walks through, reported at the token that holds the pointer. The token has no value. Always an
    /// error.
    /// </summary>
    MissingAliasTarget,

    /// <summary>
    /// An alias names a group; an alias can only name a token (spec 7.1.1). For a group with a <c>$root</c> token, the
    /// message suggests <c>{group.$root}</c> (spec 6.2). Also an alias a composite value holds for a sub-value. The token
    /// has no value. Always an error.
    /// </summary>
    AliasToGroup,

    /// <summary>
    /// A token's chain of references, curly-brace aliases and <c>$ref</c> pointers alike, leads back to itself (spec
    /// 7.2.3, 6.7.4). Reported at every token in the cycle, each message naming the cycle's first ten tokens or references
    /// and how many more; none of them has a value. A <c>{"$ref"}</c> written inside a token's value that is part of a
    /// cycle makes that token circular too, with no value, at the first such reference in its value, whether or not
    /// anything walks into it; tokens that reference such a token, or walk into the loop, are
    /// <see cref="DependsOnBrokenToken"/>. Also a typed value that contains itself once the references inside it are
    /// substituted (a <c>{"$ref"}</c> naming the token that holds it, or values naming each other's tokens; spec 6.7.4):
    /// reported at every token whose value holds part of the loop. Always an error.
    /// </summary>
    CircularAlias,

    /// <summary>
    /// A <c>$ref</c> is not a valid same-document JSON Pointer (spec 7.1.2, 7.4.5): it lacks the <c>#/</c> prefix, is
    /// <c>#</c> alone or empty, or has a <c>~</c> not followed by <c>0</c> or <c>1</c> (RFC 6901). The token has no
    /// value. Also reported at a group whose <c>$extends</c> is such a pointer; that group inherits nothing. Always an
    /// error.
    /// </summary>
    InvalidPointer,

    /// <summary>
    /// A <c>$ref</c> points at something that is not a token or a location in a token's value: a group, a property such as
    /// <c>$type</c> or <c>$description</c>, or other data (conformance matrix A07). The token has no value. Always an
    /// error.
    /// </summary>
    PointerTargetNotToken,

    /// <summary>
    /// An object has both <c>$value</c> and <c>$ref</c> (conformance matrix A07); both are kept as written, and the token
    /// has no value. Always an error.
    /// </summary>
    RefAndValue,

    /// <summary>
    /// A <c>$ref</c> points at a location that does not exist: no token at that path, or no member or array index at that
    /// place in its value (spec 7.2.1, 7.4.5). The token has no value. Always an error.
    /// </summary>
    MissingPointerTarget,

    /// <summary>
    /// A <c>$ref</c> names another file or a URL. Only same-document pointers (<c>#/...</c>) are read; nothing is ever
    /// opened or fetched, and the text is kept as written (conformance matrix A06). The token has no value. Also reported
    /// at a group whose <c>$extends</c> is not a same-document reference, including a group path written without braces,
    /// which is read as a pointer (matrix A10); that group inherits nothing. Always an error.
    /// </summary>
    ExternalReference,

    /// <summary>
    /// A group's <c>$extends</c> names no written group: nothing has that path, or only an inherited group does (a target
    /// must be written in the file; spec 6.4.6). The group keeps its own content and inherits nothing. Always an error.
    /// </summary>
    MissingExtendsTarget,

    /// <summary>
    /// A group's <c>$extends</c> names a token or a token's property rather than a group (spec 6.4: "$extends MUST NOT
    /// reference a token"). The group keeps its own content and inherits nothing. Always an error.
    /// </summary>
    ExtendsTargetNotGroup,

    /// <summary>
    /// Groups inherit from each other in a circle: through <c>$extends</c>, or by extending a group that contains them
    /// (spec 6.4.4, 6.7.4; conformance matrix A14). Reported at every group in the cycle, each message naming up to ten
    /// of them: at its <c>$extends</c> when that names a group in the cycle, which is then ignored, and otherwise at its
    /// name, keeping an <c>$extends</c> to a group outside the cycle. Each keeps its own content. Always an error.
    /// </summary>
    CircularExtends,

    /// <summary>
    /// The document's <c>$extends</c> would expand past a limit that grows with the size of the document: more inherited
    /// tokens and groups than the cap, since groups that extend groups that themselves hold extending groups can double the
    /// merged result at every level (inheriting stops there, so some inherited paths are missing, which ones following
    /// document order); or problems at inherited tokens naming more path text than the file allows, since every inherited
    /// copy has its own path (problems at further inherited paths are then not listed). Reported once, for the whole
    /// document. Always an error.
    /// </summary>
    ExtendsTooLarge,

    /// <summary>
    /// A token's alias leads to a token in error, or into a circular chain without being part of it, so it has no value
    /// either. Reported at the dependent token, naming the token whose error it depends on (for a cycle, the first
    /// token of the cycle reached). Always an error.
    /// </summary>
    DependsOnBrokenToken,

    /// <summary>
    /// An edit was refused because no token has its path: the path is unknown, empty or malformed, or names a group.
    /// Paths are case-sensitive dot paths, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Also listed in
    /// <see cref="TokenSet.Errors"/> while a token a handle reads no longer exists; the handle keeps its last good value
    /// until the path returns. Always an error.
    /// </summary>
    PathNotFound,

    /// <summary>
    /// A <c>dimension</c> unit other than <c>px</c> and <c>rem</c> (spec 8.2), or a <c>duration</c> unit other than
    /// <c>ms</c> and <c>s</c> (spec 8.5), compared case-sensitively. A later version
    /// of the format may add units, so the token is kept and read as raw JSON, and its typed read fails. A warning, or an
    /// error under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    UnknownUnit,

    /// <summary>
    /// A <c>color</c> whose <c>colorSpace</c> the Color Module does not list (Color Module 4.2), compared case-sensitively.
    /// A later version may add color spaces (4.3), so the token is kept and read as raw JSON, and its typed read fails. A
    /// warning, or an error under <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    UnknownColorSpace,

    /// <summary>
    /// A <c>color</c>'s <c>hex</c> fallback is not a string of <c>#</c> and six hex digits (Color Module 4.1, "6 digit CSS
    /// hex color notation"). AmberIndex never uses the fallback, so the color is read from its components with
    /// <see cref="TokenColor.Hex"/> null, and the text is kept. A warning, or an error under
    /// <see cref="TokenLoadOptions.Strict"/>.
    /// </summary>
    InvalidColorHex,

    /// <summary>
    /// A layer's new content could not be read: the stream given to <see cref="TokenSet.Reload(int, System.IO.Stream)"/>, or
    /// the source a <see cref="TokenFileWatcher"/> opens, threw while it was read (the file is locked or missing, access is
    /// denied, the stream is disposed). The document keeps its previous content, and the error stays listed until the layer
    /// is read again. The message names the exception's type and the watched file's name, never the exception's message,
    /// which can hold a full local path. Always an error.
    /// </summary>
    ReadFailed,

    /// <summary>
    /// A token a handle reads has a value the handle cannot convert: a <c>number</c> that is not a whole <see cref="int"/>
    /// for an <see cref="Int32TokenHandle"/>, or one beyond <see cref="float"/> for a <see cref="SingleTokenHandle"/>. The
    /// handle keeps its last good value while this is listed. Always an error.
    /// </summary>
    ConversionFailed,

    /// <summary>
    /// The document is larger than <see cref="TokenLoadOptions.MaxFileSize"/> (16 MB by default), counted in UTF-8 bytes,
    /// a byte order mark included; nothing in it is read, and its bytes are kept, so a save writes them back unchanged.
    /// Also the reason an edit is refused whose text would pass the limit. Always an error.
    /// </summary>
    FileTooLarge,

    /// <summary>
    /// A token's chain of whole-value references (aliases, and pointers to a whole token) is longer than the
    /// <see cref="TokenLoadOptions.MaxAliasChainLength"/> of the layer that holds the token (1,024 links by default), so it has
    /// no value. Reported at the first token past the limit; tokens that refer to it get
    /// <see cref="DependsOnBrokenToken"/>. Always an error.
    /// </summary>
    AliasChainTooLong,

    /// <summary>
    /// A <c>color</c>, <c>dimension</c> or <c>duration</c> written in the string form used before the 2025.10 format (spec
    /// 6.8, "SHOULD provide warnings for deprecated patterns"; conformance matrix A27): a CSS hex color (<c>"#ff0000"</c>,
    /// <c>"#f00"</c>, <c>"#ff000080"</c>, <c>"#f008"</c>, read as <c>srgb</c>, each channel the byte over 255) or a number
    /// directly followed by a unit (<c>"16px"</c>, <c>"0.5rem"</c>, <c>"200ms"</c>, <c>"0.5s"</c>), at the top of the value or
    /// as a sub-value of a composite. The value is read and used, and its text is kept as written. A warning, or an error
    /// under <see cref="TokenLoadOptions.Strict"/>. Any other string for these types is a
    /// <see cref="TypeMismatch"/> warning and the token keeps its raw value.
    /// </summary>
    LegacyValueForm,
}
