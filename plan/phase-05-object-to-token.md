# Phase 05: Object to token conversion

> **Status**: Done except owner items: the owner's review of the mapping rules appendix (T05.1.1)

**Goal:** A consumer turns any of their data objects (for example a `BossEnemyAnimation` instance) into a DTCG token document, either a new file or an update to an existing file that keeps its formatting, with no runtime reflection (source generators only), so it works under Native AOT and trimming.

**Design doc:** Not in the design doc; owner-requested. Beyond design doc; owner-approved, and Victor may review it through a GitHub issue (generator-only, so it does not contradict the doc). It builds on Writing token files (structural edits, "New entries copy the indentation ... of their neighbours") and on the Design section's planned "C# source generator", and must respect the platform requirement "no reflection serialization". Decisions D-09 (generator and attribute packaging) and D-10 (reflection policy) in Phase 01 govern it.

**Depends on:** Phase 03 (new documents F03.9, add tokens F03.5, value edits F03.2); Phase 01 decisions D-09 and D-10. Shares its mapping rules and attributes with Phase 06 (whichever starts first creates them; see F05.1).

**Can run in parallel with:** Phases 04, 06 (after F05.1 and F05.2 exist), 09, 10.

## Scope

- One set of mapping rules shared with Phase 06: CLR type to DTCG type, member name to token name, nesting to groups.
- Mapping attributes in the core package (no extra reference needed to annotate a class).
- A builder API in the core for producing a new document programmatically.
- A source generator that emits per-type writers, so the default path has no reflection.
- Updating an existing file from an object: changed values become value edits, new members become added tokens, nothing is deleted unless asked.
- Converters for types that do not map one-to-one (`TimeSpan`, enums, consumer types such as an XNA `Color`).

### Out of scope

- Reading tokens back into objects (Phase 06).
- Reflection-based conversion of any kind: never in the core; the optional `AmberIndex.Reflection` package (Phase 20) provides it for consumers that cannot run a generator, and this phase's generator stays the recommended path.
- Generating CSS or other platform code (design non-goal).
- Typed `dimension`/`duration`/`color` reading (Phase 10); this phase writes their DTCG shapes from converters without needing the reader.

## Features

### F05.1 Mapping rules specification

The rules both directions use, written once (shared with Phase 06).

