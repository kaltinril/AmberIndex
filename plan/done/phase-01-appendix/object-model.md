# Phase 01 appendix: object model

> **Status**: Draft for review (T01.2.1 to T01.2.5)

The in-memory model for one token file and for a layered set. It serves the design doc's *Design, core types*, *Writing token files* and *Threading*, and every feature in [../../phase-02-read.md](../../phase-02-read.md). "Spec" means the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/); "Resolver" means the [Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/). Section numbers were checked against the published text. Signatures are illustrative C#, not source. **Decided (X)** follows the owner's answer to decision X (D-0x in [../phase-01-design.md](../phase-01-design.md) F01.8, or owner question Qn); **Decided by recommendation (F01.2)** marks a point the owner left to this appendix; **needs owner approval** marks something beyond the design doc, with the default that applies if no answer comes. The conformance matrix rulings A03 to A30 are adopted ("A" numbers below).

Invariants every part of the model serves: the original bytes are never discarded; load then save with no edits returns them unchanged; content problems are `TokenError` values, never exceptions; a token with no resolvable type is an error, never guessed; nothing uses reflection or `Reflection.Emit`; everything behaves identically on `netstandard2.0` and `net10.0`.

## 1. Document tree (T01.2.1)

A `TokenDocument` owns one immutable **document version**: the exact input bytes plus a node tree that only *indexes* into them. Nodes hold byte spans and decoded names, never a re-serialized copy of the text.

```mermaid
classDiagram
    class TokenDocument { +Version : int  +Errors : list  -current : DocumentVersion }
    class DocumentVersion { +Source : byte[]  +ContentStart : int  +HasBom : bool  +Root : GroupNode?  +References : ReferenceSite[]  +Comments : TextSpan[] }
    class ObjectNode { <<abstract>> +Span : TextSpan  +Members : Member[] }
    class GroupNode { +Children : Member[]  +Type / Description / Deprecated / Extends / Extensions : Member? }
    class TokenNode { +Value : Member  +Type / Description / Deprecated / Extensions : Member? }
    class RefObjectNode { +Ref : Member  +Type / Description / Deprecated / Extensions : Member? }
    class Member { +Role : MemberRole  +Name : string  +KeySpan : TextSpan  +ValueSpan : TextSpan  +WholeSpan : TextSpan  +Node : Node }
    class ValueNode { +Kind : RawValueKind  +Span : TextSpan  +Items : ValueNode[] }
    class ReferenceSite { +Span : TextSpan  +Syntax : Curly | Pointer  +Target : TokenPath  +Tail : string[] }
    TokenDocument --> DocumentVersion
    DocumentVersion --> GroupNode : Root
    ObjectNode <|-- GroupNode
    ObjectNode <|-- TokenNode
    ObjectNode <|-- RefObjectNode
    ObjectNode --> Member : source order
    Member --> ObjectNode : child group, token or ref object
    Member --> ValueNode : any other value
    DocumentVersion --> ReferenceSite
```

```csharp
internal readonly struct TextSpan { public readonly int Start, Length; }   // byte offsets into Source, BOM included

internal enum MemberRole
{
    Value, Type, Description, Deprecated, Extensions, Extends, Ref,   // reserved properties (spec 5.2, 6.3, 6.4, 7.1.2)
    ChildGroup, ChildToken, ChildRefObject, RootToken,                // names (spec 6.1, 6.2)
    UnknownProperty,                                                  // "$foo": any other $-key, kept raw
    NoteMember,                                                       // plain non-$ member with a non-object value (D-03)
}
```

**Classification** (one pass, in source order; the tree is the same in lenient and `Strict` modes, only the reported errors differ):

- An object with a `$value` member is a token (spec 5.1, 6.1).
- **Decided (Q24, matrix A07).** An object outside `$value` and `$extensions` with `$ref` and no `$value` is a **token** whose value is the pointer target (spec 6.6.2 Example 21, 7.1.2 Example 32); its own `$type`, `$description` and other members apply as usual. A `{"$ref": ...}` object inside a `$value` stands for the target value at that position (Examples 35 to 37). A pointer may target a token's `$value`, a location inside it, or a whole token object (read as its value, spec 7.4.6). A pointer to a group, to `$type`, `$description` or other metadata, or to non-token data is `PointerTargetNotToken`; `$ref` together with `$value` is `RefAndValue`; a `$ref` inside `$extensions` is never interpreted. Rejected: classifying by target with a group target acting like `$extends`, because spec 6.4.1's `$ref` example is labelled "JSON Schema syntax" and illustrates `$extends` semantics, not a DTCG `$ref` form, and the official DTCG test suite treats pointers to groups as errors.
- Any other object reached through a non-`$` key is a group (spec 6.1). `$root` inside a group is a token named `$root` (spec 6.2); a `$root` object with no `$value`, or with children, is `InvalidRootToken`. The root object is a group with the empty path and may hold group properties (A20).
- `$`-prefixed keys are properties, never names (spec 5.1.1: names MUST NOT begin with `$`). Known ones get their role; any other is `UnknownProperty` (a Violation, Decided (D-06); A09), kept with its key and value spans and exposed as raw, and nothing under it is listed. `$schema` at the document root is accepted silently in both modes.
- A non-`$` key whose value is **not** an object is a `NoteMember` (D-03), in a group or in a token: kept, round-trips, reported as `InvalidMember`. A non-`$` key whose value **is** an object, inside a token, is a child token or group, so the object is both a token and a group: `ValueAndChildren`, an error in lenient mode too (spec 6.1; spec 5.2 lists what a token may hold).
- `$value`, `$extensions`, `$deprecated` and unknown values are `ValueNode`s: JSON kind, span and child items, but no decoded data except member names. Strings inside `$value` that are whole aliases (`"{a.b}"`) and objects inside `$value` whose only member is `$ref` with a string value are recorded as `ReferenceSite`s with their spans, so composite and raw values list their references (T02.4.3) without being resolved. A `$ref` beside other members, or with a non-string value, is not a site (matrix A07). A whole-alias string counts only as a whole `$value`, a composite sub-value or a composite array element, and not at the composite positions no token type can fill (`strokeStyle` `lineCap`, `shadow` `inset`, a whole `dashArray`), nor inside a single-value type (matrix A18); the Phase 10 parsers apply the same rule.

