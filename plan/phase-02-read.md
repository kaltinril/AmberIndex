# Phase 02: Read and resolve

> **Status**: Planning

**Goal:** A consumer loads one or more DTCG token files from a `Stream` or string into a `TokenSet` and reads resolved `number` values by dot path, while every other type (official types not yet resolved, non-standard types such as `boolean`/`string`, vendor types) parses, keeps its raw value and stays readable through the raw lookup, with every problem reported as a `TokenError` and nothing in the file lost.

**Design doc:** Requirements 1, 2, 4, 7 (layers, read side only); DTCG spec coverage (whole table); "Lenient by default"; "Errors never throw during a reload" (load side); Design, core types `TokenDocument`, `TokenSet`, `TokenError`; Testing, Resolution. Owner overrides (see `project_decisions.md`): Requirement 8's `boolean`/`string` game types are not resolved (official DTCG types only; they move to Phase 18), so `GetBoolean`/`GetString` are not built here; layers merge as the DTCG Resolver Module defines (D-05).

**Depends on:** Phase 01 (object model, API draft, decision records D-01 to D-08, scaffold).

**Can run in parallel with:** Phase 16 (CI and release pipeline). Phase 03 F03.1 (byte-identical save) can start once F02.1 and F02.2 land, since it needs only the span map.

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

- [ ] T02.1.1 Write the failing tests (resolution, error kinds): loading a valid minimal file from a `Stream`, a `string` and a byte array yields the same model; truncated JSON, a bare value at the root, and invalid UTF-8 each yield exactly one `TokenError` of kind malformed JSON with a line and column, and `Load` does not throw. **Accept:** red against the scaffold.
- [ ] T02.1.2 Implement `TokenDocument.Load(Stream)`, `Load(string)` and a UTF-8 bytes overload; read the stream fully without seeking (web streams and `TitleContainer` streams are not seekable). **Accept:** tests green; a non-seekable test stream loads.
- [ ] T02.1.3 Handle the UTF-8 BOM and the comments and trailing-comma policy decided in D-03 (accepted and kept byte for byte by default, a malformed-JSON-style error under `Strict`). **Accept:** tests for BOM, `//` comment, `/* */` comment and trailing comma, each in lenient and `Strict` modes; lenient loads report no error.
- [ ] T02.1.4 XML doc comments on the load overloads; `CHANGELOG.md` `[Unreleased]` entry. **Accept:** no public member without docs (enforced by the build).

### F02.2 Document tree, names and members

Build groups and tokens with their spans; validate names; keep unknown members (design: DTCG spec coverage, groups, nesting, `$description`, `$deprecated`, `$extensions`; spec 5.1, 5.2, 6.1, 6.3).

- [ ] T02.2.1 Write the failing tests (resolution, error kinds): nested groups produce the expected paths; `$description`, `$deprecated` (boolean and string forms) and `$extensions` are exposed; an unknown member (`$foo`, `bar` inside a token) is kept and exposed as raw; a name starting with `$` (other than reserved ones), or containing `{`, `}` or `.`, is an invalid-name error; an object with both `$value` and child tokens is an error (spec 6.1); names differing only by case both load (spec 5.1). **Accept:** red.
- [ ] T02.2.2 Implement the single-pass `Utf8JsonReader` builder (D-02) producing nodes with key, value and member spans. **Accept:** tests green; a span-check helper confirms every recorded span slices the original bytes to exactly the key or value text.
- [ ] T02.2.3 Implement the duplicate-key policy from D-07. **Accept:** test asserts the decided behavior and the error or warning kind.
- [ ] T02.2.4 Implement `$deprecated` cascading from groups to children for exposure (spec 6.3), without interpreting it further. **Accept:** test where a group is deprecated and a child overrides with `false`.
- [ ] T02.2.5 Write the failing tests (error kinds), then implement D-03's note-member rule: a plain member used as a comment (`"comment": "tuned for the boss fight"`) inside a group, and a non-`$` string member inside a token, are kept as raw members, round-trip, and each yields a warning-level `TokenError` (invalid member) whose message names `$description` (spec 5.2.1) or `$extensions` (spec 5.2.3) as the fix; under `Strict` the same input is an error. **Accept:** tests assert path, kind and severity in both modes; the warning needs the `Severity` field from this phase's Open questions (beyond design doc; Victor to review).

### F02.3 Type determination

Every token's type comes from an explicit `$type`, else the alias target's type, else the nearest group's `$type`; otherwise it is an error, never a guess (design: "`$type` inherited from the nearest group ... never guessed"; spec 5.2.2, 6.7.3, 8).

