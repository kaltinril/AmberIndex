# Phase 02: Read and resolve

> **Status**: In Progress (F02.1 to F02.5 done)

**Goal:** A consumer loads one or more DTCG token files from a `Stream` or string into a `TokenSet` and reads resolved `number` values by dot path, while every other type (official types not yet resolved, non-standard types such as `boolean`/`string`, vendor types) parses, keeps its raw value and stays readable through the raw lookup, with every problem reported as a `TokenError` and nothing in the file lost.

**Design doc:** Requirements 1, 2, 4, 7 (layers, read side only); DTCG spec coverage (whole table); "Lenient by default"; "Errors never throw during a reload" (load side); Design, core types `TokenDocument`, `TokenSet`, `TokenError`; Testing, Resolution. Owner overrides (see `project_decisions.md`): Requirement 8's `boolean`/`string` game types are not resolved (official DTCG types only; they move to Phase 18), so `GetBoolean`/`GetString` are not built here; layers merge as the DTCG Resolver Module defines (D-05).

**Depends on:** Phase 01 decision records D-01 to D-08 (D-05 already gives the layer merge rule), F01.2 (object model), F01.3 (public API draft) and F01.9 (scaffold). The owner has answered every design input Phase 02 needs (`project_decisions.md`); Phase 02 does not wait on D-11 or on the rest of Phase 01.

**Can run in parallel with:** Phase 16 (CI and release pipeline). Phase 03 F03.1 (byte-identical save) waits for the reader tree (F02.1, F02.2), D-07 and unknown-type handling (F02.3), as Phase 03 states.

## Scope

- Parse a whole DTCG file into the document model, keeping the original bytes and the span of every key, value and member.
- Determine every token's type (explicit, alias target, inherited from the nearest group); never guess.
- Resolve `{a.b}` aliases and chains, `$ref` JSON Pointers, `$extends` and `$root`, inside one file and across override layers, merging layers as the DTCG Resolver Module 2025.10 defines (§6.2 later wins; §6.3 aliases resolve after the merge).
- Resolve `number`; keep every other type, official or not, as raw JSON that parses, is listed and is readable through the raw lookup; expose `$description`, `$deprecated` and `$extensions` without interpreting them.
- Report every problem as a `TokenError` (path, kind, message, location); the lenient default plus the `Strict` option.
- Dot-path queries (`GetSingle`, `TryGetSingle`, `GetDouble`, `GetInt32`, their `TryGet` forms, raw lookup) and a token listing for pickers.

### Out of scope

- Saving or editing (Phase 03).
- Handles, change events, `Reload`, `ApplyPendingChanges` and the file watcher (Phase 07). This phase builds `TokenSet` with a static layer stack; Phase 07 makes it live.
- Resolving `dimension`, `duration`, `color` and the other official types beyond raw JSON (Phase 10).
- Resolving the non-standard `boolean` and `string` types, and `GetBoolean`/`GetString` (Phase 18, Future).
- Reading DTCG Resolver Module documents (sets, modifiers, `resolutionOrder`; non-goal in v1; Phase 17). This phase follows that module's merge rules for layers, but not its file format.
- Math expressions (not in the spec; design doc says No).
- Hardening against hostile input beyond the basic depth and cycle checks this phase needs (Phase 13).

## Features

### F02.1 Load entry points and malformed JSON

Load from `Stream`, `string` and UTF-8 bytes, keep the original bytes exactly, and turn malformed JSON into a `TokenError` instead of an exception (design: Requirement 1; "Errors never throw").