**How the writer finds the bytes.** Every member carries `KeySpan` (opening quote to closing quote), `ValueSpan` (first to last byte of the value) and `WholeSpan` (key start to value end, excluding the separating comma). `SetValue("Enemy.Speed", 140)` resolves the path to its defining `TokenNode` (through layers and `$extends`, below), takes the `$value` member's `ValueSpan`, and splices new text over exactly those bytes (Phase 03 F03.2). Comments have their own spans; commas, colons and whitespace are the **gaps** between spans (section 2), which Phase 03 reads when it inserts or deletes a member. A span is valid for exactly one `DocumentVersion`; an edit produces a new version with new spans, so a snapshot holding the old version is never torn.

**Unknown content survives without loss.** `"$extensions": {"org.tool": 42}`, `"$foo": [1]`, `"comment": "boss"` and a `shadow` value are all `Member`s with spans over the retained bytes. Nothing is decoded into a lossy form; saving writes the same bytes, and the raw lookup (section 4) returns a view over the same span.

**`$extends` merged view (T02.6.2).** `$extends` is never applied to the tree. The resolver builds an **effective group** per group path from "all tokens and properties" of the target (spec 6.4.2): the target's effective children, with any local token at the same path replacing the inherited one wholesale (spec 6.4.3, "Complete replacement"), nested groups deep-merged, and new local paths added; and the target's group properties (`$type`, `$description`, `$deprecated`, `$extensions`), each inherited unless set locally. Each effective entry, token or property, records its effective path and its **defining member** (document version, node, spans). `button-primary.text`, inherited from `button.text`, reports the spans of `button.text`, so a Phase 03 edit lands on the defining text; an inherited `$type` reports the target group's `$type` member, which feeds spec 6.7.3 ("resolved group's `$type` property (after extension resolution)"). Decided (Q25): `$extends` is evaluated after the layer merge. Inherited paths are real paths, so `{extended.spacing}` resolves, and an alias inside an inherited token keeps its absolute target (A13). **Typing (A12):** an inherited token is typed where it lands: its own `$type`, else its whole-value reference target, else the nearest group of the extending group after resolution; a type found only on an ancestor of the target group is not carried, so the token is `MissingType`. Decided (Q28): an edit to an inherited token applies at its definition (the base group), and the edit result reports every changed path, all extending groups included.

**Decided (D-02): parser model.** One `Utf8JsonReader` pass (`CommentHandling.Allow`, trailing commas allowed) builds this tree, taking spans from `TokenStartIndex` and `ValueSpan` (never `BytesConsumed`), and sees comments and duplicate keys in the same pass. Rejected: `JsonDocument` plus a span side table (no byte offsets, so a second reader pass anyway; rejects `CommentHandling.Allow`; a pooled, disposable DOM at the centre of the model).

**How this is tested.** Resolution and error-kind tests (Phase 02 F02.2): `{"a": {"b": {"$value": 1, "$type": "number"}, "comment": "x"}}` yields path `a.b`, a `NoteMember` named `comment` and one `InvalidMember` warning; `{"t": {"$value": 1, "x": {}}}` yields `ValueAndChildren` in both modes. A span-check helper (T02.2.2) asserts every recorded `KeySpan` and `ValueSpan` slices `Source` to exactly the key or value text; it runs on every reader fixture. Edit before/after pairs (Phase 03) prove the spans locate the right bytes; T03.2.1 covers the `$extends` case.

## 2. Round-trip guarantee: what the tree keeps

The end-to-end promise: load, read, then save with no edits gives byte-identical output. The model makes this true by construction: **an unedited save writes `DocumentVersion.Source` unchanged.** The node tree never participates in an unedited save; it exists for reads and for locating edits.

| Kept | How |
|---|---|
| Every byte of the input | `Source`: one exact-size `byte[]` holding the input, read fully from the stream without seeking (non-seekable streams work) |
| Keys, values, members | `KeySpan`, `ValueSpan`, `WholeSpan` over `Source` |
| Whitespace, indentation, colon spacing | Gaps between spans; not stored separately |
| `//` and `/* */` comments (D-03) | Comment spans (reader comment tokens under `CommentHandling.Allow`), in `Source` either way |
| Trailing commas (D-03) | The gap before the closing bracket |
| UTF-8 BOM | First 3 bytes of `Source`; the `HasBom` flag and `ContentStart = 3` start the reader after it (`Utf8JsonReader` does not accept a BOM itself). Never added to a file that lacks one; a BOM anywhere but offset 0 is `MalformedJson`. For string input a leading U+FEFF is kept and `ToString()` returns it (Decided (D-07)) |
| Line endings (CRLF, LF, CR, mixed) | In `Source`; never normalized. A line table is derived lazily, only for line and column |
| Member order | `Members` in source order, and in `Source` |
| Number lexemes (`1.50`, `1e3`, `-0`) | `ValueSpan`; the `double` is derived from it and never written back unless that value is edited |
| String escapes as written (`\u00e9`, `\/`) | `ValueSpan` holds the escaped form; decoded names are derived copies |
| Bytes before and after the root (comments, blank lines, missing final newline) | Gaps before the root's span and after it |
| Duplicate keys | Every occurrence stays in `Members` in source order, each with its own spans; the object node links the name to its **effective member**, the last occurrence (Decided (D-07)), which reads use. A duplicated group is replaced, not merged. An edit addressed to a duplicated path is refused, document unchanged (A03) |