- [ ] T02.3.1 Write the failing tests (resolution): explicit type; inherited from parent and grandparent group; nearer group overrides farther; alias target's type used when no explicit type (spec 5.2.2 order, decided in F01.1 against the conflicting 6.7.3 list); no type anywhere is a missing-type error whose path is the token's path; a number-looking value with no type is still an error. **Accept:** red.
- [ ] T02.3.2 Implement type determination as a pass over the tree after aliases are linked. **Accept:** tests green.
- [ ] T02.3.3 Implement lenient handling of unknown and non-standard types (including Terrazzo's `boolean` and `string`, which are not DTCG types): read, kept as raw JSON, listed and exposed with their type string; under `Strict`, the D-06 set is rejected. **Accept:** tests for a Terrazzo-style `boolean`, a `string`, and an invented `"$type": "vendor.thing"`, in both modes; none is resolved to a typed value.

### F02.4 Curly-brace aliases and chains

`{a.b}` resolves to the target token's `$value`, chains are followed, circular and missing targets are errors (design: "`{a.b}` aliases and alias chains"; spec 7.1.1, 7.2).

- [ ] T02.4.1 Write the failing tests (resolution, error kinds): a direct alias; a three-step chain; an alias to a `$root` token (`{color.accent.$root}`); a missing target (missing-alias error at the referring path); a two-node and a self cycle (circular-alias error naming every path in the cycle); an alias to a group (error, spec 6.2); an alias whose target has a different explicit type (type mismatch). **Accept:** red.
- [ ] T02.4.2 Implement alias linking and resolution with cycle detection that reports, not recurses forever. **Accept:** tests green; a 10,000-step chain resolves without stack overflow.
- [ ] T02.4.3 Record aliases that appear inside composite and raw values (for example a `shadow`'s `color: "{brand.red}"`) as references without resolving the raw value, so Phase 03 can rewrite them on rename and Phase 04 can show "used by". **Accept:** test that the reference list for a raw `shadow` token contains the alias path and its span.

### F02.5 `$ref` JSON Pointer

RFC 6901 pointers in `$ref` objects resolve inside the same document, including into sub-properties (design: "`$ref` JSON Pointer"; spec 7.1.2, 7.3, 7.4).

- [ ] T02.5.1 Write the failing tests (resolution, error kinds): `{"$ref": "#/a/b/$value"}` to a whole token value; a pointer into a sub-property (`#/colors/blue/$value/components/0`) that yields a number; `~0` and `~1` escapes; a pointer to a missing location (missing-pointer-target error); a pointer cycle; a pointer that is not same-document (`other.json#/a`) handled per the F01.1 decision. **Accept:** red.
- [ ] T02.5.2 Implement pointer parsing and evaluation over the document tree. **Accept:** tests green.
- [ ] T02.5.3 Unify cycle detection across `{}` aliases and `$ref` (a cycle that mixes both is caught). **Accept:** mixed-cycle test green.

### F02.6 `$extends` and `$root`

Group extension with deep-merge semantics, and `$root` base tokens (design: "`$extends`, `$root`"; spec 6.2, 6.4, 6.7).

- [ ] T02.6.1 Write the failing tests (resolution, error kinds): a group extending another inherits its tokens; a local token at the same path replaces the inherited one entirely; new local paths are added; nested groups deep-merge; `$extends` pointing at a token is an error; a circular `$extends` chain is an error (spec 6.4.4); `$root` resolves with the `$root` segment in its path; the resolution order local, `$root`, inherited, nested (spec 6.7.1). **Accept:** red.
- [ ] T02.6.2 Implement `$extends` as a merged view over the source tree that keeps each token's origin (which file span defines it), since Phase 03 edits must land on the defining text. **Accept:** tests green; each inherited token reports the span of the defining token.
- [ ] T02.6.3 Decide and test how an alias in an extending group to a path that only exists by inheritance resolves. **Accept:** decision recorded in this phase's Decisions; test pins it.

### F02.7 Value resolution and type validation

`number` resolves to a typed value; every other type, official or not, stays raw JSON; a `number` token whose value has the wrong JSON shape is an error (design: DTCG spec coverage, `number` resolved; spec 8 "should show errors when a value does not match its type").

- [ ] T02.7.1 Write the failing tests (resolution, error kinds): `number` values including `0`, `-0`, `1e3`, `1.50`, `1e-7`, very large values; a `number` token with a string value is a type-mismatch error; a `dimension`, `color` and `shadow` token, a non-standard `boolean` token (`true`) and `string` token (escapes, non-ASCII), and a vendor-typed token are each exposed as raw JSON whose text equals the source bytes. **Accept:** red.
- [ ] T02.7.2 Implement typed resolution and the raw representation chosen in D-04. **Accept:** tests green.
- [ ] T02.7.3 Decide whether raw-type values get a shape check (for example `dimension` missing `unit`) in v1, under `Strict` only, or never until Phase 10. **Accept:** decision recorded; tests pin it.

### F02.8 `TokenSet` layers and queries

An ordered stack of documents with path overrides, cross-layer aliases, dot-path accessors and a token listing (design: Requirements 2, 4, 7; API sketch). Layers merge exactly as the DTCG Resolver Module 2025.10 defines (D-05): in order, the most recent occurrence wins (§6.2), the merged result behaves as one source, and aliases resolve only after the merge (§6.3).

- [ ] T02.8.1 Write the failing tests (resolution): base plus override layer, later wins by path (Resolver Module §6.2); an alias in the base resolves through the override, because aliases resolve after the merge (§6.3); an override that adds a new path is part of the merged set; `GetSingle("Enemy.Speed")`; `TryGetSingle` false for missing and for wrong type; `GetInt32` on `1.5` and on `1e12` per the T01.3.2 table; `GetDouble`; raw lookup for a `color` and for a non-standard `boolean`. The spec-silent cases (an override changing `$type`, an override that sets only some members, group properties in several layers) get tests only once D-05's open points are answered. **Accept:** red.
- [ ] T02.8.2 Implement `TokenSet.AddLayer`, the merged resolve and the immutable resolved snapshot from T01.2.5. **Accept:** tests green.
- [ ] T02.8.3 Implement the accessors with allocation-free path lookup (no string splitting per call). **Accept:** an allocation test (`GC.GetAllocatedBytesForCurrentThread`) shows `GetSingle` on a hit allocates zero bytes.
- [ ] T02.8.4 Implement a token listing for pickers: path, resolved type, description, deprecated flag, defining layer, error state; filterable by type. **Accept:** test lists a fixture's tokens in document order with correct metadata (AnimationEditor requirement "list tokens for a picker").
- [ ] T02.8.5 XML docs; README "Usage" section stays a placeholder until Phase 15, but `CHANGELOG.md` records the API. **Accept:** docs build clean.

### F02.9 Error reporting

All problems are collected, not first-fail; each error has a stable kind, the token path, the layer, and a line and column (design: `TokenError`; "an `Errors` event and list report what's wrong").

- [ ] T02.9.1 Write the failing tests (error kinds): a file with five independent problems reports all five, each with the correct path, kind, line and column; an error in one token does not prevent other tokens from resolving; a token depending on a broken token reports a dependent error, not silence. **Accept:** red.
- [ ] T02.9.2 Implement error collection on `TokenDocument` and `TokenSet.Errors`, with messages that name the path and the cause without dumping file contents. **Accept:** tests green; every `TokenErrorKind` value from T01.2.4 has at least one test asserting it by path and kind.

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
- Full `dotnet test` green on `net8.0`, `net10.0` and the `net48` `netstandard2.0` host; AOT smoke green.
- `CHANGELOG.md` `[Unreleased]`, XML docs and `project_facts.md` (spec answers that were not obvious) updated.

## Decisions

- Dropped T02.10.3 (parity with the AnimationEditor's current parser): Victor owns the AnimationEditor's adoption and said the switch is not needed from us; if he shares its token files they join the round-trip corpus (T01.6.2) instead.
- Chose to put override layers and dot-path queries in this phase, not with hot reload in Phase 07, because "resolve aliases across override layers" (Requirement 4) is resolution, and every consumer, including the FRB editor which needs only parse and resolve, reads through `TokenSet`.

## Open questions

- [ ] What should `GetInt32` do with `1.5` or a value outside `Int32` range: throw, or report a conversion error and return false from `TryGetInt32`? Recommendation: `Get*` throws `InvalidOperationException`-style programmer error, `TryGet*` returns false; never truncate.
- [ ] Should `GetSingle` on a number that loses precision as `float` be silent? Recommendation: silent (it is the requested type), documented.
- [ ] A `$ref` to another file (`other.tokens.json#/a`) is not described by the spec. Report as an error, or resolve against other loaded layers? Recommendation: error in v1.
- [ ] Add `Severity` (Error, Warning) to `TokenError`? D-03 now needs it (a plain `"comment"` member is a warning by default, T02.2.5), and case-only name collisions (allowed by spec 5.1, "tools MAY warn") could use it too. The design doc's `TokenError` has no severity: beyond design doc; Victor to review. Recommendation: add it.
- [ ] D-05, where the Resolver Module is silent: may a later layer change a token's `$type`; does an override replace the whole token or only the members it sets; how do group-level properties combine across layers? (Listed in Phase 01 and the master plan; F02.8 pins the answers.)
