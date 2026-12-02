# Phase 06: Token to user class mapping

> **Status**: Complete

**Goal:** A consumer hands AmberIndex their own type (for example `BossEnemyAnimation`) and a group path, and AmberIndex fills every matching property and field from the resolved token values, reports what did not match, and can keep the object updated on hot reload, all through generated code that is Native AOT and trimming safe.

**Design doc:** Not in the design doc; owner-requested. Beyond design doc; owner-approved, and Victor may review it through a GitHub issue (generator-only, so it does not contradict the doc). It builds on Requirements 2 (queries by dot path), 3 (cached handles) and 5 (change events), and on the planned "C# source generator" in the Design section, and must respect "no reflection serialization". Decisions D-09 and D-10 in Phase 01 govern it.

**Depends on:** Phase 02 (resolved values and queries); Phase 05 F05.1 and F05.2 (shared mapping rules and attributes; whichever phase starts first creates them); Phase 07 for live binding (F06.7 only); Phase 10 for `TimeSpan`, color and dimension targets (F06.3 covers them only once Phase 10 lands).

**Can run in parallel with:** Phases 04, 05, 09, 10.

## Scope

- Matching rules from token paths to members: naming policies, attribute overrides, nested groups.
- Type conversion from resolved token values to member types, with range and shape checks.
- Missing and extra data handling, reported rather than thrown.
- Populate an existing instance or create a new one (including constructor and `init` members).
- A source generator for every mapping path (D-10). Reflection-based mapping ships only in the optional `AmberIndex.Reflection` package (Phase 20).
- Live binding: re-apply changed values when the token set reloads.

### Out of scope

- Writing objects to tokens (Phase 05).
- Typed property accessors generated from a token file (`GameTokens.Enemy.Speed`, Phase 09). This phase maps tokens into the consumer's own types.
- Content-file token references such as `.achx`'s `{Boss:Eye.Spread}` (each tool's convention, design non-goal).

## Features

### F06.1 Matching rules

- [x] T06.1.1 Write the failing tests (mapping): with base path `Boss`, member `Speed` matches token `Boss.Speed`; nested class member `Eye` with member `SpreadRight` matches `Boss.Eye.SpreadRight`; a camelCase file (`boss.eye.spreadRight`) matches with the camelCase policy; exact match wins over policy match; two tokens that map to one member under a case-insensitive policy is an ambiguity error, not a silent pick. **Accept:** red.
- [x] T06.1.2 Implement the rules from the shared mapping-rules appendix (`plan/done/phase-05-appendix/mapping-rules.md`). Default: exact, case-sensitive (spec 5.1 names are case-sensitive). **Accept:** tests green.
- Done: matching in `TokenMappingCollector.Find` (core): the member's name (or `[TokenName]`), then its naming-policy name, then, only with `[TokenCaseInsensitive]` on the context, the one name equal to either ignoring case; two such names are an `Ambiguous` error. Tests in `TokenMappingTests` and `Mapping/TokenMappingCollectorTests.cs`.

### F06.2 Attribute overrides

- [x] T06.2.1 Write the failing tests (mapping): `[TokenName("Spread")]` renames one segment; `[TokenPath("Shared.Gravity")]` maps a member to an absolute path outside the base; `[TokenIgnore]` skips a member; `[TokenRequired]` makes a missing token an error; `[TokenConverter(typeof(...))]` uses a custom converter. **Accept:** red.
- [x] T06.2.2 Implement in the generator using the core attributes from F05.2. **Accept:** tests green.
- Done: `[TokenName]`, `[TokenPath]` (absolute; read through `TokenSet.Scope` of its parent group), `[TokenIgnore]`, `[TokenRequired]` (a missing token is `MissingRequired`) and `[TokenConverter]` (the read side, `ITokenConverter.FromToken`, added to the shared interface).

### F06.3 Type conversion

- [x] T06.3.1 Write the failing tests (mapping, error kinds): `number` to `float`, `double`, `decimal`, `int`, `long`, `short`, `byte`, `uint` with integral and range checks (a `1.5` into `int` is a conversion error, never truncation); `number` to an enum by underlying value (an undefined value is a conversion error); nullable targets; raw-JSON types (official types not yet resolved, non-standard types such as `boolean`/`string`) into a `RawTokenValue` member; a type mismatch (a `color` token into `float`) is a conversion error naming path and member. `bool` and `string` members get no built-in conversion until Phase 18. **Accept:** red.
- [x] T06.3.2 Implement the conversion table in generated code (no boxing on the hot path). **Accept:** tests green; an allocation test shows populating a 20-member class of primitives allocates nothing beyond the target.
- Done: integers and enums go through `Whole` (whole and in range, never truncated), `float` and `decimal` through `Within`; an enum value must be one of its defined values (a generated `switch`, no reflection); nullable targets; `RawTokenValue` for any token. The 20-member allocation test is `Populating_twenty_primitive_members_allocates_nothing` (0 bytes).
- [x] T06.3.3 After Phase 10, add `duration` to `TimeSpan`, `dimension` to a value-plus-unit struct, and `color` through converters (consumer-supplied for engine types such as an XNA `Color`). **Accept:** tests green; gated on Phase 10.
- Done: `duration` to `TimeSpan` (to the tick, the same on `net48`), the twelve DTCG value types (`TokenDimension`, `TokenColor`, ...) directly, a `[TokenType("fontFamily")]` string from a one-name family, and engine types through converters.