- **Memory.** The stream is read into a growing (optionally pooled) buffer, then copied into an exact-size array; a pooled buffer never becomes `Source`, since it would be returned to the pool while spans still point into it. `Source` is **never mutated after construction**: every edit copies into a new version's array (copy-on-write), so a `RawTokenValue` (section 4) may hold a `ReadOnlyMemory<byte>` over it and stays valid across edits and reloads. If that guarantee is ever dropped, `RawTokenValue` must copy its bytes on creation instead (Decided (D-04)). A file over 85,000 bytes puts `Source` on the large object heap, and because versions are immutable every edit and reload allocates a whole new array of the file's size. Phase 14 measures this; the cost is accepted for v1 because it is what makes snapshots tear-free.
- **Encoding.** `Load(string)` encodes once with `new UTF8Encoding(false, true)` (no BOM, throw on invalid), mapping `EncoderFallbackException` (an unpaired surrogate) to `InvalidUtf8`; never `Encoding.UTF8`, which silently replaces invalid sequences. Byte input is checked by one in-repo UTF-8 validator used on every target (`Utf8.IsValid` does not exist on `netstandard2.0`); a leading UTF-16 or UTF-32 BOM is reported as `UnsupportedEncoding`, never decoded as garbage. `ToString()` decodes `Source` and returns an equal string for any input that loaded.
- **A file that fails to parse** keeps `Source` exactly; `Root` is `null`, `Errors` holds the malformed-JSON error with its position, and `Save` returns the original bytes. Edits on it are refused with the document unchanged. No partial tree (Decided by recommendation (F01.2)), because a half-built tree invites edits whose effect is unclear. In a `TokenSet` such a layer contributes no tokens on first load; on reload, handles keep their last good values (section 6).
- `Strict` changes severity only, never the tree, what is parsed or the bytes saved (Decided (D-06)), so round trips are identical in both modes.

**Spike evidence (the basis of D-02).** A `Utf8JsonReader` spike on `net8.0`, `net10.0` and `net48` (`System.Text.Json` 11 package) established:

- One reader pass plus gap trivia rebuilds every loadable input byte for byte. A token starts at `TokenStartIndex`; it ends at start plus `ValueSpan.Length`, plus 2 for the quotes of strings and names, 2 for `//` and 4 for `/* */`. `BytesConsumed` is never the end: after a name it includes the colon, after a `//` comment the line ending.
- With comments read as tokens, gaps hold only whitespace, commas and colons; a trailing comma sits in the gap before the closing bracket. Number lexemes and string escapes are the raw bytes.
- The reader rejects a BOM, hence the 3-byte prefix above; every span is relative to the original bytes, BOM included.
- The reader does not validate UTF-8 inside strings, names or comments, and a comment-only file raises no reader error. The library therefore validates UTF-8 itself and checks that a root value exists, reporting `InvalidUtf8` and `MissingRootValue` (section 5).
- Reader error positions are 0-based and counted in bytes; `TokenError` converts them (Decided (Q27), section 5).
- Two inputs can never load, as reader limitations: a comment between a name and its colon, and a `//` comment containing U+2028 or U+2029. Decided (D-03 caveat): accepted as limitations, reported as `MalformedJson` in both modes, documented, and pinned by tests so a reader change that lifts them is noticed.

