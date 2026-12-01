# Phase 01 decision drafts: D-02, D-04, D-06, D-07, D-08

Drafts for the owner, for [phase-01-design.md](../done/phase-01-design.md) F01.8 (T01.8.2, T01.8.4, T01.8.6, T01.8.7, T01.8.8). Nothing here is decided until the owner answers and the line is recorded in [project_decisions.md](../../project_decisions.md). Each section ends with a paste-ready "decided X, not Y, because Z" line and a "Tests that prove it" list.

D-06 and D-07 both depend on whether `TokenError` gets a severity, so that question comes first, in [Cross-cutting: TokenError severity](#cross-cutting-tokenerror-severity). The owner can answer it together with D-03's warning, D-06 and D-07.

D-02 uses the measured results of the Phase 02 session's reader spike, [utf8jsonreader-spike.md](utf8jsonreader-spike.md).

## The constraints every option is judged against

From [CLAUDE.md](../../CLAUDE.md) ("THE PURPOSE", "Coding Conventions") and [project_decisions.md](../../project_decisions.md):

- **Byte-identical round trip**: load then save with no edits returns the exact input bytes; every edit changes only the text it affects; an edit that would leave invalid JSON or a dangling alias is refused and the document is unchanged.
- **Targets** `netstandard2.0;net8.0;net10.0`; the `netstandard2.0` asset is tested on a `net48` host and runs in Unity (Mono and IL2CPP).
- **AOT, trimming and IL2CPP safe**; no reflection-based serialization, no `Reflection.Emit`.
- **No dependency** beyond the base library, plus the `System.Text.Json` package on `netstandard2.0` (kept "for now"; the core's use stays narrow so an in-repo reader could replace it without an API change).
- **Lenient by default**, and `Strict` rejects anything outside the spec (design doc *DTCG spec coverage*; D-03).
- **Reload never throws**; content problems are `TokenError` values.
- **Per-frame reads** go through cached handles over an immutable resolved snapshot (F01.2 T01.2.5).
- **Easy to test**: the owner prefers the options that make the byte-identical round trip easy to guarantee and to test. Every behavior gets a unit test, and every bug fix a regression test.

Already decided and not reopened here: D-01 targets, D-03 lenient JSON (comments and trailing commas kept by default, rejected under `Strict`; a plain `"comment"` member is a warning, an error under `Strict`), D-05 layers follow the Resolver Module, D-10 generators only, D-12 MIT.

## Verified facts used below

| # | Fact | Source |
| --- | --- | --- |
| F1 | `Utf8JsonReader` exposes `TokenStartIndex` ("the index that the last processed JSON token starts at ... skipping any white space"), `BytesConsumed`, `ValueSpan`, `ValueSequence`, `HasValueSequence`, `ValueIsEscaped`, `CurrentDepth`, `CopyString`, `ValueTextEquals`, `TryGetDouble`, `TryGetSingle` and `GetComment`, all listed under the `netstandard-2.0` moniker (the `System.Text.Json` package). `ValueIsEscaped` came in a later package release than the original API, so confirm it in the version that gets pinned (T01.4.5); the spike used package 11.0.0. | [Utf8JsonReader (netstandard-2.0 view)](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader?view=netstandard-2.0) |
| F2 | `JsonCommentHandling` has three values. `Disallow` (0) is the default and throws on a comment. `Skip` (1) "behaves as if no comments are present". `Allow` (2) "treats them as valid tokens. While reading, the caller can access the comment values". | [JsonCommentHandling](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsoncommenthandling) |
| F3 | The `JsonDocumentOptions.CommentHandling` setter throws `ArgumentOutOfRangeException` for any value above `Skip`, so **`JsonDocument` cannot surface comments**: `Allow` is rejected. | [JsonDocumentOptions source](https://source.dot.net/System.Text.Json/System/Text/Json/Document/JsonDocumentOptions.cs.html), [CommentHandling docs](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsondocumentoptions.commenthandling) |
| F4 | `Utf8JsonReader` does **not** skip a UTF-8 BOM: "If the file contains a UTF-8 byte order mark (BOM), remove it before passing the bytes to the `Utf8JsonReader` ... Otherwise, the BOM is considered invalid JSON, and the reader throws an exception." The spike confirmed this on every host. | [Use Utf8JsonReader](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/use-utf8jsonreader); spike |
| F5 | `JsonElement.GetProperty`: "If a property is defined multiple times for the same object, the method matches the last such definition." Matching is ordinal and case-sensitive. | [JsonElement.GetProperty](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonelement.getproperty) |
| F6 | `AllowDuplicateProperties` (default `true`; `false` throws `JsonException`) exists on `JsonDocumentOptions` and `JsonSerializerOptions` from .NET 10. It applies to the whole document (one exception), so it cannot produce a per-token `TokenError`. `Utf8JsonReader` itself passes duplicate keys to the caller untouched (spike). | [JsonDocumentOptions source](https://source.dot.net/System.Text.Json/System/Text/Json/Document/JsonDocumentOptions.cs.html), [JsonSerializerOptions.AllowDuplicateProperties](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonserializeroptions.allowduplicateproperties); spike |
| F7 | `Utf8JsonWriter.WriteNumberValue(double)` uses `Utf8Formatter` on `NET` targets. Downlevel (any non-`NET` asset, including the package's `netstandard2.0` and `net462` builds) it uses `value.ToString(JsonConstants.DoubleFormatString, CultureInfo.InvariantCulture)`. The source comment says older frameworks "do not produce roundtrippable strings by default" and describes the downlevel format as `G17`; the constant's definition was not read. So `Utf8JsonWriter` output **differs between our targets**. | [Utf8JsonWriter.WriteValues.Double.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System/Text/Json/Writer/Utf8JsonWriter.WriteValues.Double.cs) |
| F8 | On .NET Core 3.0 and later, the default `G` precision for `Double` is the "smallest round-trippable number of digits"; "in .NET Framework, G15 is the default". "In .NET Framework and in .NET Core versions earlier than 3.0, the "R" format specifier fails to successfully round-trip Double values in some cases"; the docs recommend `G17` (Double) and `G9` (Single) there. `G` uses scientific notation unless the exponent "is greater than -5 and less than the precision specifier", with an uppercase `E` and at least two exponent digits. | [Standard numeric format strings](https://learn.microsoft.com/en-us/dotnet/standard/base-types/standard-numeric-format-strings), [Double.ToString (.NET Framework 4.8)](https://learn.microsoft.com/en-us/dotnet/api/system.double.tostring?view=netframework-4.8) |
| F9 | ECMAScript `Number.prototype.toString` uses scientific notation when the magnitude "is greater than or equal to 10^21 or less than 10^-6"; then "the returned string always explicitly specifies the sign of the exponent"; and "Both `0` and `-0` have `"0"` as their string representation." `JSON.stringify` formats numbers the same way, so this is what JavaScript DTCG tools write. | [MDN Number.prototype.toString](https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Number/toString) |
| F10 | RFC 8259 §4: "The names within an object SHOULD be unique." "When the names within an object are not unique, the behavior of software that receives such an object is unpredictable. Many implementations report the last name/value pair only." | [RFC 8259](https://www.rfc-editor.org/rfc/rfc8259) |
| F11 | RFC 8259 §8.1: "Implementations MUST NOT add a byte order mark (U+FEFF) to the beginning of a networked-transmitted JSON text. In the interests of interoperability, implementations that parse JSON texts MAY ignore the presence of a byte order mark rather than treating it as an error." | RFC 8259 |
| F12 | RFC 8259 §6: binary64 gives "good interoperability"; leading zeros are not allowed; the exponent may use `e` or `E` with an optional sign; the grammar has no NaN or infinity. §9: "A JSON parser MAY accept non-JSON forms or extensions." | RFC 8259 |
| F13 | DTCG 2025.10 says nothing about duplicate member names, encoding, BOMs, number precision or number formatting. Its normative references include RFC 8259 and RFC 6901. | Spec §4, §8.7, Appendix B.1 |
| F14 | Terrazzo parses with Momoa in `mode: 'jsonc'`, `ranges: true`, `tokens: true`, and does **not** set `allowTrailingCommas`. Terrazzo therefore accepts comments and rejects trailing commas. | `packages/parser/src/lib/momoa.ts` lines 4-9 (Terrazzo commit `f4418d2`); [Momoa README](https://github.com/humanwhocodes/momoa) ("`allowTrailingCommas` - set to `true` to allow trailing commas ... in `"json"` and `"jsonc"` modes") |
| F15 | Terrazzo is inconsistent on duplicate keys. `getObjMember` returns the **first** match (`node.members.find(...)`), while `getObjMembers` and Momoa's `evaluate` build plain objects in which the **last** wins. No duplicate-key diagnostic was found in the parser sources read. | `packages/json-schema-tools/src/momoa.ts` lines 45-68 (Terrazzo commit `f4418d2`); Momoa `js/src/evaluate.js` lines 60-73 |
| F16 | Momoa treats U+FEFF as whitespace only in `json5` mode, not in `jsonc`. Whether Terrazzo strips a BOM before parsing was **not verified**. | Momoa `js/src/tokens.js` lines 39-48 |
| F17 | Terrazzo does not preserve bytes when writing: it rebuilds source text with `momoa.print(document, { indent: 2 })`. It gives no guidance on in-place number writing. | `packages/parser/src/parse/load.ts` line 95 (Terrazzo commit `f4418d2`) |
| F18 | Spike: one `Utf8JsonReader` pass with `Allow` and `AllowTrailingCommas = true`, keeping the gaps between tokens as trivia, reproduced every loadable input byte for byte. It gave identical output on `net8.0`, `net10.0`, `net48` with the package's default `lib/net462` asset, and `net48` forced onto the package's `netstandard2.0` asset. `Read()` does not validate UTF-8 inside strings, names or comments. A file holding only a comment raises no error. `JsonException.LineNumber` and `BytePositionInLine` are 0-based byte counts, exact for bad values, with `Path` null. | [utf8jsonreader-spike.md](utf8jsonreader-spike.md) |
| F19 | Spike: two inputs cannot be read even with `Allow`: a comment between a property name and its colon (`{"a" /*c*/ : 1}`), and a `//` comment that contains U+2028 or U+2029. | [utf8jsonreader-spike.md](utf8jsonreader-spike.md), "Reader limitations" |
| F20 | Spike: on `net48`, NuGet resolves `System.Text.Json`'s `lib/net462` build, not its `netstandard2.0` build. The `net48` host therefore tests AmberIndex's `netstandard2.0` asset but not the `System.Text.Json` DLL that Unity loads, unless the test project forces the package's `netstandard2.0` asset. | [utf8jsonreader-spike.md](utf8jsonreader-spike.md), "Plan correction" |

## Cross-cutting: TokenError severity

**Why it blocks D-06 and D-07.** The design doc's `TokenError` has only path, kind and message (*Design*, core types). D-03 already needs a non-blocking finding: a plain `"comment"` member is kept "with a warning". The same applies to case-only name collisions (spec §5.1: "Tools MAY display a warning when token names differ only by case"), to duplicate keys if D-07 picks last-wins, and to unknown `$type` values if D-06 reports them by default. Without a severity, each of these must be either a full error, which blocks that token and contradicts "lenient", or silent, which contradicts D-03. The question is open in [phase-02-read.md](../done/phase-02-read.md), Open questions ("Add `Severity` (Error, Warning) to `TokenError`?").

**Options.**

1. **A `Severity` enum (`Error`, `Warning`) on `TokenError`**, with one list and one `Errors` event. This is the smallest API change and keeps one reporting path; consumers filter with `e.Severity == TokenSeverity.Error`. The name `TokenError` reads slightly oddly for a warning, but it is the name the design doc uses.
2. **A separate `Warnings` list and event.** `Errors` keeps meaning "blocking", but the reporting surface and the change-event plumbing (Phase 07) double.
3. **Rename to `TokenDiagnostic` with a severity.** The cleanest naming, but it departs from the type name in the design doc (an override the owner would have to approve).

**Recommendation: option 1**, with the severity fixed per `TokenErrorKind`, in one of three classes. This classification is what lets D-06 be stated in one sentence.

| Class | Default | Under `Strict` | Examples |
| --- | --- | --- | --- |
| **Error** | Error | Error | malformed JSON; `$value` together with child tokens (spec §6.1: "Tools MUST report this as an error"); missing type (§8); invalid name characters (§5.1.1); circular or missing alias |
| **Violation** (outside the spec, recoverable) | Warning | Error | comments; trailing commas; plain note member (D-03); `$type` not in §8 or §9; unknown `$` member; duplicate member name (D-07) |
| **Advisory** (spec-valid, questionable) | Warning | Warning | case-only name collision (§5.1) |

A warning never blocks resolution. An error blocks only the token or document it names: one circular alias does not stop the other tokens resolving.

Line and column: the reader reports 0-based byte positions (F18). `TokenError` should give 1-based lines and columns, as editors show them; whether the column counts bytes or characters is for T01.2.4 to decide.

> Paste line: Decided to add `Severity` (`Error`, `Warning`) to `TokenError`, fixed per `TokenErrorKind` as Error, Violation (a warning by default, an error under `Strict`) or Advisory (always a warning), with warnings in the same `Errors` list and event and never blocking resolution, not a separate warnings channel or silent acceptance, because D-03, D-06 and D-07 all need a non-blocking finding and one list keeps a single reporting path for "a reload never throws". This goes beyond the design doc's `TokenError` (path, kind, message); owner-approved, and Victor may review it through a GitHub issue.

Owner sub-question: does the set-wide `Errors` event fire when only warnings change? Recommendation: yes, because the event reports the whole current list; Phase 07 pins it.

---

## D-02 Parser model

**Question.** How does the reader turn bytes into the document tree that both the resolver and the in-place writer use?

### Options

**A. One `Utf8JsonReader` pass over the whole UTF-8 buffer, building our own node tree with byte spans.** The reader runs with `CommentHandling = Allow` and `AllowTrailingCommas = true` in both modes; `Strict` changes severities, not the reader options (see D-06). The original `byte[]` is kept; nodes store `(offset, length)` for every key, value, member and comment, and the gaps between tokens are trivia.

- **Round trip:** an unedited `Save` writes the retained buffer verbatim, so the byte-identical promise holds by construction rather than by reassembly. The spike shows the stronger property too: tokens plus trivia gaps reassemble every loadable input byte for byte on `net8.0`, `net10.0` and both `net48` assets (F18). Edits are splices into a copy of the buffer.
- **Offset rules** (measured by the spike, [utf8jsonreader-spike.md](utf8jsonreader-spike.md) "Offset rules"):
  - A token starts at `TokenStartIndex`: the opening quote for strings and property names, the first `/` for comments.
  - A token's end comes from `ValueSpan`: add 2 for the quotes on strings and names, 2 for `//`, 4 for `/* */`.
  - Never use `BytesConsumed` for spans: it includes the colon after a property name and the line ending after a `//` comment. Container ends come from the `EndObject`/`EndArray` token's own start plus 1.
  - Gaps between tokens contain only whitespace, commas and colons, and a trailing comma sits in the gap before the closing bracket.
- **Comments** (F2): with `Allow`, comments are visible tokens. They can be recorded, which Phase 03 structural edits need in order to know which comment sits beside which member, and reported under `Strict`. `Skip` would hide them, making D-03's `Strict` error undetectable.
- **Trailing commas:** with `AllowTrailingCommas = true` the reader does not report them. At each closing bracket, a `,` in the gap before it (per the offset rules) is a trailing comma, with an exact position for line and column. This finds every trailing comma, where a second, strict pass would stop at the first exception.
- **Duplicates and escaped names:** the reader passes duplicate keys through untouched (F6), so D-07 is entirely ours. Names are compared after unescaping (`ValueIsEscaped`, `CopyString`); `"a\u002Eb"` is the name `a.b`, an invalid name under §5.1.1.
- **Malformed JSON:** the reader throws `JsonException` with 0-based byte `LineNumber` and `BytePositionInLine` (F18). `Load` catches it and returns one `TokenError`, so load and reload never throw.
- **Wrapper the library must add around the reader**, the same on every target (spike, "Wrapper the library must add"):
  1. **BOM prefix:** the reader rejects a UTF-8 BOM (F4). Strip it, keep it as a prefix that `Save` writes back, and offset every position by 3 (D-07).
  2. **Our own UTF-8 validation:** `Read()` does not validate UTF-8 inside strings, names or comments (F18). The loader validates the buffer itself and reports a malformed-JSON `TokenError` with a position, so invalid bytes never reach a value or the writer.
  3. **Root-value check:** a file holding only a comment (or only whitespace) raises no reader error (F18). The loader checks that exactly one root value exists and that it is an object (tokens and groups are JSON objects, so any other root holds no tokens; the spec text on the root was not checked), and reports a `TokenError` otherwise.
  4. **Position conversion:** the reader's 0-based byte positions become `TokenError` lines and columns (see the severity section).
  5. **Depth limit:** `MaxDepth` defaults to 64 and is set explicitly (Phase 13 picks the value).
- **AOT and Unity:** `Utf8JsonReader` is a `ref struct` with no reflection, so it is safe under trimming, Native AOT and IL2CPP. Using only reader APIs keeps an in-repo reader possible later (project_decisions, Platforms).
- **`netstandard2.0`:** every API above is listed for the package (F1). `ReadOnlySpan` and `ReadOnlyMemory` come from `System.Memory`, which the package brings anyway. Because `net48` resolves the package's `lib/net462` build (F20), the test project should also run the reader tests against the package's forced `netstandard2.0` asset, the build Unity loads (feeds T01.4.3 and T01.4.5).
- **Allocation:** one node object per member plus the retained buffer; no pooled arrays outlive the load. Per-frame reads never touch this tree; they read the resolved snapshot (T01.2.5).

**Caveat to D-03 for the owner (F19).** Two inputs cannot be loaded even though D-03 accepts comments. Both become malformed-JSON `TokenError`s on every target:

- a comment between a property name and its colon, for example `{"a" /*c*/ : 1}`;
- a `//` comment that contains U+2028 or U+2029.

Both are rare. Supporting them would mean pre-processing the buffer or writing our own tokenizer (option D), which is out of proportion for v1. Recommendation: accept the limitation, document it next to D-03 (user guide, Phase 15), and pin it with tests so a future `System.Text.Json` change that lifts it is noticed. The owner should confirm, since D-03 as recorded reads as "comments are accepted" without exception.

**B. `JsonDocument.Parse` for structure, plus a span side table.**

- `JsonDocument` exposes no source offsets for elements, so the side table needs a second `Utf8JsonReader` pass: two parses that must stay in step.
- `JsonDocument` rejects `CommentHandling.Allow` (F3), so comments must come from that second pass anyway.
- A `JsonDocument` rents pooled buffers and must be disposed. Keeping it for the document's lifetime ties up pooled memory, and `Clone()` copies everything; either way a `System.Text.Json` DOM sits at the centre of the model.
- `AllowDuplicateProperties = false` (F6) throws for the whole document and exists only from .NET 10, so duplicates still need our own detection.
- Round trip: only as good as A if `Save` also writes the retained bytes, in which case `JsonDocument` adds nothing the writer uses.

**C. `JsonNode` (a mutable DOM) or `JsonSerializer`.** Rejected outright. Writing back through them re-serializes the file, losing formatting, number lexemes and comments, and `JsonSerializer` with reflection breaks the AOT rule.

**D. An in-repo tokenizer instead of `System.Text.Json`.** It would remove the `netstandard2.0` package dependency and could lift the F19 limitations, but project_decisions keeps the package "for now". Option A keeps this door open; it is not a v1 choice.

### Spec and RFC

The Format Module only says token files are JSON (§4). RFC 8259 §9 lets parsers accept extensions such as comments and trailing commas (F12), which is what D-03 relies on.

### Terrazzo

Terrazzo parses to a Momoa AST with ranges and tokens (F14), conceptually option A (its own tree with positions), but it re-prints the source instead of preserving bytes (F17).

### Recommendation

Option A, with the wrapper above and the F19 caveat recorded against D-03.

> Paste line: Decided to parse with one `Utf8JsonReader` pass (comments as tokens via `JsonCommentHandling.Allow`, trailing commas allowed, spans from `TokenStartIndex` and `ValueSpan` and never from `BytesConsumed`) over the whole UTF-8 buffer into our own node tree that records the byte span of every key, value, member and comment, wrapped by our own BOM handling, UTF-8 validation and root-value check, and to make an unedited `Save` write the retained buffer verbatim; not `JsonDocument` plus a span side table, because `JsonDocument` exposes no source offsets (so spans would need a second reader pass anyway), rejects `JsonCommentHandling.Allow`, must be disposed or cloned to outlive the parse, and would put a `System.Text.Json` DOM at the centre of a model we want to keep replaceable; a spike showed the single pass reproduces every loadable input byte for byte on `net8.0`, `net10.0` and `net48`.

### Tests that prove it

All run on `net8.0`, `net10.0` and `net48` (and the forced `netstandard2.0` package asset, F20), comparing raw bytes, never parsed JSON.

- **Corpus round trip:** every fixture in `Fixtures/RoundTrip/` loads and saves byte-identically. This is the T01.6.2 corpus: LF, CRLF, CR and mixed endings, tabs, 2 and 4 spaces, no final newline, BOM, comments, trailing commas, escapes, non-ASCII, empty containers, unknown members and types.
- **Token-plus-trivia reassembly:** for every fixture, concatenating the BOM prefix, every token span and every gap in order reproduces the file exactly. Every gap contains only whitespace, commas and colons.
- **Span invariants:** every key, value and comment span is in bounds; sibling spans are ordered and do not overlap; a key span starts and ends with `"`; a value span re-reads as exactly one JSON value of the recorded kind.
- **Identity splice:** for every value in every fixture, splicing the value's span with its own bytes reproduces the file. This catches off-by-one spans that a plain round trip cannot see.
- **Offset rules pinned:** a `//` comment followed by CRLF has a span that excludes the line ending; a property name's span excludes the colon and the whitespace before it; a `/* */` span covers both delimiters.
- **Escaped names:** `{"a\u002Eb": {"$value": 1, "$type": "number"}}` gives an invalid-name `TokenError` (§5.1.1) for the unescaped name `a.b`, and the key span covers the raw escaped text; the round trip is exact.
- **Comment placement:** `//` and `/* */` comments before a member, between a colon and its value, after the last member, inside a composite `$value`, and at end of file. Each round-trips exactly, each comment span is recorded, and lenient mode reports nothing.
- **Caveat inputs (F19):** `{"a" /*c*/ : 1}` and a `//` comment containing U+2028 each give one malformed-JSON `TokenError` with a position, and no exception, on every target.
- **Trailing commas:** in an object, in an array, and inside a composite `$value`. Each round-trips exactly with no diagnostic in lenient mode; under `Strict` each gives a Violation error at the comma's line and column.
- **Wrapper checks:** invalid UTF-8 inside a string, a name, and a comment each give a malformed-JSON `TokenError` with a position. A file holding only a comment, an empty file, and a root array each give a `TokenError`.
- **Malformed JSON:** a truncated file, an unclosed string, and two root values each give one malformed-JSON `TokenError` whose line and column are the reader's 0-based byte position converted as T01.2.4 decides. `Load` does not throw, and a `Reload` with those bytes keeps the previous snapshot.
- **String input:** `Load(string)` then save-to-string returns an identical string for non-ASCII names and values (`é`, an emoji surrogate pair) and for CRLF text. A lone surrogate, which cannot be encoded as UTF-8, gives a `TokenError` instead of silently becoming U+FFFD (exact kind for Phase 13).
- **Depth:** a file nested to the configured `MaxDepth` loads; one level deeper gives a `TokenError`, not an exception.

---

## D-04 Raw value type

**Question.** What does the raw lookup return for a token whose type AmberIndex does not resolve? That covers official types not yet resolved (`dimension`, `color`, the composites), non-standard types (`boolean`, `string`) and vendor types.

### Options

**A. `JsonElement` (a clone) in the public signature.**

- Familiar to .NET developers and immediately navigable.
- Each value needs its own self-owned `JsonDocument` (`Clone()`), allocated at resolve time or on every call.
- It puts `System.Text.Json` types into the public API. Unity consumers ship the DLL anyway, so the cost is not size. The cost is that replacing the package with an in-repo reader, which project_decisions keeps open (Platforms), becomes a breaking change.
- A raw value containing a comment or trailing comma (lenient files) parses only with `CommentHandling.Skip` and `AllowTrailingCommas`; the element then no longer matches the source text.

**B. Raw text only (`string` or `ReadOnlyMemory<byte>`).**

- No `System.Text.Json` types in the signature, the exact source text, and the cheapest option (a slice of the retained buffer).
- Every consumer who wants structure must parse it, with no kind information.

**C. A `RawTokenValue` readonly struct.** The phase doc recommends this, and Phase 06 T06.3.1 already names it. It holds a `ReadOnlyMemory<byte>` over the value's exact UTF-8 text plus the token's `$type` string, and exposes:

- `Utf8` (`ReadOnlyMemory<byte>`), with no allocation;
- `GetRawText()` (`string`), which allocates;
- `Kind`, our own `RawValueKind` enum (Object, Array, String, Number, True, False, Null), taken from the first significant byte, so no `System.Text.Json` enum appears in the signature;
- `Type`, the `$type` string as written;
- `ToJsonElement()`, an on-demand conversion that allocates a self-owned element, parsed with `Skip` and trailing commas allowed. To keep the core surface free of `System.Text.Json`, this can be an extension method in a separate static class, so removing it later is a narrow, documented break.

Trade-offs of C: no allocation on access; byte-exact with what the writer keeps; safe to hold across reloads, provided the buffer a `RawTokenValue` points into is never mutated. So **edits must be copy-on-write on the document buffer** (F01.2 must guarantee this), or the struct must copy on creation. It works on `netstandard2.0` (`ReadOnlyMemory` comes from `System.Memory`, already a dependency of the package) and in C# 9 Unity code.

### Spec

Spec §7.2: "Tools SHOULD preserve references and therefore only resolve them whenever the actual value needs to be retrieved." This bears on what "raw" means for an alias token (below). Spec §5.2.3: tools "MUST preserve any extension data they do not themselves understand"; the source-slice design meets this trivially.

### Terrazzo

Terrazzo keeps both the evaluated value and the Momoa source node for each token (`originalValue`, `source.node`, in `packages/parser/src/parse/token.ts` lines 66 and 176-177, commit `f4418d2`): the same "value plus source" split as option C. JavaScript has no typed-element concern, so it gives no guidance on the signature question.

### Open points for F01.2 and the owner

- **Alias tokens:** for `"$value": "{color.base}"`, the raw lookup should return the *target's* raw value after following the alias chain (§7.2: resolve when the value is retrieved). The alias text itself stays available through the document tree. Recommendation: the resolved target.
- **Composite values with inner aliases** (for example a `border` whose `color` is `"{color.x}"`): a source slice cannot show inner aliases resolved without synthesizing new JSON. Recommendation for v1: return the source text with inner aliases unresolved, documented as such, since Phase 10 resolves composites. `RawTokenValue` holds bytes, not a span of one particular buffer, so it can carry synthesized bytes later without an API change.
- **Change events for raw values** (Phase 07): does a whitespace-only change inside a raw value count as a change? Comparing bytes says yes. A semantic comparison needs canonicalization, and whether `JsonElement.DeepEquals` exists on every target was not checked. Recommendation: compare after removing insignificant whitespace and comments; decide in Phase 07.
- **Number tokens:** recommend that the raw lookup also works for resolved types and returns the lexeme (for example `1.50`), so tools can show the exact text.

### Recommendation

Option C.

> Paste line: Decided that the raw lookup returns a `RawTokenValue` readonly struct over the value's exact UTF-8 source text (`Utf8`, `GetRawText()`, `Type` and our own `RawValueKind`), with `JsonElement` available only through an on-demand conversion, not a `JsonElement` or a bare `string` in the signature, because the source slice costs no allocation, is byte-exact with what the writer keeps, and keeps `System.Text.Json` types out of the public surface so the package can later be replaced by an in-repo reader without a breaking change.

### Tests that prove it

- **Official types:** the raw lookup of a `color` and of a `dimension` returns their exact source text, inner whitespace included, with kind Object and the right `Type`.
- **Non-standard and vendor types:** a Terrazzo-style `boolean` returns `true` (kind True); a `string` returns `"Shubby"` with its quotes (kind String); `"$type": "vendor.thing"` returns its value and the type string unchanged.
- **Lenient content inside a raw value:** an object value containing `/* note */` and a trailing comma returns exactly that text from `GetRawText()`, and `ToJsonElement()` succeeds.
- **Alias:** a `color` token aliasing `{color.base}`, directly and through a two-step chain, returns the target's raw text.
- **Immutability:** a `RawTokenValue` taken before `Reload` still returns the old text afterwards, and one taken before `SetValue` on any token in the same document is unchanged after the edit.
- **No allocation on access:** reading `Utf8` and `Kind` of a cached `RawTokenValue` allocates nothing (an allocation-counter test on `net8.0` and `net10.0`; a benchmark in Phase 14).
- **Platforms:** `ToJsonElement()` works on the `net48` host and on the forced `netstandard2.0` package asset, and the AOT smoke project reads a raw value and prints `GetRawText()`.
- **Composite with an inner alias** (v1 behavior, pending the owner): the text comes back with `{...}` unresolved.

---

## D-06 `Strict` definition

**Question.** Exactly what does `Strict` reject, and what does it leave alone?

### The governing rule

CLAUDE.md and the design doc both say: "A `Strict` option rejects anything outside the spec." The rule cuts both ways, so `Strict` must **not** reject what the spec allows.

The draft in phase-01-design.md line 93 has `Strict` reject "case-only name collisions". That contradicts the rule. Spec §5.1 says "Token names are case-sensitive, so the following example with 2 tokens in the same group whose names only differ in case is valid", and then "Tools MAY display a warning when token names differ only by case." A spec-valid file must load cleanly under a mode defined as "reject what is outside the spec". So a case-only collision is an **Advisory warning in both modes and never a `Strict` error**: the MAY permits the warning, and nothing in the spec permits rejection.

### Options

**A. `Strict` changes only severity.** The reader, the tree, the raw text and the `Save` bytes are identical in both modes. Every Violation-class finding (see the severity table) is a warning by default and an error under `Strict`; Error-class findings are errors in both modes; Advisory findings are warnings in both.

- Round trip: unaffected, by construction. A `Strict` load of a file with comments still keeps the comments, so a tool can show the errors *and* save the file unchanged.
- Testable as one invariant: for every fixture, the lenient and `Strict` trees and `Save` bytes are equal, and the `Strict` diagnostic list equals the lenient one with Violation kinds promoted.
- AOT, `netstandard2.0`, allocation: no difference between modes.

**B. `Strict` changes the reader:** comments and trailing commas are `Disallow`ed in `JsonReaderOptions`, so the first one throws and becomes a malformed-JSON error.

- Reports only the first problem.
- A `Strict` document with one comment has no tree at all, so it cannot be edited or saved.
- Two reader configurations double the test matrix.

**C. Option A, but no default warning for unknown `$type` values** (only `Strict` reports them). Less noisy for files full of Terrazzo `boolean`/`string` tokens, but inconsistent with D-03: a plain `"comment"` member warns by default, and an unknown type breaks a spec MUST just as clearly (§8: "every design token MUST use one of these types").

### What each input does (recommended option A)

| Input | Spec basis | Default | `Strict` |
| --- | --- | --- | --- |
| `//` or `/* */` comment | §4 says JSON; RFC 8259 §9 lets parsers accept extensions; D-03 | Warning (Violation) | Error |
| Comment between a name and its colon, or a `//` comment containing U+2028/U+2029 | reader limitation (F19), not a spec rule | Error (malformed JSON) | Error |
| Trailing comma | as for comments; D-03 | Warning (Violation) | Error |
| Plain note member, for example `"comment": "..."` | §6.1: groups hold tokens, groups and `$` properties; D-03 | Warning (Violation) | Error |
| `$type` not in §8 or §9 (`boolean`, `string`, `vendor.thing`) | §8: "every design token MUST use one of these types" | Warning (Violation); value kept raw | Error; value still kept raw and round-trips |
| Official type AmberIndex does not resolve yet (`dimension`, `color`, `shadow`, ...) | in the spec | **Nothing** | **Nothing** (must never be rejected) |
| Unknown `$` member (`$foo`) in a token or group | §5.1.1: "All properties defined by this format are prefixed with the dollar sign"; names "MUST NOT begin with the `$` character" | Warning (Violation) (see note) | Error |
| Duplicate member name | RFC 8259 §4: names SHOULD be unique; spec silent; D-07 | Warning (Violation) | Error |
| Case-only name collision | §5.1: valid; "MAY display a warning" | Warning (Advisory) | **Warning** (Advisory) |
| UTF-8 BOM | RFC 8259 §8.1: parsers "MAY ignore"; spec silent; D-07 | Nothing | Nothing |
| `$value` together with child tokens | §6.1: "Tools MUST report this as an error" | Error | Error |
| No resolvable `$type` | §5.2.2, §8 | Error | Error |
| `{`, `}` or `.` in a name | §5.1.1 MUST NOT | Error | Error |
| Value not matching its resolved type (`number` with a string value) | §8.7: "MUST be a JSON number value"; §8: an error "SHOULD be displayed" | Error | Error |

Note on `$foo`: [phase-02-read.md](../done/phase-02-read.md) T02.2.1 currently treats a name starting with `$` (other than the reserved ones) as an invalid-name **error** in both modes. Classing it as a Violation instead lets files from other tools load cleanly in lenient mode. A top-level `"$schema"` member is a common example; the 2025.10 text does not define `$schema`, and its §4.2 editor's note only says the group "is currently exploring the addition of a JSON Schema". The owner should pick one; this draft recommends Violation.

Adjacent, but outside D-06: shape checks for raw official types (a `dimension` without `unit`) are T02.7.3, and unknown units are Phase 10 (T10.1.1).

### Terrazzo

Terrazzo has no single strict switch. Its validation is a set of lint rules that a config can enable (`packages/parser/src/lint/plugin-core/rules/`, for example `valid-number.ts` and `required-type.ts`). Its parser accepts comments but rejects trailing commas (F14), so a trailing comma left by a lenient AmberIndex user would fail in Terrazzo. That is one more reason to keep the Violation warning on by default.

### Recommendation

Option A (a severity-only `Strict`), with unknown `$type` values warned about by default. The API shape (a `Strict` flag on load options, per document) goes into the public API draft (T01.3.1).

> Paste line: Decided that `Strict` changes only diagnostic severity, never what is parsed, kept or saved: every finding that is outside the spec but recoverable (comments, trailing commas, plain note members, `$type` values not in spec §8 or §9 including `boolean` and `string`, unknown `$` members, duplicate member names) is a warning by default and an error under `Strict`; spec-valid but questionable input (case-only name collisions, which spec §5.1 calls valid and only "MAY" warn about) stays a warning in both modes; and a UTF-8 BOM is accepted silently in both. Not a `Strict` that switches the JSON reader to reject on the first problem, or one that rejects case-only collisions, because `Strict` may reject only what is outside the spec, and a mode that changed the tree or the bytes would break the round-trip promise and report only the first problem.

### Tests that prove it

One fixture per row under `Fixtures/Strict/`. Each test asserts kind, severity, path, line and column in both modes, plus a byte-exact round trip in both modes.

- **Warning in lenient mode, error under `Strict`:** `comment-line.tokens.json`, `comment-block.tokens.json`, `trailing-comma-object.tokens.json`, `trailing-comma-array.tokens.json`, `note-member.tokens.json` (`"comment": "tuned for the boss fight"`), `nonstandard-boolean.tokens.json`, `nonstandard-string.tokens.json`, `vendor-type.tokens.json`, `unknown-dollar-member.tokens.json` (`$foo`), `root-schema-member.tokens.json` (`"$schema"`, pending the owner's `$foo` choice), `duplicate-key.tokens.json` (D-07).
- **Warning in both modes:** `case-only-names.tokens.json` (`font-size` and `FONT-SIZE`, the spec's own example). Both tokens load and resolve in both modes.
- **Nothing in either mode:** `bom.tokens.json`. `official-unresolved-types.tokens.json`, with one token each of `dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, `strokeStyle`, `border`, `transition`, `shadow`, `gradient` and `typography`. `spec-clean.tokens.json`, a valid file built from spec examples with the comments removed, gives zero diagnostics in both modes.
- **Error in both modes:** `value-and-children.tokens.json` (§6.1), `missing-type.tokens.json`, `invalid-name-dot.tokens.json`, `number-type-string-value.tokens.json`, and the two F19 inputs.
- **Mode invariant:** for every fixture in the whole corpus, the lenient and `Strict` loads produce identical `Save` bytes and identical tree shapes, and the `Strict` diagnostics equal the lenient ones with Violation kinds promoted to Error.
- **No cascade:** under `Strict`, a file with one comment and one valid `number` token still resolves that token, because the comment error is document-level and blocks nothing. The owner should confirm this.

---

## D-07 Duplicate keys and BOM

**Question.** (1) What happens when one JSON object holds the same member name twice? (2) What happens to a UTF-8 byte order mark?

### Duplicate member names: options

`Utf8JsonReader` passes duplicate keys to the caller untouched (F6), so this is entirely our decision. Detection is the same in every option: names are compared after unescaping, ordinally and case-sensitively, within one object only. A repeat across layers is an override (D-05), not a duplicate. In every option, **both members stay in the tree and the file round-trips byte for byte**; only the meaning differs.

**A. The last occurrence wins, plus a Violation warning** (an error under `Strict`).

- Matches RFC 8259 §4's "many implementations report the last name/value pair only" (F10), as well as `JSON.parse` and `JsonElement.GetProperty` (F5). AmberIndex then reads the same value as most other tools reading the same file, which matters because one value drives several systems.
- Consequence to document: a duplicated *group* is replaced, not merged. `{"g": {"a": ...}, "g": {"b": ...}}` has `g.b` and no `g.a`, exactly as `JSON.parse` sees it, and an alias to `{g.a}` is then a missing-target error.
- Edits: `SetValue` on a duplicated path edits only the effective (last) member's span. Structural edits (rename, move, delete) on a duplicated name are refused until the file is fixed, because "which member" is ambiguous (a Phase 03 detail).

**B. An error by default** (the token at that path is invalid, and handles keep their last good value).

- Safest against silent disagreement. But a file that every JavaScript tool reads without complaint would then lose a value in AmberIndex, which contradicts lenient-by-default and D-03's reasoning that lenient reading must never lose a file someone can still use.

**C. The first occurrence wins, plus a warning.** This matches Terrazzo's `getObjMember` (F15), but not `JSON.parse`, `JsonElement`, or Terrazzo's own `evaluate` and `getObjMembers`. Terrazzo is inconsistent here, so following it buys no interoperability.

### BOM: options

**A. Accept, remember and write back exactly, in both modes, with no diagnostic; never add a BOM to a file that lacks one.** RFC 8259 §8.1 lets parsers ignore a BOM (F11). Its "MUST NOT add" is satisfied, because AmberIndex never *adds* one; it only keeps what the author's file already had. `Utf8JsonReader` throws on a BOM (F4), so the loader strips it, keeps it as a prefix and offsets every span by 3 (the D-02 wrapper). An unedited `Save` writes the retained buffer, BOM included.

**B. Accept, and drop it on save.** Breaks the byte-identical round trip.

**C. Reject under `Strict`.** RFC 8259 §8.1 explicitly lets parsers ignore a BOM, so a BOM is not "outside the spec". Rejecting it would also break files saved by Windows editors that add one.

Related: a UTF-16 or UTF-32 BOM (`FF FE`, `FE FF`, ...) means the text is not UTF-8, which RFC 8259 §8.1 requires outside closed ecosystems. Recommendation: a clear malformed-JSON `TokenError` naming the encoding, never a garbled load. For string input, a leading U+FEFF character is treated like the byte BOM: kept, and given back by save-to-string.

### Terrazzo

Duplicates: see the options above (F15). BOM: Momoa's `jsonc` mode does not treat U+FEFF as whitespace (F16); whether Terrazzo strips it before parsing is **unverified**.

### Recommendation

Duplicates: option A. BOM: option A.

> Paste line: Decided that duplicate member names in one object are kept and round-trip byte for byte, the last occurrence wins (as RFC 8259 §4 notes "many implementations" do, and as `JSON.parse` and `JsonElement.GetProperty` do), and each repeat is a Violation warning naming both positions, an error under `Strict`; not an error by default and not first-wins, because spec 2025.10 is silent, RFC 8259 makes uniqueness only a SHOULD, last-wins is what most other tools read from the same file, and a lenient reader must not lose a file other tools still read.

> Paste line: Decided that a UTF-8 BOM is accepted, remembered and written back exactly in both modes, and never added to a file that lacks one; not dropped on save or rejected under `Strict`, because RFC 8259 §8.1 lets parsers ignore a BOM and forbids only adding one, and the round trip must be byte-identical.

### Tests that prove it

- `bom-lf.tokens.json` and `bom-crlf.tokens.json` (`EF BB BF`, then JSON): byte-exact round trip; `GetDouble` reads the values; the reassembly and identity-splice tests (D-02) pass, which proves the 3-byte offset is right.
- On a BOM file, `SetValue` keeps the BOM and changes only the value's bytes (a before/after pair).
- A file without a BOM still has none after `SetValue`: the writer never adds one.
- `Load(string)` with a leading U+FEFF character: save-to-string gives it back unchanged.
- A stream starting with a UTF-16 LE BOM (`FF FE`) gives a malformed-JSON `TokenError` naming the encoding, and no exception.
- A BOM after leading whitespace gives a malformed-JSON `TokenError` (a BOM is only a BOM at offset 0).
- `duplicate-token.tokens.json`, `{"Speed": {"$value": 1, "$type": "number"}, "Speed": {"$value": 2, "$type": "number"}}`: byte-exact round trip; `GetDouble("Speed") == 2`; one warning (`DuplicateMember`, path `Speed`, at the line and column of the second key); under `Strict` the same finding is an error.
- A duplicate `$value` inside one token, and a duplicate `$type` (`number`, then `color`): the last one is effective, with one warning each.
- `duplicate-group.tokens.json` (`g` twice with different children): only the second group's tokens are listed, and an alias to a token that existed only in the first group gives a missing-target error.
- Escaped duplicate: `"Speed"` and `"Sp\u0065ed"` in one object count as duplicates.
- Case-only names: `"Speed"` and `"speed"` are not duplicates; they give only the Advisory case warning (D-06).
- `SetValue("Speed", 3)` on `duplicate-token.tokens.json` changes only the second member's value text; the first member's bytes are untouched.
- The same name in two layers produces no duplicate warning, because it is an override (D-05).

---

## D-08 Number writing

**Question.** When `SetValue` writes a new number, what exact text does it produce? And what does `GetSingle` do with a `double` that a `float` cannot represent exactly?

Reading is not in question: an unedited number keeps its lexeme byte for byte (`1.0`, `1e2`, `-0` and `1.50` all survive), because the writer touches only the spans it edits (D-02; the spike covered `1.50`, `1e3`, `-0`, `1E-7` and huge numbers, F18).

### Options for the text `SetValue` writes

**A. The runtime's default `double.ToString(CultureInfo.InvariantCulture)`.**

- On `net8.0` and `net10.0` this gives the shortest round-trippable digits, but switches to `E` notation, with an uppercase `E` and a two-digit exponent, for large and small magnitudes (F8; for example `1E+15` and `1E-05`; the exact thresholds would need a test).
- AmberIndex's `netstandard2.0` asset runs on .NET Framework and on Unity's Mono class library. There the default is `G15` (F8), which does not round-trip: `0.1 + 0.2` would be written as `0.3`. So **the same call writes different text on different targets**, against the rule never to let the `netstandard2.0` build silently behave differently.

**B. `Utf8JsonWriter.WriteNumberValue`.** It also differs by target: `Utf8Formatter` on `NET`, `G17` downlevel (F7), so `0.1` becomes a 17-digit string. Rejected for the same reason.

**C. Our own formatting, identical on every target.**

1. **Digits:** the shortest decimal digit string that parses back to the same `double` (for the `float` overload, the same `float`). On `NET`, the runtime's `"R"` output is correct (F8) and can supply digits and exponent. On `netstandard2.0`, "R" is documented as unreliable (F8): use `G15`, then `G16`, then `G17`, keeping the first that parses back to the same value. That yields a shortest-length string for doubles, but it relies on .NET Framework's `double.Parse` being correctly rounded, which is **not verified**. If the parity table below fails on `net48`, port .NET's own MIT-licensed shortest-digit code (`Number.Formatting.cs`) as an internal, `netstandard2.0`-only file with its licence notice.
2. **Layout:** ECMAScript `Number::toString` rules (F9). Plain digits for magnitudes from 1e-6 up to, but not including, 1e21; otherwise `d.ddde+N` or `d.ddde-N`, with a lowercase `e` and an explicit sign. This is exactly what `JSON.stringify` writes, and so what Terrazzo and other JavaScript DTCG tools write. A file edited by AmberIndex then looks like one edited by those tools, and "never exponent unless needed" gets a precise, testable meaning.
3. **Culture:** always invariant. The output never contains a `,` decimal separator, whatever the current culture.
4. **`-0`:** written as `0`, matching ECMAScript (F9) and keeping `-0` out of newly written files. An existing `-0` lexeme is left untouched and reads as `-0.0`. Owner alternative: write `-0`, preserving the sign bit.
5. **NaN and infinities:** JSON cannot represent them (RFC 8259 §6), so `SetValue` refuses with `ArgumentOutOfRangeException` (a programmer error per CLAUDE.md) and the document is unchanged. This depends on F01.3's edit-result shape: if edits return a result, it becomes a refused-edit result instead.
6. **No-op edits:** if the new value equals the current value (`==` on `double`), the text is not touched. So `"1.50"` stays `1.50` after `SetValue(1.5)`, and a no-op save stays byte-identical.
7. **Integers:** the `int` and `long` overloads write plain decimal digits (`-2147483648`).

Trade-offs of C: a little more code than A, but one output on every target, always valid JSON, the shortest form, readable, and pinned by one expected-text table that every target framework runs. AOT and Unity: plain string work, no reflection. Allocation: one small string per edit, and edits are not per-frame.

### `GetSingle` precision

The resolved model stores `double` (T01.2.3).

- **Recommended:** `GetSingle` returns `(float)value`, the nearest `float`. Precision loss is silent: `16777217` reads as `16777216f`, and `0.1` reads as `0.1f`. A finite `double` outside `float`'s finite range (for example `1e39`) is a conversion failure (`TryGetSingle` returns false; `GetSingle` throws per the T01.3.2 table) instead of silently returning infinity.
- **Alternative:** parse the lexeme directly to `float` at resolve time and cache it. That avoids the rare double-rounding difference between `(float)double` and a direct decimal-to-`float` parse, at 4 extra bytes per token, but aliased and overridden numbers would still pass through `double`. Not worth it in v1.
- **Writing floats:** `SetValue(float)` uses float-shortest digits (`0.1f` becomes `0.1`), never the widened double (`0.10000000149011612`). So `GetSingle` after `SetValue(f)` returns `f`, which a test proves on a sampled set.

### Spec and RFC

DTCG §8.7: "The value MUST be a JSON number value"; nothing on precision or formatting (F13). RFC 8259 §6: binary64 interoperability, no leading zeros, `e` or `E` with an optional sign, and no NaN or infinity (F12).

### Terrazzo

Terrazzo re-prints whole files through Momoa (F17), so its numbers come out through JavaScript's conversion (F9), the layout that option C copies. Terrazzo has no in-place edit to compare with.

### Recommendation

Option C, with `-0` written as `0` and the `GetSingle` rule above.

> Paste line: Decided that `SetValue` writes a number as the shortest digit string that round-trips to the same `double` (or `float`, for the `float` overload), in invariant culture, laid out like ECMAScript `Number::toString` (plain digits from 1e-6 up to 1e21, otherwise `1e+21`/`1e-7` with a lowercase `e`), with `-0` written as `0`, NaN and infinities refused, no text change when the value is unchanged, and identical output on every target framework; not the runtime's default `ToString()` or `Utf8JsonWriter`, because those differ between `net8.0`/`net10.0` and the `netstandard2.0` asset (`G15` or `G17` on .NET Framework) and write `1E+15`-style text, while the output must be valid JSON, stable across consumers and target frameworks, and look like what JavaScript DTCG tools write. `GetSingle` returns the nearest `float` and fails only when the value is outside `float`'s finite range.

### Tests that prove it

All run on `net8.0`, `net10.0`, `net48` and the forced `netstandard2.0` package asset (F20), and pass with `CultureInfo.CurrentCulture` set to `de-DE` and to `fr-FR` as well as the invariant culture. (The culture is set per test and restored, so the tests stay pure.)

- **Unedited lexemes survive:** a fixture holding `1.0`, `1.50`, `1e2`, `1E2`, `1e+2`, `1E-7`, `-0`, `-0.0`, `0`, `0.1`, `0.30000000000000004`, `100000000000000000000000`, `1.7976931348623157e308`, `5e-324` and `123456789012345678901234567890` round-trips byte-exactly. A table asserts the `GetDouble` bit pattern for each lexeme on every target. This is read parity: the `netstandard2.0` parse path is **unverified** until it runs on `net48`.
- **Out-of-range lexeme:** `1e400` keeps its text and gives a number-out-of-range `TokenError` (a new kind for T01.2.4). How `Utf8JsonReader.TryGetDouble` reports overflow is **unverified**; this test pins it.
- **Exact `SetValue(double)` text:**

  | Value | Text |
  | --- | --- |
  | `140` | `140` |
  | `140.0` | `140` |
  | `0.1` | `0.1` |
  | `1.5` | `1.5` |
  | `-2.5` | `-2.5` |
  | `1.0/3` | `0.3333333333333333` |
  | `0.1 + 0.2` | `0.30000000000000004` |
  | `1e20` | `100000000000000000000` |
  | `1e21` | `1e+21` |
  | `1.5e300` | `1.5e+300` |
  | `0.000001` | `0.000001` |
  | `1e-7` | `1e-7` |
  | `1.234e-7` | `1.234e-7` |
  | `-0.0` | `0` (or `-0`, per the owner) |
  | `double.MaxValue` | `1.7976931348623157e+308` |
  | `double.Epsilon` | `5e-324` |

- **Refused values:** `double.NaN`, `double.PositiveInfinity` and `double.NegativeInfinity` are refused, and the document bytes are unchanged.
- **`SetValue(float)` text:** `0.1f` gives `0.1`; `16.6f` gives `16.6`; `float.MaxValue` gives `3.4028235e+38`; `float.Epsilon` gives `1e-45`.
- **`SetValue(int)` text:** `int.MinValue` gives `-2147483648`.
- **No-op and minimal edits:** `"1.50"` plus `SetValue(1.5)` leaves the file bytes unchanged; `"1e2"` plus `SetValue(100)` leaves them unchanged; `"1.50"` plus `SetValue(1.25)` changes only that span, to `1.25` (a before/after pair in the D-02 identity-splice style).
- **Round-trip property** (deterministic, seeded, pure): for a fixed list of a few thousand doubles, including subnormals and powers of ten around 1e-6 and 1e21, parsing the written text returns the same bits (except under the `-0` rule). For a fixed list of floats, `GetSingle` after `SetValue(f)` returns `f`.
- **Target parity:** the expected-text table is one shared data source, and every target framework must produce identical strings. This test decides whether the `G15`/`G16`/`G17` fallback is enough on `net48`, or whether the digit generator must be ported.
- **`GetSingle`:** a `0.1` token reads as `0.1f`; `3.4028235e38` reads as `float.MaxValue`; `16777217` reads as `16777216f`; for `1e39`, `TryGetSingle` returns false.

---

## What depends on the owner or on the object-model design (F01.2, F01.3)

- **Owner:**
  - the Severity model (cross-cutting section; it goes beyond the design doc);
  - whether unknown `$type` values warn by default (D-06 option A or C);
  - whether an unknown `$` member such as `$foo` or `$schema` is a Violation (recommended) or an always-error (the current T02.2.1 text);
  - accepting the two F19 inputs as a documented exception to D-03;
  - `-0` written as `0` or as `-0` (D-08);
  - whether the `Errors` event fires when only warnings change;
  - whether a document-level `Strict` error blocks resolution (recommended: no).
- **F01.2 object model:**
  - node spans are absolute byte offsets into a retained buffer that is **never mutated in place** (copy-on-write edits), or `RawTokenValue` must copy (D-04);
  - comment spans and trivia gaps are recorded for Phase 03 (D-02);
  - each object node keeps every duplicate member, with a link to the effective one (D-07);
  - the document records the BOM prefix (D-07);
  - `TokenErrorKind` gains duplicate-member, unknown-type (Violation), number-out-of-range, missing-root-value, invalid-UTF-8 and unsupported-encoding kinds, each with its class (Error, Violation or Advisory);
  - `TokenError` line and column: 1-based, with bytes or characters to be decided, converted from the reader's 0-based byte positions (F18).
- **F01.3 public API:**
  - the `RawTokenValue` members, and where `ToJsonElement()` lives (D-04);
  - the `Strict` flag on load options (D-06);
  - whether `SetValue` with NaN throws or returns a refused-edit result (D-08);
  - the `GetSingle` out-of-range row in the T01.3.2 table (D-08).
- **T01.4.3 and T01.4.5:** the `net48` host resolves the package's `lib/net462` build (F20). Reader and number tests should also run against the forced `netstandard2.0` package asset, the build Unity loads. Confirm that `ValueIsEscaped` and the other reader members exist in the pinned package version.
- **Still unverified, to be pinned by the first Phase 02 and 03 tests:** how `TryGetDouble` reports overflow; whether `netstandard2.0` number parsing and formatting are correct on .NET Framework and Mono; whether Terrazzo strips a BOM.

## Sources

- DTCG Format Module 2025.10: <https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/> (§4, §4.2, §5.1, §5.1.1, §5.2.2, §5.2.3, §6.1, §7.2, §8, §8.7, Appendix B.1)
- RFC 8259: <https://www.rfc-editor.org/rfc/rfc8259> (§4, §6, §8.1, §9)
- Utf8JsonReader spike (Phase 02 session): [utf8jsonreader-spike.md](utf8jsonreader-spike.md)
- Utf8JsonReader API: <https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader?view=netstandard-2.0>
- Use Utf8JsonReader: <https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/use-utf8jsonreader>
- JsonCommentHandling: <https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsoncommenthandling>
- JsonDocumentOptions.CommentHandling: <https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsondocumentoptions.commenthandling>; source: <https://source.dot.net/System.Text.Json/System/Text/Json/Document/JsonDocumentOptions.cs.html>
- JsonSerializerOptions.AllowDuplicateProperties: <https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonserializeroptions.allowduplicateproperties>
- JsonElement.GetProperty: <https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonelement.getproperty>
- Utf8JsonWriter double formatting (source): <https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System/Text/Json/Writer/Utf8JsonWriter.WriteValues.Double.cs>
- Standard numeric format strings: <https://learn.microsoft.com/en-us/dotnet/standard/base-types/standard-numeric-format-strings>
- Double.ToString (.NET Framework 4.8): <https://learn.microsoft.com/en-us/dotnet/api/system.double.tostring?view=netframework-4.8>
- MDN Number.prototype.toString: <https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Number/toString>
- Terrazzo (MIT), commit `f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2`: `packages/parser/src/lib/momoa.ts`, `packages/parser/src/parse/load.ts`, `packages/parser/src/parse/token.ts`, `packages/json-schema-tools/src/momoa.ts` (<https://github.com/terrazzoapp/terrazzo>)
- Momoa: <https://github.com/humanwhocodes/momoa> (`js/README.md`, `js/src/tokens.js`, `js/src/evaluate.js`)