### F06.4 Missing and extra data

- [x] T06.4.1 Write the failing tests (mapping): a missing token leaves the member's current value (populate) or default (create); a `[TokenRequired]` missing token is an error; extra tokens under the base path with no member are ignored and listed in the result's `UnmatchedTokens`; members with no token are listed in `UnmatchedMembers`; tokens in error (from `TokenSet.Errors`) are reported, and the member keeps its value. **Accept:** red.
- [x] T06.4.2 Implement a `TokenMappingResult` (applied members, unmatched tokens, unmatched members, errors) returned from every map call; content problems never throw, matching the library's error contract, with an explicit `ThrowIfFailed()` helper. **Accept:** tests green.
- Done: `TokenMappingResult` (`AppliedMembers`, `UnmatchedMembers`, `UnmatchedTokens` computed when read, `Errors`, `Succeeded`, `ThrowIfFailed`); a token in error is `TokenInError` and the member keeps its value.

### F06.5 Construction: populate and create

- [x] T06.5.1 Write the failing tests (mapping): `Populate(target, set, "Boss")` fills settable members of an existing object; `Create<T>(set, "Boss")` builds a new instance, including records with primary constructors and `init`-only members; read-only members without a setter are listed as unmatched with a reason; structs are handled by value (`ref` overload). **Accept:** red.
- [x] T06.5.2 Implement both entry points in generated code. **Accept:** tests green.
- Done: `Populate(T, TokenSet, string)` (`ref T` for a struct) and `Create(TokenSet, string, out T)` (Decisions); `Create` uses a public parameterless constructor, else the one whose parameters all match members (records), and sets init members in the initializer.

### F06.6 Source generator

- [x] T06.6.1 Write the failing tests (generator snapshot): a context `[TokenMappable(typeof(BossEnemyAnimation))] partial class GameTokenContext` generates `Populate` and `Create` for the type and its nested types; snapshot tests pin the source. **Accept:** red.
- [x] T06.6.2 Implement the mapper generator in `AmberIndex.Generators` (shared with Phase 05 and Phase 09). **Accept:** tests green.
- Done: `TokenMappingGenerator` in `src/AmberIndex.Generators/TokenMapping/` (both builds generate the same source, tested); the snapshot test pins the source.
- [x] T06.6.3 Emit compile-time diagnostics: unsupported member type without a converter; conflicting attributes; and, when the token file is passed as an `AdditionalFiles` item (as Phase 09 does), a warning for members with no matching token and tokens of an incompatible type. **Accept:** one test per diagnostic; file-based checks share Phase 09's file reader.
- Done: `AMB0601` to `AMB0610` (unsupported type, no official type, bad converter, cycle, too deep, invalid name or path, conflicting attributes, duplicate name, a `TokenType` that does not fit, and a warning for a type `Create` cannot construct), one test each. The file checks: `[TokenMappable(typeof(T), File = "tokens/game.tokens.json", BasePath = "Boss")]` names an `AdditionalFiles` item (matched by the end of its path); the generator reads it with the core's reader, matches members with `TokenMappingCollector.Find` (the run-time rule) and warns `AMB0611` (no token), `AMB0612` (a token of another type, or a token where a group is read, or the reverse) and `AMB0613` (the file is not an additional file). Tests in `MappingFileCheckTests`.
- [x] T06.6.4 Add mapping to the AOT smoke project. **Accept:** zero trim or AOT warnings.
- Done: the AOT smoke's `SmokeTokenContext` also carries `[TokenMappable(typeof(SmokeBoss))]`; the binary creates a `SmokeBoss` from the written document and follows a reload; zero IL warnings, and the browser-wasm publish has none either.

### F06.7 Live binding on reload

- [x] T06.7.1 Write the failing tests (change events): `set.Bind(target, "Boss")` applies once, then after a `Reload` re-applies only the members whose tokens changed, on the thread that calls `ApplyPendingChanges` or `Reload`; disposing the binding stops updates; a broken reload leaves members at their last good values. **Accept:** red; requires Phase 07.
- [x] T06.7.2 Implement binding on Phase 07's `Changed` event with generated per-member setters. **Accept:** tests green; no allocation when a reload changes nothing.
- Done: a generated `Bind(T, TokenSet, string)` returns a `TokenBinding` on the set's `Changed` event; after a change it reads only the members whose path the change touched (compared in place, no strings built), so a reload that changes nothing raises no event and runs nothing. `TokenBinding.Last` is the latest result.