Still to confirm before T02.2.2: that the pinned package and both in-box builds keep agreeing as versions move (a CI test over the corpus covers this), and an explicit `MaxDepth` (default 64, the reader's own; needs owner approval, default kept until Phase 13 sets limits). Number parsing is not left to the reader or to `double.Parse` (section 4).

**How this is tested.** Round-trip fixtures: every fixture in the corpus (T01.6.2) loads and saves byte-identical, compared as bytes (T03.1.1); in Phase 02, **every reader fixture also goes through the load-and-save round trip** through a shared helper, so a parse feature never lands without proving it loses nothing. Example: a CRLF file with a BOM, a trailing comma, `1.50` and no final newline saves to the same bytes. Error-kind tests: truncated JSON yields one `MalformedJson` and `Save` returns the truncated bytes unchanged; a string with an unpaired surrogate yields `InvalidUtf8` from `Load(string)`; a comment-only file yields `MissingRootValue`; a stream starting `FF FE` yields `UnsupportedEncoding`; each keeps `Source` and does not throw.

## 3. `TokenPath` (T01.2.2)

```csharp
public readonly struct TokenPath : IEquatable<TokenPath>
{
    public string Text { get; }                        // canonical dotted form: "color.accent.$root"
    public SegmentEnumerator Segments { get; }         // struct enumerator of ReadOnlySpan<char> slices, no allocation
    public static bool TryParse(string dotted, out TokenPath path);
    public static bool TryParseAlias(string decodedJsonString, out TokenPath path);   // "{a.b}"
    public bool Equals(TokenPath other) => string.Equals(Text, other.Text, StringComparison.Ordinal);
}
```

Because no name may contain `.` (spec 5.1.1), the dotted text is a unique encoding of the segment list, so **a path is its canonical string** and equality is ordinal string equality: case-sensitive, no culture, no Unicode normalization (spec 5.1: names are case-sensitive; spec 6.7.2: paths join names with periods).

**Parse rules.**

- Dot path: split on `.`; every segment non-empty; no segment contains `{` or `}`; a segment starting with `$` is allowed only if it is exactly `$root` and is the last segment (a `$root` token has no children). A one-segment `$root` path is accepted, because the document root is a group (A20) and so may hold a `$root` token.
- Alias text: applied to the *decoded* JSON string, so `"{a\u002Eb}"` is `{a.b}`. A `$value` string is an alias exactly when it starts with `{`, ends with `}` and is at least 2 characters; the inside is parsed as a dot path, literally, with no trimming, because names may contain spaces (spec 7.4.6, `{brand colors.primary}`). `{}`, `{a..b}` and `{a{b}` are invalid alias syntax (spec 7.4.5). A string with braces elsewhere (`"use {x} here"`) is a literal, not an alias.
- `$extends` accepts `{group.path}` (a group target, an explicit exception to 7.1.1) or a same-document pointer string `"#/group/path"` (spec 6.4.5, "same reference formats"; A10), and must resolve to a group (spec 6.4).

**Invalid-name rules (spec 5.1.1).** A child name (a non-`$` key whose value is an object) must not contain `{`, `}` or `.`. `$`-prefixed keys are never names (section 1), so "MUST NOT begin with the `$` character" is enforced by classification: `"$foo": {"$value": 1}` is an unknown property, not a token named `$foo`. An empty name is valid JSON but cannot be written as a path, so it gets an `EmptyName` warning (A16).

**JSON Pointer to path (spec 7.1.2, 7.4; A06).** Same document only: a `$ref` that does not start with `#` is `ExternalReference`, kept raw and never opened. Require the `#/` prefix (`#` alone is `InvalidPointer`); split on `/`; decode `~1` then `~0` (any other `~` sequence is `InvalidPointer`); no percent-decoding, so spec 7.4.6's `#/brand colors/primary` works and a name containing `%` is not misread. Empty segments name the member `""`. Walk the effective tree; the walk stops at the first token node it reaches.

| Pointer | Maps to | Resolves as |
|---|---|---|
| `#/colors/blue/$value` | `colors.blue` + tail `[]` | exactly `{colors.blue}` (spec 7.1.2 states the equivalence; spec 7.4.2) |
| `#/colors/blue` | `colors.blue`, whole token object | that token's value, same as `/$value` (Decided (Q24): spec 7.4.6, Example 21; A07) |
| `#/colors/blue/$value/components/0` | `colors.blue` + tail `["components","0"]` | sub-property reference: depends on `colors.blue`, then walks the tail through its `$value`, following any reference met on the way (spec 7.3) |
| `#/colors/blue/$type` | metadata | `PointerTargetNotToken` (Decided (Q24); A07; DTCG suite `json-pointer-to-metadata`) |
| `#/colors` (a group) | no token path | `PointerTargetNotToken` (Decided (Q24); A07) |

A `ReferenceSite` stores the target `TokenPath` plus the tail, so `{a.b}` and `#/a/b/$value` are the same edge in one dependency graph, and cycle detection covers both syntaxes and mixed cycles (spec 6.7.4, T02.5.3). Pointers are evaluated against the **merged** view of the layer stack (Resolver §6.2 says the merged result behaves as one source; §6.3 resolves aliases after the merge).

**Syntax results to error kinds.** The internal parsers (`TokenPath.IsValidName`, `AliasSyntax`, `JsonPointer`) report a `PathSyntaxError`, and `JsonPointer.ToTarget` a target kind; the tree builder and resolver map them to section 5's kinds by context, as below. A curly-brace string is checked only where a reference counts (A18) and in `$extends`; an `$extends` string that is not wholly braced is read as a pointer, as A10 says ("syntax as A06"); an `$extends` value that is not a string is `InvalidPropertyValue`.

| `PathSyntaxError` | Curly alias (`{...}` in a value or in `$extends`) | `$ref` or `$extends` pointer string | Member name |
|---|---|---|---|
| `Empty` | `{}`: `InvalidAliasSyntax` | `""`: `InvalidPointer` | (not reported) |
| `EmptySegment`, `InvalidCharacter`, `LeadingDollar`, `MisplacedRoot` | `InvalidAliasSyntax` | (only as an `Unaddressable` target, below) | `EmptySegment` and `MisplacedRoot` do not occur; `InvalidCharacter`: `InvalidName`; `LeadingDollar` does not occur, because a `$` key is a property (`UnknownProperty`, A09) |
| `EmptyName` | (does not occur) | (does not occur) | `EmptyName` (Advisory) |
| `MissingPointerPrefix` (`#a`), `WholeDocumentPointer` (`#`), `InvalidPointerEscape` | (does not occur) | `InvalidPointer` | (does not occur) |
| `ExternalReference` (anything not starting with `#`, `/a` included) | (does not occur) | `ExternalReference` | (does not occur) |

| Target kind | `$ref` (a value reference) | `$extends` |
|---|---|---|
| `Node` (`#/a/b`) | token: its value; group or non-token data: `PointerTargetNotToken`; absent: `MissingPointerTarget` | group: the target; token: `ExtendsTargetNotGroup`; absent: `MissingExtendsTarget` |
| `Value` (`#/a/b/$value`, plus a tail) | the token's value, walked through the tail; absent: `MissingPointerTarget` | `ExtendsTargetNotGroup` |
| `Metadata` (`#/a/b/$type`) | `PointerTargetNotToken` | `ExtendsTargetNotGroup` |
| `Unaddressable` (`#/tok/x.y`, `#/a//b`, `#/a/$root/b`) | walk the valid prefix (`tok`, `a`, `a.$root`) as far as it exists: reaching a token is `PointerTargetNotToken`, otherwise `MissingPointerTarget` | the same walk: reaching a token is `ExtendsTargetNotGroup`, otherwise `MissingExtendsTarget` |

**Allocation-free lookup (T02.8.3).** The snapshot (section 6) holds a `Dictionary<string, int>` from canonical path to slot, built with `StringComparer.Ordinal`. `GetSingle("Enemy.Speed")` is one `TryGetValue` (ordinal hashing of a string allocates nothing on any target) plus an array read: no splitting, no `TokenPath` construction, identical on `netstandard2.0`. No `GetAlternateLookup` (.NET 9 and later) and no `FrozenDictionary`, so every target runs the same code. The `TokenPath` overloads pass `Text` to the same lookup. Handles skip the dictionary entirely (section 6).

**How this is tested.** Resolution tests: `{color.accent.$root}` resolves; `{font-size}` and `{FONT-SIZE}` are two tokens (spec 5.1 Example 2); `#/a/b/$value`, `#/a/b` and `{a.b}` give the same value; `#/brand colors/primary` resolves and `#/brand%20colors/primary` does not (A06). `{"$ref": "#/a/b/$type"}` and a pointer to a group are `PointerTargetNotToken`; `$ref` beside `$value` is `RefAndValue`. Error-kind tests: `{a..b}` is `InvalidAliasSyntax`; a child named `a.b` is `InvalidName`. The allocation test warms the path up first, then measures `GC.GetAllocatedBytesForCurrentThread` around a synchronous loop. That API does not exist on .NET Framework 4.8, so the test sits behind `#if NET` and the `net48` target reports it as a visible skip with a reason, never a silent pass.

## 4. Resolved value model (T01.2.3)

```csharp
public enum TokenValueKind { Raw, Number }     // Phase 10 appends Dimension, Duration, Color, ...; Phase 18 appends Boolean, String

internal readonly struct ResolvedValue
{
    public readonly TokenValueKind Kind;
    public readonly double Number;          // valid when Kind == Number
    public readonly object? Payload;        // immutable typed value for later kinds, allocated once at resolve time
    public readonly RawTokenValue Raw;      // always set, for every kind
}
```

- `number` is stored as `double` parsed from the lexeme (spec 8.7: "The value MUST be a JSON number value"). `GetDouble` returns it; `GetSingle` casts; `GetInt32` converts only integral in-range values. Precision, non-integral and range behavior is T01.3.2's table, not this model's.
- Every other type (official types not yet resolved, Terrazzo's non-standard `boolean` and `string`, vendor types) is `Kind == Raw`: it parses, is listed with its `$type` string and is read through the raw lookup.
- **`Raw` is always present**, even for resolved kinds: the span of the defining `$value` at the end of a whole-value alias chain. Whole-value aliases are followed for every type (spec 7.2.2), and the alias target's type is checked against the referring token's type for every type, raw ones included (spec 7.4.5 "Type mismatches"; Resolver §6.3 "An alias must point to the correct `$type`"). Sub-value references inside a raw composite are listed (`ReferenceSite`) but not substituted, since substituting would mean writing new JSON; that belongs to each type's resolver in Phase 10 (A19).
- Raw text is the source bytes, so in lenient mode it may contain comments or trailing commas inside a composite value. A consumer parsing it with `System.Text.Json` needs `JsonCommentHandling.Skip` and `AllowTrailingCommas`; the raw type's docs say so.

**One number parser and formatter on every target: Decided (D-08).** Parsing is not left to `double.Parse` or the reader's `TryGetDouble`, because .NET Framework and Mono differ from `net10.0`: `"-0"` parses as `+0`, `1e400` throws `OverflowException` instead of giving infinity, and correct rounding of long mantissas is not guaranteed. The internal parser restores the sign of `-0`, maps overflow to `NumberOutOfRange`, and is checked by a corpus test that compares `BitConverter.DoubleToInt64Bits` of every fixture number on `net48` against `net10.0`. If any bits differ, it falls back to an in-repo correctly rounded parser. The writer's number formatting (D-08) has the same problem on .NET Framework (`ToString` is not shortest round-trip) and gets the same treatment: `SetValue` writes the shortest round-trip text. `Utf8JsonReader` and `JsonElement` number getters, `Utf8JsonWriter.WriteNumberValue`, `double.Parse` and `double.ToString` are on the T01.7.3 banned-API list. A30: the source text is always kept; digits beyond `double` precision are rounded in the resolved value only.

**`Strict` and official types kept raw: Decided (Q26), T02.7.3.** Under `Strict`, Phase 02 runs the cheap checks on official raw types: the value's JSON kind (a `dimension` must be an object, a `fontFamily` a string or array) and enumerated keywords (the `fontWeight` names of spec 8.4, a `dimension` unit other than `px` or `rem`), each reported as `TypeMismatch`. Full validation stays in Phase 10. In lenient mode only the checks A22 makes in both modes run: `$value: null` for any type, and a `number` whose value is not a JSON number.

**Extension point.** A later phase adds a resolved type by (1) appending a `TokenValueKind` member, (2) storing its value as an immutable `Payload` (or a field, for a scalar), (3) adding `Get<Type>`/`TryGet<Type>` accessors and a handle type. Existing calls keep working: `Raw` stays available, `GetSingle` and the listing are unchanged, and the `$type` string never changes. The one visible change is a token's `Kind` moving from `Raw` to the new kind, so the docs tell consumers to branch on the `$type` string or a `TryGet*`, and to give any `switch` over `TokenValueKind` a default arm. Phase 18 uses the same path; its non-standard kinds stay errors under `Strict` (Decided (D-06)).

**Decided (D-04): raw value type.** `RawTokenValue`, a readonly struct over the value's exact UTF-8 slice of `Source` (`Utf8`, `RawValueKind`, `Type`, `GetRawText()`), backed by the immutable `Source` of its version (section 2). No `JsonElement` anywhere in the core; a consumer who wants one parses `Utf8` itself (API draft section 1.5). Rejected: a `JsonElement` clone (ties the API to `System.Text.Json`), a bare `string` or `ReadOnlyMemory<byte>` (no kind, or allocation per call).

**How this is tested.** Resolution tests (F02.7): `0`, `-0`, `1e3`, `1.50`, `1e-7` read through `GetDouble`, with `-0` keeping its sign on `net48`; a `shadow`, a Terrazzo `boolean` `true` and a vendor type each return raw text equal to the source bytes. Error-kind tests: a `number` token with a string value is `TypeMismatch`; `1e400` is `NumberOutOfRange` on every target. Platform test: the number-bits corpus comparison above.

## 5. `TokenError` (T01.2.4)

```csharp
public sealed class TokenError : IEquatable<TokenError>
{
    public TokenErrorKind Kind { get; }
    public string? Path { get; }              // canonical token or group path; null for document-level errors
    public string Message { get; }            // names the path and cause, never dumps file contents
    public TokenDocument? Document { get; }   // owning document
    public int? LayerIndex { get; }           // set once the document is a layer of a TokenSet
    public int Line { get; }                  // 1-based (Decided (Q27)); 0 when there is no position
    public int Column { get; }                // 1-based, UTF-16 code units
    public TokenErrorSeverity Severity { get; }   // Error, Warning (Decided (Severity))
}
```

The design doc and `CLAUDE.md` define `TokenError` as path, kind and message. The plan (T01.2.4) adds layer, document, line and column; value equality lets Phase 07 tell whether the error list changed. Kind names in messages come from a `switch`, never `Enum.ToString` or `Enum.GetValues` (trim and AOT warnings such as IL3050 on `net5.0` and later).

**`netstandard2.0` polyfills (feeds T01.4.4).** Equality and hashing on these types use `HashCode` (internal polyfill) and `StringComparer.Ordinal` for strings (it exists on `netstandard2.0`, so `string.GetHashCode(StringComparison)` is never used or polyfilled), and decoding uses `Encoding.GetString(ReadOnlySpan<byte>)`, which `netstandard2.0` lacks, as it lacks the nullable attributes and `IsExternalInit`. Compiler attributes get internal `#if !NET` copies; missing members get internal extension blocks, with identical behavior.

**Decided (Q27): line and column.** 1-based, the column counted in UTF-16 code units, computed lazily from the reader's 0-based byte offset and the line table; the byte offset stays internal for the writer. Rejected: raw 0-based byte positions.

**Decided (Severity).** `TokenError.Severity` is `Error` or `Warning`, fixed by each kind's class: **Error** (E) is an error in both modes; **Violation** (V, outside the spec but recoverable) is a warning by default and an error under `Strict`; **Advisory** (A, spec-valid but questionable) is a warning in both modes; **StrictOnly** (S, accepted by D-03 and present in the spec's own examples) reports nothing by default and is an error under `Strict` (Decided by recommendation, `project_decisions.md` D-06: a warning on every commented file would be noise). Warnings sit in the same `Errors` list and event, never block resolution and never put a token into error state; `ErrorsChanged` fires when only warnings change (Decided by recommendation (F01.3)). `Strict` changes severity only, never what is parsed, kept or saved (Decided (D-06)). Rejected: a separate warnings channel.

**`TokenErrorKind` list.** Class: **E** Error, **V** Violation, **A** Advisory, **S** StrictOnly.

| Kind | When | Class | Source |
|---|---|---|---|
| `MalformedJson` | Not JSON; truncated; more than one root value; root not an object; a BOM not at offset 0; the two reader-limitation inputs (Decided (D-03 caveat), section 2) | E | spec 4; RFC 8259 §2; design "bad JSON"; T02.1.1 |
| `MissingRootValue` | Empty, whitespace-only or comment-only input: no JSON value at all (the reader raises nothing, section 2) | E | RFC 8259 §2 (`JSON-text = ws value ws`); spec 4; T02.1.1 |
| `InvalidUtf8` | Byte input that is not well-formed UTF-8 (anywhere, including strings, names and comments); a string input with an unpaired surrogate, which cannot be encoded as UTF-8 | E | RFC 8259 §8.1 (UTF-8 required), §8.2 (unpaired surrogates); spec 4 |
| `UnsupportedEncoding` | Byte input starting with a UTF-16 or UTF-32 BOM (`FF FE`, `FE FF`, `FF FE 00 00`, `00 00 FE FF`); the message names the encoding | E | RFC 8259 §8.1 ("MUST be encoded using UTF-8"); D-07 |
| `StrictJsonViolation` | A `//` or `/* */` comment or a trailing comma (reported only under `Strict`) | S | D-03; Decided (D-06) |
| `NestingTooDeep` | Nesting beyond the configured depth | E | Phase 02 scope ("basic depth checks") |
| `DuplicateKey` | Same member name (compared after unescaping, ordinal) twice in one object, reported at the later one naming both positions; not across layers (an override). The D-07 draft's `DuplicateMember` | V | Decided (D-07); RFC 8259 §4; A03 |
| `InvalidName` | Child name contains `{`, `}` or `.` | E | spec 5.1.1 |
| `CaseOnlyNameCollision` | Two names in one object differ only by case | A | spec 5.1 ("Tools MAY display a warning"); Decided (D-06); A08 |
| `EmptyName` | A member named `""`: legal, but no alias or dot path can reach it | A | A16; Decided by recommendation (F01.2) |
| `ValueAndChildren` | An object has `$value` and a child token or group (any non-`$` member with an object value); a token with no resolved value, children not listed | E | spec 6.1 ("Tools MUST report this as an error"), 5.2; A21 |
| `InvalidRootToken` | `$root` without `$value`, or with children; the document root object with `$value` | E | spec 6.2; A20 |
| `IncompleteToken` | An object with no tokens or groups that has `$type`, or plain members named `value` or `type`; never for an empty group with only `$description` or `$deprecated` | A | spec 6.5 Note; A23 |
| `InvalidMember` | Note member (D-03) | V | D-03; groups spec 6.1, tokens spec 5.2 |
| `UnknownProperty` | A `$` key not defined for its position; kept raw. `$schema` at the document root is accepted silently in both modes | V | spec 5.1.1; Decided (D-06); A09 |
| `InvalidPropertyValue` | `$description` not a string (5.2.1), `$type` not a string (5.2.2), `$deprecated` not boolean or string (5.2.4), `$extensions` not an object (5.2.3), `$extends` not a reference (6.4.5); a metadata error leaves the value resolvable | E | cited per case; A21 |
| `MissingType` | No explicit, whole-value-reference or group type (including a type only on an ancestor of an `$extends` target, A12) | E | spec 5.2.2, 6.7.3, 8; design "never guessed"; A05 |
| `UnknownType` | `$type` not a spec type (Terrazzo `boolean`, vendor types); kept raw, listed, readable | V | spec 5.2.2, 8; Decided (D-06); A29 |
| `TypeMismatch` | Value shape wrong for a resolved type (a `number` with a string value); `$value: null` for any type; alias or pointer target of another type; under `Strict` only, cheap checks on official raw types (JSON kind, enumerated keywords such as `fontWeight` names) | E | spec 8, 8.7, 7.4.5; Resolver §6.3; A22; Decided (Q26) |
| `NumberOutOfRange` | A `number` lexeme with no finite `double` (`1e400`); an implementation limit, not a spec error | E | A30; T02.7.1 |
| `InvalidAliasSyntax` | `{}`, `{a..b}`, a whole-brace string with another `{` or `}`, a `$` segment other than a final `$root` (`{a.$value}`), `$root` before a child (`{a.$root.b}`) | E | spec 7.4.5, 5.1.1, 6.2; A16 |
| `MissingAliasTarget` | `{a.b}` names no token, or names non-token data | E | spec 7.4.5; A17 |
| `AliasToGroup` | `{a}` names a group; for a group with `$root`, the message suggests `{a.$root}` | E | spec 7.1.1, 6.2 (Example 10); A15 |
| `CircularAlias` | Cycle in the one value-reference graph (`{}` and `$ref` edges); one error per token in the cycle, naming it | E | spec 7.2.3, 6.7.4; A26, A28 |
| `InvalidPointer` | `$ref` not a valid same-document pointer: missing `#/`, `#` alone, a bad `~` escape | E | spec 7.1.2, 7.4.5; A06 |
| `PointerTargetNotToken` | A pointer to a group, to `$type`, `$description` or other metadata, or to non-token data | E | Decided (Q24); A07; DTCG suite `json-pointer-to-group`, `json-pointer-to-metadata` |
| `RefAndValue` | `$ref` and `$value` in one object | E | Decided (Q24); A07; DTCG suite `ref-and-value-both-present` |
| `MissingPointerTarget` | Pointer walks off the document, or into a missing property or index | E | spec 7.2.1, 7.4.5 |
| `ExternalReference` | `$ref` to another file or URL; kept raw; never opened | E | spec 7.4.1; A06 |
| `MissingExtendsTarget` | `$extends` target not found | E | spec 6.4.6; A25 |
| `ExtendsTargetNotGroup` | `$extends` names a token | E | spec 6.4, 6.4.6; A25 |
| `CircularExtends` | Cycle in the group graph of `$extends` and containment (a group extending its own ancestor); extending a descendant is allowed | E | spec 6.4.4, 6.7.4; A14, A26 |
| `DependsOnBrokenToken` | Token resolves through a token in error or into a cycle; reported at the dependent path, naming the broken one or the cycle's first token | E | T02.9.1; A26 |
| `ReadFailed` | `Reload` or `ApplyPendingChanges` cannot read the stream or file (`IOException`, `UnauthorizedAccessException`); the layer keeps its last good state and stays flagged. Needs owner approval (default: kept) | E | T07.6.3; design "a reload never throws" |
| `ConversionFailed` | A live `Int32` or `Single` handle whose value no longer converts (`1.5`, `1e39`); the handle keeps its last good value. Accessors throw instead (T01.3.2). Needs owner approval (default: listed in `Errors`) | E | design "handles keep their last good value" and "Errors list ... report" |

Spec 7.4.5 lists "Invalid syntax" and "Unresolvable paths" once each for both reference syntaxes. Keeping `InvalidAliasSyntax`/`InvalidPointer` and `MissingAliasTarget`/`MissingPointerTarget` apart is a choice: the fix differs (alias text versus pointer segments), and Phase 02 tests name them separately (T02.4.1, T02.5.1). A later layer may change `$type` (Decided (Q14)), so no kind reports it.

**How this is tested.** Error-kind tests: in Phase 02 **every `TokenErrorKind` gets its own test** asserting path, kind and position (T02.9.2), plus severity where it applies. Example: `{"a": {"$value": "{b}"}, "b": {"$value": "{a}"}}` yields two `CircularAlias` errors, at `a` and `b`. T02.9.1 checks that five independent problems produce five errors.

## 6. Immutable resolved snapshot (T01.2.5)

```csharp
internal sealed class ResolvedSnapshot           // every field readonly, set in the constructor
{
    public readonly int Generation;
    public readonly DocumentVersion[] Layers;               // the exact versions resolved, in stack order
    public readonly Dictionary<string, int> SlotByPath;     // ordinal; never mutated after construction
    public readonly SlotEntry[] Slots;                      // indexed by slot id
    public readonly int[] ListingOrder;                     // slots in document order, for the picker (T02.8.4)
    public readonly TokenError[] Errors;
    public readonly HandleStateTable Handles;               // per-type arrays: (value, error, generation) per live handle
}

internal readonly struct SlotEntry
{
    public readonly string Path; public readonly string? Type;   // Type: the $type string, or null in error
    public readonly SlotState State;                 // Ok, Error, Absent
    public readonly ResolvedValue Value;             // when State != Ok: the last good value, if any
    public readonly bool HasLastGood;
    public readonly EffectiveOrigin Origin;          // defining layer, version, member (spans) for the writer and listing
    public readonly string? Description;
    public readonly DeprecationInfo Deprecated;      // flag, reason string, origin (spec 5.2.4, 6.3.1 cascade applied)
}
```

**Building.** Resolve runs on the caller's thread (`AddLayer`, `Reload`, `ApplyPendingChanges`): merge the layers' trees in stack order (Resolver §6.2), build effective `$extends` groups, determine types, then resolve aliases and pointers on the merged result (Resolver §6.3), writing every slot into a new snapshot. A path keeps its slot id across snapshots; a removed path keeps its slot as `Absent`, so handle slot ids stay valid. A broken token carries its previous good value forward with `State = Error`, so handles and queries agree on "last good value" (design: "handles keep their last good value").

**Layer merge where the Resolver is silent: Decided (Q14, Q25).** A later layer replaces the **whole** token at a path (as Resolver Example 16 shows) and may change its `$type`, so no kind reports a type change. Group-level `$type`, `$description` and `$deprecated` are later-wins **per property**. `$extends` is evaluated **after** the layer merge, on the merged tree.

**Handles** (the API draft's section 1.4 fixes the shape). A handle holds its `TokenSet` and a handle id, never a value or a path lookup. The snapshot carries a **handle-state table**: per-type arrays with one entry per live handle (the converted value, last good carried forward; the error, if any; the generation), built at resolve time. `handle.Value` and `handle.State` do one `Volatile.Read` of the set's snapshot and one array read, so value and error always agree: no lock, no allocation. A conversion that fails on reload (an `Int32` handle on `1.5`) or a `$type` change keeps the last good value and adds `ConversionFailed` or `TypeMismatch` at that path to the snapshot's `Errors` (needs owner approval; default: listed). "No boxing" under Mono AOT and IL2CPP rules out `(T)(object)x` and generic virtual methods over value types, hence an abstract `TokenHandle<T>` with sealed per-type subclasses (inheritance is required, so "sealed by default" allows it). Creating a handle looks up the slot once and throws if the path does not exist (design).

**Why the swap is atomic.** A new snapshot is fully built off to the side, then published with one `Volatile.Write` of the set's snapshot reference. Reference reads and writes are atomic on every CLR, Mono and IL2CPP target (ECMA-335 I.12.6.6), and `Volatile` (available on `netstandard2.0`) orders the build before the publish. Every read path (queries, handles, listing, `Errors`) starts with one `Volatile.Read` and then uses only that snapshot. A reader holds either the old or the new snapshot, both immutable, so it never sees a half-applied reload; the `DocumentVersion`s it references are immutable too, so a later edit cannot tear it. Writers are serialized: build plus publish run under one writer lock, so two concurrent `Reload` calls cannot lose an update (each builds from the snapshot the other published); readers never take the lock. Two separate reads may straddle a swap; in the usual setup (apply on the game thread) they cannot (threading contract: T01.3.4).

**Diff for change events (Phase 07).** `Diff(old, new)` walks the union of slots and compares entries, never text: a slot is changed when presence, `$type`, kind or value differs. Numbers compare by `double` equality, so `1.0` becoming `1.00` or a whitespace-only edit raises nothing (design *Threading*: "A file change that alters no resolved value raises nothing"). Raw values compare by JSON structure, ignoring whitespace and comments (Decided by recommendation (F01.2)). `Ok` to `Error` raises no value change (the value is kept) but changes `Errors`; `Error` to `Ok` raises a change only if the new value differs from the last good one (T07.3.1). Alias dependents need no extra work, since every slot holds its own resolved value (T07.2.1).

**How this is tested.** Resolution test (T02.8.2): a base plus override layer resolves the override, and a base alias follows it (Resolver §6.3). Change-event tests (Phase 07 F07.2): reformatting a file yields an empty diff; changing an alias target reports the target and every dependent, compared as a full set. Stress tests (T07.7.1): concurrent readers only ever see a complete snapshot, and two threads calling `Reload` both land.

## 7. Beyond the design doc / needs owner approval

Each item applies as written unless the owner says otherwise.

- The plan's extra `TokenError` fields (layer, document, line, column) beyond the design doc's path, kind and message. Default: kept. (`Severity` itself is Decided.)
- Public `RawTokenValue`, `RawValueKind` and `TokenValueKind` types. Default: kept (D-04 decided the raw type; the names stand unless renamed).
- Kinds the design doc does not name: `MissingRootValue`, `InvalidUtf8`, `UnsupportedEncoding`, `NestingTooDeep`, `NumberOutOfRange`, `StrictJsonViolation`, `UnknownProperty`, `InvalidPropertyValue`, `CaseOnlyNameCollision`, `EmptyName`, `InvalidRootToken`, `IncompleteToken`, `PointerTargetNotToken`, `RefAndValue`, `DependsOnBrokenToken`. Default: kept, as section 5 lists them.
- `ReadFailed` (T07.6.3). Default: kept.
- `ConversionFailed` and `TypeMismatch` entering `Errors` for a live handle (section 5). Default: listed.
- An in-repo UTF-8 validator and number parser (and possibly a correctly rounded fallback) in the core, needed for identical behavior across targets. Default: built (D-08 requires one parser on every target).
- Not designed in, and not built unless asked: a public snapshot view for multi-value reads across threads, and a `RelatedPaths` list on `TokenError` (cycle members are named in the message).

## 8. Open questions

None for the owner. Points the owner left to this appendix, **Decided by recommendation (F01.2)**:

- No partial tree for a file that fails to parse (section 2).
- Raw-value change detection compares JSON structure, ignoring whitespace and comments, matching "alters no resolved value"; `-0` and `0` compare equal (section 6).
- A sub-property reference supplies no type (A05 counts only whole-value references), so such a token needs an explicit or group type, else `MissingType`.
- An object with `$value` at the document root is `InvalidRootToken` (A20 calls it an error and names no kind).
- An empty name gets its own Advisory kind, `EmptyName` (A16 calls for a warning and names no kind).
- The `Strict`-only cheap checks (Q26) report `TypeMismatch`, the kind a `number` token with a string value already uses.

Notes, not questions: spec examples that break the normative text (Example 12's `string`, Examples 14 to 18, 25 and 54) are fixtures with expected errors, never valid files (A02); sub-value aliases inside raw composites are listed, not substituted, until Phase 10 settles array references (A19).