- [x] T02.1.1 Write the failing tests (resolution, error kinds): loading a valid minimal file from a `Stream`, a `string` and a byte array yields the same model; truncated JSON and a bare value at the root each yield exactly one `MalformedJson` error, and invalid UTF-8 exactly one `InvalidUtf8` error (object model section 5), each with a line and column, and `Load` does not throw. **Accept:** red against the scaffold.
- [x] T02.1.2 Implement `TokenDocument.Load(Stream)`, `Load(string)` and a UTF-8 bytes overload; read the stream fully without seeking (web streams and `TitleContainer` streams are not seekable). **Accept:** tests green; a non-seekable test stream loads.
- [x] T02.1.3 Handle the UTF-8 BOM and the comments and trailing-comma policy decided in D-03 (accepted and kept byte for byte in both modes; reported only under `Strict`, as a `StrictJsonViolation` error (the StrictOnly class, D-06); lenient mode reports nothing for them, since D-03 accepts them and the spec's own examples contain them). The BOM is kept and never added (D-07). **Accept:** tests for BOM, `//` comment, `/* */` comment and trailing comma, each in lenient and `Strict` modes, asserting path, kind and severity and that the bytes round-trip in both modes.
- [x] T02.1.4 XML doc comments on the load overloads; `CHANGELOG.md` `[Unreleased]` entry. **Accept:** no public member without docs (enforced by the build).

### F02.2 Document tree, names and members

Build groups and tokens with their spans; validate names; keep unknown members (design: DTCG spec coverage, groups, nesting, `$description`, `$deprecated`, `$extensions`; spec 5.1, 5.2, 6.1, 6.3).

- [x] T02.2.1 Write the failing tests (resolution, error kinds): nested groups produce the expected paths; `$description`, `$deprecated` (boolean and string forms) and `$extensions` are exposed; an unknown `$`-prefixed property (`$foo`) is a property, never a name (spec 5.1.1, 6.1): it is kept and exposed as raw and reports `UnknownProperty`, a warning by default and an error under `Strict` (D-06, conformance matrix); `$schema` at the document root is accepted silently in both modes; a non-`$` scalar member inside a token (`bar`) is kept as raw per T02.2.5; an object member inside a token is a value-and-children error (spec 5.2, 6.1); a token or group name containing `{`, `}` or `.` is an invalid-name error; an object with both `$value` and child tokens is an error (spec 6.1); names differing only by case both load (spec 5.1). **Accept:** red.
- [x] T02.2.2 Implement the single-pass `Utf8JsonReader` builder (D-02) producing nodes with key, value and member spans. **Accept:** tests green; a span-check helper confirms every recorded span slices the original bytes to exactly the key or value text.
- [x] T02.2.3 Implement the duplicate-key policy from D-07: every duplicate member is kept byte for byte and round-trips, the last occurrence is the effective one, and each duplicate reports `DuplicateKey` as a warning (an error under `Strict`). **Accept:** tests assert the effective value, the round trip, and path, kind and severity in both modes. (Refusing edits to a duplicated path is Phase 03's test.)
- [x] T02.2.4 Implement `$deprecated` cascading from groups to children for exposure (spec 6.3), without interpreting it further. **Accept:** test where a group is deprecated and a child overrides with `false`.
- [x] T02.2.5 Write the failing tests (error kinds), then implement D-03's note-member rule: a plain member used as a comment (`"comment": "tuned for the boss fight"`) inside a group, and a non-`$` string member inside a token, are kept as raw members, round-trip, and each yields a warning-level `TokenError` (invalid member) whose message names `$description` (spec 5.2.1) or `$extensions` (spec 5.2.3) as the fix; under `Strict` the same input is an error. **Accept:** tests assert path, kind and severity in both modes (the severity field is an owner decision recorded in `project_decisions.md`).

### F02.3 Type determination

Every token's type comes from an explicit `$type`, else the alias target's type, else the nearest group's `$type`; otherwise it is an error, never a guess (design: "`$type` inherited from the nearest group ... never guessed"; spec 5.2.2, 6.7.3, 8).

- [x] T02.3.1 Write the failing tests (resolution): explicit type; inherited from parent and grandparent group; nearer group overrides farther; alias target's type used when no explicit type (spec 5.2.2 order, decided in F01.1 against the conflicting 6.7.3 list); no type anywhere is a missing-type error whose path is the token's path; a number-looking value with no type is still an error. **Accept:** red.
- [x] T02.3.2 Implement type determination as a pass over the tree after aliases are linked. **Accept:** tests green.
- [x] T02.3.3 Implement lenient handling of unknown and non-standard types (including Terrazzo's `boolean` and `string`, which are not DTCG types): read, kept as raw JSON, listed and exposed with their type string; under `Strict`, the D-06 set is rejected. **Accept:** tests for a Terrazzo-style `boolean`, a `string`, and an invented `"$type": "vendor.thing"`, in both modes; none is resolved to a typed value.

### F02.4 Curly-brace aliases and chains

`{a.b}` resolves to the target token's `$value`, chains are followed, circular and missing targets are errors (design: "`{a.b}` aliases and alias chains"; spec 7.1.1, 7.2).

- [x] T02.4.1 Write the failing tests (resolution, error kinds): a direct alias; a three-step chain; an alias to a `$root` token (`{color.accent.$root}`); a missing target (missing-alias error at the referring path); a two-node and a self cycle (a circular-alias error at every token of the cycle, the shared message naming the cycle, up to its first ten tokens); an alias to a group (error, spec 6.2); an alias whose target has a different explicit type (type mismatch). **Accept:** red.
- [x] T02.4.2 Implement alias linking and resolution with cycle detection that reports, not recurses forever. **Accept:** tests green; a 10,000-step chain resolves without stack overflow.
- [x] T02.4.3 Record aliases that appear inside composite and raw values (for example a `shadow`'s `color: "{brand.red}"`) as references without resolving the raw value, so Phase 03 can rewrite them on rename and Phase 04 can show "used by". **Accept:** test that the reference list for a raw `shadow` token contains the alias path and its span.

### F02.5 `$ref` JSON Pointer

RFC 6901 pointers in `$ref` objects resolve inside the same document, including into sub-properties (design: "`$ref` JSON Pointer"; spec 7.1.2, 7.3, 7.4).

- [x] T02.5.1 Write the failing tests (resolution, error kinds): `{"$ref": "#/a/b/$value"}` to a whole token value; a pointer into a sub-property (`#/colors/blue/$value/components/0`) that yields a number; `~0` and `~1` escapes; a pointer to a missing location (missing-pointer-target error); a pointer cycle; a pointer that is not same-document (`other.json#/a`) handled per the F01.1 decision. **Accept:** red.
- [x] T02.5.2 Implement pointer parsing and evaluation over the document tree. **Accept:** tests green.
- [x] T02.5.3 Unify cycle detection across `{}` aliases and `$ref` (a cycle that mixes both is caught). **Accept:** mixed-cycle test green.

### F02.6 `$extends` and `$root`

Group extension with deep-merge semantics, and `$root` base tokens (design: "`$extends`, `$root`"; spec 6.2, 6.4, 6.7).

- [ ] T02.6.1 Write the failing tests (resolution, error kinds): a group extending another inherits its tokens; a local token at the same path replaces the inherited one entirely; new local paths are added; nested groups deep-merge; `$extends` pointing at a token is an error; a circular `$extends` chain is an error (spec 6.4.4); `$root` resolves with the `$root` segment in its path; the resolution order local, `$root`, inherited, nested (spec 6.7.1). **Accept:** red.
- [ ] T02.6.2 Implement `$extends` as a merged view over the source tree that keeps each token's origin (which file span defines it), since Phase 03 edits must land on the defining text. **Accept:** tests green; each inherited token reports the span of the defining token.
- [ ] T02.6.3 Decide and test how an alias in an extending group to a path that only exists by inheritance resolves. **Accept:** decision recorded in this phase's Decisions; test pins it.

### F02.7 Value resolution and type validation

`number` resolves to a typed value; every other type, official or not, stays raw JSON; a `number` token whose value has the wrong JSON shape is an error (design: DTCG spec coverage, `number` resolved; spec 8 "should show errors when a value does not match its type").

- [ ] T02.7.1 Write the failing tests (resolution, error kinds): `number` values including `0`, `-0`, `1e3`, `1.50`, `1e-7`, very large values; a `number` token with a string value is a type-mismatch error; a `dimension`, `color` and `shadow` token, a non-standard `boolean` token (`true`) and `string` token (escapes, non-ASCII), and a vendor-typed token are each exposed as raw JSON whose text equals the source bytes. **Accept:** red.
- [ ] T02.7.2 Implement typed resolution and the raw representation chosen in D-04. **Accept:** tests green.
- [ ] T02.7.3 Under `Strict` only, check official-type values that are cheap to check (owner decision, question 26): the JSON kind each official type requires (for example a `dimension` value that is not an object, a `duration` missing `unit`), and enumerated keywords (the `fontWeight` names, compared case-sensitively per spec 8.4). Full value validation stays in Phase 10. Lenient mode reports nothing for these. **Accept:** one failing-first test per checked rule in `Strict`, asserting path, kind and severity, and the same input loads with no error-severity entry in lenient mode; the kind used matches the object model appendix.

### F02.8 `TokenSet` layers and queries

An ordered stack of documents with path overrides, cross-layer aliases, dot-path accessors and a token listing (design: Requirements 2, 4, 7; API sketch). Layers merge exactly as the DTCG Resolver Module 2025.10 defines (D-05): in order, the most recent occurrence wins (§6.2), the merged result behaves as one source, and aliases resolve only after the merge (§6.3).

- [ ] T02.8.1 Write the failing tests (resolution): base plus override layer, later wins by path (Resolver Module §6.2); an alias in the base resolves through the override, because aliases resolve after the merge (§6.3); an override that adds a new path is part of the merged set; `GetSingle("Enemy.Speed")`; `TryGetSingle` false for missing and for wrong type; `GetInt32` on `1.5` and on `1e12` per the T01.3.2 table; `GetDouble`; raw lookup for a `color` and for a non-standard `boolean`. The cases the Resolver Module leaves open, as the owner decided (question 14): a later layer replaces the whole token, so an override may change `$type` and members it does not set are not inherited from the earlier layer; group-level `$type`, `$description` and `$deprecated` are later-wins per property; `$extends` applies after the merge (question 25), so an extending group in one layer sees tokens added by a later layer. **Accept:** red.
- [ ] T02.8.2 Implement `TokenSet.AddLayer`, the merged resolve and the immutable resolved snapshot from T01.2.5. **Accept:** tests green.
- [ ] T02.8.3 Implement the accessors with allocation-free path lookup (no string splitting per call). **Accept:** an allocation test (`GC.GetAllocatedBytesForCurrentThread`) shows `GetSingle` on a hit allocates zero bytes on `net10.0`; that API does not exist on `net48`, so the test is guarded by target framework there and the skip is visible in the test output (the lookup itself stays allocation-free on every target).
- [ ] T02.8.4 Implement a token listing for pickers: path, resolved type, description, deprecated flag, defining layer, error state; filterable by type. The listing also lists groups (path, `$description`, `$deprecated`, `$extensions`), because the editor browses through it and `TokenDocument` has no public tree (decided for the editor's browsing, see phase-04 Open questions). **Accept:** test lists a fixture's tokens in document order with correct metadata (AnimationEditor requirement "list tokens for a picker").
- [ ] T02.8.5 XML docs; README "Usage" section stays a placeholder until Phase 15, but `CHANGELOG.md` records the API. **Accept:** docs build clean.

### F02.9 Error reporting

All problems are collected, not first-fail; each error has a stable kind, the token path, the layer, and a line and column (design: `TokenError`; "an `Errors` event and list report what's wrong").

- [ ] T02.9.1 Write the failing tests (error kinds): a file with five independent problems reports all five, each with the correct path, kind, line and column (1-based, counted in UTF-16 code units, owner decision question 27; one problem sits after non-ASCII text on its line so a byte count would differ); an error in one token does not prevent other tokens from resolving; a token depending on a broken token reports a dependent error, not silence. **Accept:** red.
- [ ] T02.9.2 Implement error collection on `TokenDocument` and `TokenSet.Errors`, with messages that name the path and the cause without dumping file contents. Complete the `TokenError` and `TokenDocument` members F02.1 left out because no earlier task needed them (public API draft 1.6): `TokenError.Document`, `LayerIndex`, value equality (`IEquatable<TokenError>`) and `ToString()`, and `TokenDocument.Options`; `SourcePath` waits for Phase 07's watcher. **Accept:** tests green; every `TokenErrorKind` value from T01.2.4 has at least one test asserting it by path and kind; each added member has a test.

### F02.10 Spec conformance suite

The conformance matrix from F01.1 becomes tests (design: Testing, Resolution; "Thorough tests").

- [ ] T02.10.1 Add one test (or fixture) per matrix row owned by this phase, named after the spec section (for example `Spec_6_4_4_CircularExtendsIsReported`). **Accept:** every matrix row owned by Phase 02 links to a test name.
- [ ] T02.10.2 Vendor the conformance fixtures found in T01.1.3 (licence permitting, with attribution) and run them. **Accept:** all pass, or each failure is a recorded deliberate deviation.

### F02.11 Platform coverage

- [ ] T02.11.1 Run the whole Phase 02 suite on the `net48` `netstandard2.0` host. **Accept:** green with identical results.
- [ ] T02.11.2 Extend the AOT smoke project to load layered fixtures and read values. **Accept:** AOT publish has zero trim or AOT warnings; the published binary prints the expected values.

## Done when

- Every DTCG spec coverage row the design doc marks Yes, Resolved or Read and exposed is implemented and tested; raw types round-trip as raw text.
- Every `TokenErrorKind` has a test asserting path and kind; loading never throws for bad content.
- Tokens of every unresolved type (official, non-standard, vendor) parse, keep their raw value and are readable through the raw lookup.
- Full `dotnet test` green on `net10.0` and the `net48` `netstandard2.0` host; AOT smoke green.
- `CHANGELOG.md` `[Unreleased]`, XML docs and `project_facts.md` (spec answers that were not obvious) updated.

## Decisions

- Dropped T02.10.3 (parity with the AnimationEditor's current parser): Victor owns the AnimationEditor's adoption and said the switch is not needed from us; if he shares its token files they join the round-trip corpus (T01.6.2) instead.
- F02.1 load behavior, decided by recommendation where the plan and appendices were silent:
  - A fatal problem (`MalformedJson`, `MissingRootValue`, `InvalidUtf8`, `UnsupportedEncoding`, `NestingTooDeep`) is the only entry in `Errors`; `Strict` findings collected before it are dropped, because positions after a fatal problem are unreliable.
  - Line and column are 1-based UTF-16 code units (question 27); line 0, column 0 means "no position" (used by `MissingRootValue`). Lines break at LF, CR and CRLF; a UTF-8 BOM does not count as a column.
  - A `//` comment containing U+2028 or U+2029 (a reader limitation, D-03 caveat) is reported at the comment's start, where the reader reports it.
  - `Load(string)` with an unpaired surrogate reports `InvalidUtf8`; its kept bytes carry U+FFFD in that place, since no exact UTF-8 form exists.
  - A fatal problem has a null `Path`, since the document has no tree; F02.2 gives every other finding a path (below).
  - The nesting limit is 64, internal, with no public option yet (Phase 13 owns limits).
- F02.2 document tree, decided by recommendation where the plan and appendices were silent:
  - An escaped unpaired surrogate (a name or string written `"\ud800"`) is valid UTF-8 and valid JSON grammar, but `Utf8JsonReader.GetString()` throws on it. It is reported as `InvalidUtf8` (Error; the kind's definition is extended to cover it) at the string's position with the enclosing token or group path, and the load continues. Checked in every member name (names are unescaped in every object, for duplicate detection, and a name holding one is compared with its escapes decoded and the lone surrogate kept, so `"\ud800"` and `"\uD800"` are duplicates and neither equals a name spelled `"\\ud800"`) and in the strings the tree unescapes: `$type`, `$description`, `$deprecated`, `$ref`, and a whole `$value` string, because alias detection reads every whole `$value` string unescaped. Strings inside composite values are left to the value parsers, which already report them. A name that cannot be unescaped is kept as its escaped text, and the object under it is not addressable.
  - Paths: a finding about a member (duplicate, name, note, unknown property, wrong property kind, child of a token) carries the path of the object holding it; a finding about an object itself (`IncompleteToken`, a `$root` that is not a token) carries that object's path. A `StrictJsonViolation` (a comment or trailing comma) carries the path of the innermost token or group around it, and `null` only before or after the root object; it still blocks no token from resolving. The document's root group has the empty path `""`; `null` stays for document-level problems only.
  - Raw content (decided in the F02.2 QA review, applied uniformly): an object no path reaches (a name with `{`, `}` or `.`, the empty name, a name with an escaped unpaired surrogate, a superseded duplicate, a child of a token or reference token, a `$root` that is not a token, a `$root` inside a token) is raw content of its parent. Its structural findings (`InvalidPropertyValue`, `InvalidMember`, `UnknownProperty`, `IncompleteToken`, `ValueAndChildren`, names, nested objects) are dropped, because each would carry a path that does not exist or that belongs to another token; its lexical findings (`DuplicateKey`, D-07; `InvalidUtf8` for an escaped surrogate; `StrictJsonViolation`) are kept with the path of the nearest addressable ancestor. The finding that explains why the object is unreachable stays on the parent (`InvalidName`, `EmptyName`, `InvalidUtf8` for the name, `DuplicateKey`, `ValueAndChildren`), except `InvalidRootToken` for a `$root` object that is not a token, which keeps the path `<group>.$root`, the spelling an alias to it would use (spec 6.2), which cannot collide with a real token. So every path a finding carries reaches its token or group, except that one. Each object records the range of findings made while it was open; making it raw records that range, and when the errors are built only the outermost recorded range applies to each finding (object ranges nest like the objects), so each finding is looked at once, however deep raw content nests in raw content, and the work stays linear on hostile input (a file repeating `$root` 40,000 times in one token took 46 to 100 s before).
  - Positions: member findings sit at the key's opening quote; findings about a value (`InvalidPropertyValue`, `InvalidUtf8` in a value) at the value's first byte; `DuplicateKey` at the later occurrence, its message naming the earlier one's line and column; findings about an object at the key that holds it.
  - Conformance matrix A07 placement: outside `$value` and `$extensions`, an object with no `$value` and a string `$ref` is a reference token whatever its siblings (A07 (1), Example 32), recorded and not resolved. With a non-string `$ref` it is a group whose `$ref` is an unknown property (the analogue of A07 (2)). `$ref` beside `$value` keeps its role for F02.5 to report as `RefAndValue`; `$ref` on the document root is an unknown property.
  - `DuplicateKey` applies in every object, including those inside `$value`, `$extensions` and unknown properties (D-07: "in one object").
  - One `ValueAndChildren` per child of a token or reference token. A `$root` token with children reports `InvalidRootToken` for each child instead; a `$root` whose value is not an object, or is an object without `$value`, reports `InvalidRootToken` and is not addressable. `$value` on the document root reports `InvalidRootToken` and the root stays a group. `$root` inside a token is an unknown property and its content is raw (see Raw content above). A member name that begins with `$` once unescaped is a property, never a token or group name, even when it holds an escaped unpaired surrogate (`"$\ud800"`, spec 5.1.1).
  - `IncompleteToken` follows the object model's kind table (`$type`, or note members named `value` or `type`, in a group with no tokens or groups), never for the document root, a `$root`, or a group with `$extends`, whose tokens are inherited.
  - `InvalidPropertyValue` is added now (the next kind in the object model's order) for a `$description` that is not a string, a `$deprecated` that is not `true`, `false` or a string, and an `$extensions` that is not an object (matrix rows 5.2.1-6 and 5.2.4-1 belong to F02.2); a non-string `$type` and a malformed `$extends` are F02.3's and F02.6's.
  - `CaseOnlyNameCollision` compares token and group names (members whose value is an object) with `StringComparer.OrdinalIgnoreCase`, reported at the later name.
  - `GetExtraMembers` returns the last occurrence of each name, includes the root's `$schema` as an unknown property, and throws `KeyNotFoundException` for a path that is missing or not addressable (as `Get*` does).
- F02.3 type determination, decided by recommendation where the plan and appendices were silent:
  - Type determination and alias resolution findings (`MissingType`, `UnknownType` and F02.4's reference kinds) are not in `TokenDocument.Errors`, which holds what loading one file finds. This settles the public API draft's "T02.9.2 (this document alone)" for `TokenDocument.Errors`: load and read problems of that document alone, never its resolution, which a single-file tool reads from a `TokenSet` of one layer (F02.8). The reason: types and aliases resolve only after the layer merge (D-05; Resolver §6.3), so a layer alone may use an alias target or a group `$type` another layer supplies. They come from the internal resolver (`src/AmberIndex/Resolving/`) and reach consumers through `TokenSet.Errors` (F02.8). A `$type` that is not a string is a load finding (`InvalidPropertyValue`, like the other properties).
  - The nearest `$type` decides even when it is not a string: on the token itself, that token has no type and is reported once, as `InvalidPropertyValue`; on a group, each token it would type is `MissingType`, naming the group. A `$type` that is present but not a string still counts as set, so an alias token with one does not take its target's type (spec 5.2.2 takes the target's type only "if the $type property is not set").
  - `UnknownType` (matrix A29, per token) is reported for each token whose own or inherited `$type` names a type spec 8 and 9 do not define, at that `$type`'s value; not for an alias that takes such a type from its target, because the cause is reported once, at the target (as Phase 10's typed-value rule does). It is a Violation: it never makes a token broken, in either mode, since `Strict` changes severity only.
  - `MissingType` sits at the token's key (a finding about the object). Messages name paths and never quote a `$type` string (`TokenError.Message`).
  - Until F02.5, a `$ref` token's type is its own `$type`, else the group's; F02.5 inserts the pointer target's type before the group step (A05). Until F02.6, a group's `$extends` supplies no type; F02.6 extends `TypeDetermination.DeclaringNode` and the group step.
- F02.5 `$ref` pointers, decided by recommendation where the plan and appendices were silent:
  - Pointers and curly-brace aliases resolve in one iterative depth-first walk with an explicit stack (T02.5.3): a token waits on the token its reference names, then a pointer into a value walks its remaining segments inside that token's value. A token met again while on the stack closes a cycle, reported as `CircularAlias` at every token in it (one graph, matrix A26), with the shared message "The reference chain ...". No recursion depends on the input.
  - A pointer to a whole token (`#/a`, `#/a/$value`, including a `$ref` token's own `#/r/$value`) is a whole-value reference: the token takes the target's type before its group's (A05), and an own `$type` that differs is `TypeMismatch`. A pointer into a value (`#/c/$value/components/0`) supplies no type (object model section 8), so the token types itself; Phase 02 checks no value shape there (F02.7, Phase 10).
  - Walking inside a value: an object member is its last occurrence (D-07); an array index is `0` or digits with no leading zero, and `-` names nothing (RFC 6901). On the way the walk follows a `{"$ref"}` object anywhere (spec 7.3, A07 (2)) and a curly-brace alias where the holding composite's parser lists one (A18); a curly string anywhere else is a value.
  - What a pointer names, by object model section 3: a group, metadata, a note member, or data inside a token (the walk met a token before its last segment) is `PointerTargetNotToken`; a missing name, `$value` under a group, or a missing member or index inside a value is `MissingPointerTarget`. Pointer findings sit at the `$ref` string, and a malformed pointer (`InvalidPointer`) names no target, so its token is typed like a literal, like a malformed alias; an external, missing or non-token target leaves it untyped.
  - `$ref` beside `$value` (`RefAndValue`) is a load finding at the `$ref` key, like `ValueAndChildren`, and the token has no value.
  - References (T02.4.3) now include pointers: a `$ref` token's and a `{"$ref"}` value's pointer string, and the `$ref` objects a composite's parser lists, each recorded under the path of the token it names.
  - Phase 03's number edits type a `$ref` token by these rules, so the interim refusal of an alias chain ending at a `$ref` token is gone, and a `{"$ref"}` value gets the same current-type check as an alias.
- F02.4 aliases, decided by recommendation where the plan and appendices were silent:
  - A token is broken (no value) when its own alias fails (`InvalidAliasSyntax`, `MissingAliasTarget`, `AliasToGroup`), it is in a cycle (`CircularAlias`), its own `$type` disagrees with its target's resolved type (`TypeMismatch`, compared by name for every type), it has no type (`MissingType`), or its own `$type` is not a string (the load's `InvalidPropertyValue`, nothing more). A token whose chain reaches a broken token is `DependsOnBrokenToken` (matrix A26, added here for chains; F02.9 tests it in general), naming the token with the error, or for a cycle the first token of the cycle the walk reached; a token already broken by its own error reports nothing more. A `ValueAndChildren` token is not treated as broken yet; F02.7 decides what has no resolved value.
  - Every alias finding sits at the referring token's `$value`; messages name the paths involved (the alias target included, and `{group.$root}` for a group with a root token, A15) but never quote a `$type` string. Every token of a cycle shares one message naming the cycle from the token the walk entered it at, up to its first ten tokens and then how many more, ending back at the first: each error's own path already names its token, so listing every path adds nothing and grew with the cycle (QA S2). Every token depending on one broken token shares one message too, naming the cause (QA S1). An untyped token in a cycle still takes the type of the token it aliases (spec 5.2.2), though it has no value.
  - No alias chain length limit: T02.4.2 requires a 10,000-step chain to resolve, the walk is linear and iterative whatever the length, and a limit needs an error kind the object model does not have. The default (recommended 1,024) and its kind stay with Phase 13 (T13.1.1, Open questions).
  - A malformed brace string (`{a..b}`, `InvalidAliasSyntax`) names no target, so its token is typed like one with a literal value, its own `$type` else the nearest group's, with no `MissingType` when there is none (spec 5.2.2 takes the target's type only "if the token's value is a reference"); the token still has no value. Phase 03's number edits use this typing (`TokenDocument.Edits.cs`): the type before an edit is the resolved type, and an alias that gives none refuses the edit with the kind of the error its chain stops at.
  - References (T02.4.3) are the curly-brace aliases of a `$value`: the whole value, or the sub-values the composite type parsers list (matrix A18 positions), with their spans. The parsers list references only in a composite value with no other problem, so an alias inside an otherwise invalid composite is not recorded; Phase 03's alias rewriting must allow for that or Phase 10 widens the listing. `$ref` objects are F02.5's.
- Chose to type an inherited token where it lands (conformance matrix A12, spec 6.7.3 and Example 22): its own `$type`, else its alias target's type, else the nearest group of the extending group after `$extends` resolution (which includes the target group's own `$type`, copied per 6.4.2, and the extending group's ancestors). A type that exists only on an ancestor of the target group is not in that context, so such a token is `MissingType`, never given the ancestor's type, because a type is never guessed. Tests pin both cases (F02.6).
- Chose to put override layers and dot-path queries in this phase, not with hot reload in Phase 07, because "resolve aliases across override layers" (Requirement 4) is resolution, and every consumer, including the FRB editor which needs only parse and resolve, reads through `TokenSet`.

## Open questions

- Answered in Phase 01, referenced here: `GetInt32` on a non-integral or out-of-range number and `GetSingle` precision loss (T01.3.2, D-08); a `$ref` to another file (T01.1.2). F02.5 and F02.8 pin those answers in tests.
- Answered by the owner and recorded in `project_decisions.md`: `TokenError` gets a severity (Error, Warning); D-05's open points (question 14) and `$extends` after the merge (question 25), pinned in F02.8; line and column are 1-based in UTF-16 code units (question 27), pinned in F02.9; `$ref` placement and targets follow conformance matrix A07 (question 24), pinned in F02.5.