- [x] T05.1.1 Write the mapping rules table in `plan/phase-05-appendix/mapping-rules.md`, using official DTCG types only: `float`/`double`/`decimal`/integer types to `number`; enums to `number` (the underlying value) by default; `bool` and `string` members have no official DTCG type, so they are a compile-time diagnostic unless a converter or `[TokenType]` maps them to an official type (for example a `string` font name to `fontFamily`), until Phase 18 adds the non-standard `boolean`/`string`; `TimeSpan` to `duration` (`{"value": n, "unit": "ms"}`); nested classes and structs to groups; `Dictionary<string, T>` to a group keyed by entry; nullable and null (omitted); collections (open question); cycles (error); maximum depth. **Accept:** reviewed by the owner; open choices listed in Open questions.
- [x] T05.1.2 Define naming: token name equals the member name by default (the AnimationEditor's paths such as `Enemy.Speed` are PascalCase), with an optional naming policy (camelCase, kebab-case, snake_case) set per context; names that would be invalid in DTCG (leading `$`, `{`, `}`, `.`) are a compile-time diagnostic in the generator. **Accept:** rules recorded; the same table is linked from Phase 06.
- Done by recommendation: `plan/phase-05-appendix/mapping-rules.md` (Phase 06 already links it). The owner's review of it stays open (Open questions).

### F05.2 Mapping attributes (core)

- [x] T05.2.1 Write the failing tests (mapping): attribute discovery through generated code honors `[TokenName("Spread")]`, `[TokenIgnore]`, `[TokenType("dimension")]`, `[TokenDescription("...")]`, `[TokenDeprecated("...")]`, `[TokenConverter(typeof(...))]`. **Accept:** red.
- [x] T05.2.2 Add the attributes to the core package in an `AmberIndex.Mapping` namespace (per D-09), with no runtime behavior of their own. **Accept:** core stays dependency-free and AOT-clean; XML docs on every attribute.

### F05.3 Document builder API

- [x] T05.3.1 Write the failing tests (round trip): `TokenDocumentBuilder` producing groups, tokens with `$type`/`$value`/`$description`, and aliases; output bytes match golden files; output loads back without errors. **Accept:** red.
- [x] T05.3.2 Implement the builder on top of F03.9 (new document) and F03.5 (add), so a built document is an ordinary editable `TokenDocument`. **Accept:** tests green.
- Done: `TokenDocumentBuilder` writes the text adding the tokens one by one to `TokenDocument.Create` gives (a test compares them), once, and loads it (Decisions); tests in `Writing/DocumentBuilderTests.cs`.

### F05.4 Source generator for object writers

- [x] T05.4.1 Write the failing tests (mapping, generator snapshot): a context class `[TokenSerializable(typeof(BossEnemyAnimation))] partial class GameTokenContext` generates a writer; generator snapshot tests pin the generated source; runtime tests convert sample objects and compare bytes with golden files. **Accept:** red.
- [x] T05.4.2 Create `src/AmberIndex.Generators` (Roslyn incremental generator, `netstandard2.0`, packed under `analyzers/dotnet/cs`) per D-09 and implement the writer generator for public readable properties and fields. **Accept:** tests green; generated code compiles with nullable warnings as errors, and also at C# 9 so it builds inside Unity projects (only generator output is limited; library code uses a modern `LangVersion`).
- [x] T05.4.3 Emit diagnostics (IDs in a reserved `AMB` range, documented): unsupported member type without a converter; invalid token name; duplicate token names after naming policy; cycles detectable at compile time. **Accept:** one test per diagnostic.
- Done: `ObjectTokensGenerator` in `src/AmberIndex.Generators/ObjectTokens/` (the project Phase 09 created; both builds, Roslyn 4.4 incremental and the Unity Roslyn 3.8 `ISourceGenerator`, which generate the same source); diagnostics `AMB0501` to `AMB0508`, listed in the mapping-rules appendix (`AMB0505`, a type graph nesting past 60 levels, has no test); tests in `tests/AmberIndex.Generators.Tests/ObjectTokensTests.cs`.
- [x] T05.4.4 Add generated conversion to the AOT smoke project. **Accept:** zero trim or AOT warnings; output bytes match the JIT run.
- Done: `tests/AmberIndex.AotSmoke/ObjectTokensSmoke.cs` writes and updates a `SmokeBoss` through a generated context; the published binary and the JIT run print the same and match the expected text.

### F05.5 Converters

- [x] T05.5.1 Write the failing tests (mapping): built-in converters for enums (the underlying `number`; by name only once Phase 18 adds `string`), `TimeSpan` to `duration`, and a consumer-defined `ITokenConverter<T>` for a struct like `Color` writing a DTCG `color` object. **Accept:** red.
- [x] T05.5.2 Implement `ITokenConverter<T>` (write side here, read side in Phase 06) with generated `new` instantiation (no `Activator`). **Accept:** tests green; no reflection in generated code.
- Done as `ITokenConverter<TModel, TValue>` (Decisions): enums and `TimeSpan` are built in, a consumer converter is created once with `new` in a static field of the generated context.

### F05.6 Update an existing document from an object

- [x] T05.6.1 Write the failing tests (edit before/after): updating a hand-formatted file from an object changes only the values that differ; members with no token are added beside their siblings in the file's own style; tokens with no member are kept (default) or deleted (explicit option, refused when aliased); aliased tokens are left as aliases unless an option says to overwrite; the result reports what changed. **Accept:** red.
- [x] T05.6.2 Implement on Phase 03's value and structural edits, applied as one atomic multi-edit. **Accept:** tests green; untouched bytes unchanged.
- Done: `TokenDocument.UpdateFrom(TokenDocument, TokenUpdateOptions)` with `TokenUpdateOptions` and `TokenUpdateResult`, which the generated `Update` calls; tests in `Writing/UpdateFromTests.cs` and the generator tests.

## Done when

- A user annotates (or does not annotate) a class, adds a context class, and gets a correct DTCG document or an in-place update of an existing file, with no reflection at runtime.
- Generator snapshot, golden-output and before/after tests are green on every test target; AOT smoke with generated code is clean.
- Mapping rules appendix is shared with Phase 06; diagnostics are documented; `CHANGELOG.md` `[Unreleased]` updated.

## Decisions

- Decided by recommendation: `TokenDocumentBuilder` writes its text once and loads it, instead of calling `AddToken` per token, because each edit reads the whole document again, which makes building a large object quadratic; its output is the text the one-by-one edits give (a test pins it). Descriptions and deprecation are separate calls (`Describe`, `Deprecate`), because the public API analyzer forbids optional parameters on overloads.
- Decided by recommendation: a converter is `ITokenConverter<TModel, TValue>` with `TValue ToToken(TModel)`, where `TValue` is `double` or a DTCG value type (`TokenColor`, `TokenDuration` and the rest), which gives the token's `$type`, instead of a converter that writes JSON text: the value types already validate and write the DTCG shapes, and Phase 06 adds the read side to the same interface.
- Decided by recommendation: the generated `Update` builds the object's document and calls `TokenDocument.UpdateFrom`, so the update rules live in the core and are tested without a generator. `UpdateFrom` edits a copy and applies the copy's text as one edit (the bytes between the common start and end), resolved and paired by path like a structural edit, so a refused edit part way changes nothing. Each edit on the copy reads it again (Phase 03's cost model), so an update that changes many tokens of a large file costs their product; a batch edit is future work.
- Decided by recommendation: `Update` keeps a token whose whole value is an alias or `$ref` (option `OverwriteReferences`), keeps tokens the object has no member for (option `DeleteMissing`, refused with nothing applied when something references them), and takes each type from the object's document, so a token of another type in the file refuses the update.

- Moved F05.7 (optional reflection package, T05.7.1 and T05.7.2) to Phase 20 as F20.1: by owner decision, reflection-based conversion ships only in the separate, optional `AmberIndex.Reflection` package, so this phase stays generator-only.
- Chose a context-class generator pattern (like `System.Text.Json`'s `JsonSerializerContext`) over marking each model class `partial`, so consumers can generate for types they do not own (for example types from another assembly).

## Open questions

- [ ] The owner's review of the rest of the mapping rules appendix (T05.1.1's acceptance); its three questions below are accepted by default.
- [x] DTCG has no array type for general data. How should `List<T>`/arrays map: groups with index names (`"0"`, `"1"`), raw JSON, or unsupported? Recommendation: unsupported (diagnostic) in v1, except where a DTCG type is an array (`fontFamily`, `cubicBezier`, `shadow` layers) via converters. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): unsupported (a diagnostic) in v1, except where a DTCG type is an array (`fontFamily`, `cubicBezier`, `shadow` layers), through converters.
- [x] Enums: the underlying `number` is the only official-type mapping today. When Phase 18 adds `string`, should the default switch to the name (readable, stable across reorders)? Recommendation: keep `number` as the default and offer the name as an opt-in, so existing files do not change. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): keep `number` as the default and offer the name as an opt-in.
- [x] Should generated output include `$type` on every token, or put a shared `$type` on the group when all children share it? Recommendation: on every token (simplest, unambiguous). Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): `$type` on every token.