### F06.9 The owner's example end to end

- [x] T06.9.1 Write an end-to-end test using a realistic `BossEnemyAnimation` type built on official DTCG types only (nested eye and limb groups; floats and ints from `number` tokens; an enum such as the attack phase from its underlying `number`; once Phase 10 lands, a wind-up `duration` into `TimeSpan` and a tint `color`) against a layered token set (base plus `Hard.tokens.json`), checking every member, the unmatched lists and a reload. **Accept:** green; the test doubles as the documentation sample for Phase 15.
- Done: `tests/AmberIndex.Generators.Tests/BossEnemyAnimationTests.cs` (base plus `Hard.tokens.json`, an alias, a group `$type`, an enum, a `TimeSpan`, a dimension, a color through a converter, nested eye and limb groups, an absolute path, then a reload of the hard layer).

## Done when

- A consumer maps a layered token set into their own types through generated code, gets a complete result report, and can keep the object live on reload.
- Every conversion and error case has a test; the AOT smoke maps with zero warnings; tests green on every test target.
- `CHANGELOG.md` `[Unreleased]` and XML docs updated; the BossEnemyAnimation example is ready for the docs.

## Decisions

- Moved F06.8 (optional reflection mapper, T06.8.1 and T06.8.2) to Phase 20 as F20.2: by owner decision, reflection-based mapping ships only in the separate, optional `AmberIndex.Reflection` package, so this phase stays generator-only.
- Dropped the open question on parsing enums from `string` tokens: `string` is not a DTCG type; it returns with Phase 18.
- Chose to report mapping problems in a result object rather than throw, because the library's contract is that problems in token content are values, not exceptions (design: "Errors never throw during a reload"), and a live binding must survive a broken reload.

- Chose `Create(TokenSet, string, out T)` returning the result, not `Create<T>(set, path)`: one generic entry point would need a type switch or reflection, and the result must come back as well as the object. `Bind` is a generated method of the context, not `set.Bind(...)`, for the same reason.
- Chose to list a read-only member (no setter, init-only in `Populate`, a null group object the mapper cannot create) in `UnmatchedMembers`; a computed property (no backing field) is not a mapped member at all, so it is never listed.
- Chose to report a converter that throws as `ConversionFailed`, never let it escape: a binding runs inside `Reload`, which never throws for token content.
- Chose to create dictionary entries anew on each read, and to replace an `IReadOnlyDictionary` member with a new dictionary of the group's entries (it cannot take entries); a problem with one entry is reported without marking the member unread.
- Chose to give an init member with no token the value its constructor and initializers give it, by constructing a second instance for those defaults (only for a type with init members), since C# cannot leave an initializer entry out conditionally.
- Chose to keep both mapping generators' pipeline results as values (`MappingOutput`, `TokenMappingModel`, diagnostics as `DiagnosticInfo` with a file span instead of a `Location` tied to a syntax tree), like Phase 09's `GeneratedFile`, so Roslyn reuses them when an edit leaves a context's mapping as it was (`MappingFileCheckTests`, the caching test). A diagnostic is then reported at a file and span rather than a syntax node, which IDEs show the same way.
- Diagnostics use their own range, `AMB0601` to `AMB0613`, mirroring Phase 05's `AMB0501` to `AMB0508` where the rule is the same.

## Open questions

- [x] T06.6.3's file checks (a warning for a member with no matching token, or a token of an incompatible type, when the token file is an `AdditionalFiles` item): the context attribute named neither the file nor the base path. Recommendation: optional `File` and `BasePath` properties on `[TokenMappable]`, read with Phase 09's file reader. Accepted by default 2026-11-30 (the session's recommendation; revisable): `File` and `BasePath` on `TokenMappableAttribute`; they change nothing at run time.

- [x] Default matching: exact case-sensitive (spec-faithful) or case-insensitive (friendlier for camelCase files and PascalCase classes)? Recommendation: exact by default, naming policy opt-in. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): exact, case-sensitive matching by default; a naming policy is opt-in.
- [x] Should a member be able to bind to a handle type (`TokenHandle<float>`) instead of a value, so the consumer reads `.Value` each frame? Recommendation: yes, as a cheap extension once Phase 07 exists; it overlaps Phase 09. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): yes, as a cheap extension once Phase 07 exists.
- [x] Collections: map `List<T>` from groups with index names, or leave unsupported? Recommendation: unsupported in v1, matching Phase 05. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): unsupported in v1, matching Phase 05.
