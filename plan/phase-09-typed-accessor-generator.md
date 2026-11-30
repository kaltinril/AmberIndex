# Phase 09: Typed token accessor source generator

> **Status**: Planning

**Goal:** A game references a token file as an `AdditionalFiles` item and gets generated, strongly typed properties (`GameTokens.Enemy.Speed`) that wrap handles, so a renamed or deleted token becomes a compile error instead of a runtime throw.

**Design doc:** Design: "a C# source generator that emits typed properties (`GameTokens.Enemy.Speed`) wrapping handles" as its own package; Requirement 3 (cached handles).

**Depends on:** Phase 07 (handles); Phase 02 (parsing rules the generator must match); Phase 01 D-09 (generator packaging).

**Can run in parallel with:** Phases 04, 05, 06, 10. Shares `AmberIndex.Generators` with Phases 05 and 06; whichever starts first creates the project.

**Why an extra phase:** the design doc names this package explicitly, and none of the six owner-listed phases covers it (Phase 06 maps into the consumer's own classes; this phase generates classes from the file).

## Scope

- Read token files given as `AdditionalFiles` at compile time and generate a nested static or instance class tree mirroring groups, with one typed property per token.
- Map token types to handle types; raw types to raw handles.
- Sanitize names into valid, collision-free C# identifiers.
- Report token-file problems as compiler diagnostics.

### Out of scope

- Generating anything for other platforms (CSS and so on: design non-goal).
- Mapping into user-supplied classes (Phase 06).
- Running the full resolver at compile time across runtime layers: generated code binds to a `TokenSet` at runtime, so overrides still apply.

## Features

### F09.1 Compile-time token file reader

- [ ] T09.1.1 Write the failing tests (generator snapshot): a token file passed as `AdditionalFiles` with metadata (`AmberIndexClassName="GameTokens"`, namespace) produces the expected class tree; the generator re-runs incrementally only when the file changes. **Accept:** red.
- [ ] T09.1.2 Decide how the generator parses DTCG without loading the runtime package into the compiler (options: compile the core's parser sources into the generator via linked files; a minimal reader inside the generator). Record the decision, since `System.Text.Json` version conflicts in analyzer hosts are a known hazard. **Accept:** decision recorded; the chosen option builds in Visual Studio, `dotnet build` and Rider.
- [ ] T09.1.3 Implement the reader and incremental pipeline. **Accept:** tests green.

### F09.2 Typed properties over handles

- [ ] T09.2.1 Write the failing tests (generator snapshot, change events): `GameTokens.Enemy.Speed` is a `TokenHandle<float>` (or `.Value`-returning property, per decision) bound to a `TokenSet` supplied at initialization; values update on reload; every other type (official types not yet resolved, non-standard and vendor types) maps to a raw handle until Phase 10 or Phase 18 adds a typed one; type comes from the same inheritance rules as Phase 02. **Accept:** red.
- [ ] T09.2.2 Implement generation with lazy handle creation (so startup does not create thousands of handles) and an `Initialize(TokenSet)` entry point. **Accept:** tests green; AOT smoke with generated accessors clean.

### F09.3 Identifier sanitizing and collisions

- [ ] T09.3.1 Write the failing tests (generator snapshot): names with spaces, hyphens, leading digits, C# keywords, `$root`, and names that differ only by case each produce valid, deterministic identifiers; two names that sanitize to the same identifier produce a diagnostic, not silent overwriting. **Accept:** red.
- [ ] T09.3.2 Implement sanitizing rules and record them in the docs. **Accept:** tests green.

### F09.4 Diagnostics

- [ ] T09.4.1 Write the failing tests: malformed JSON, missing type, circular alias and invalid names in the file each produce an `AMB` diagnostic pointing at the file and line. **Accept:** red.
- [ ] T09.4.2 Implement diagnostics reusing `TokenErrorKind` names, so runtime and compile-time messages match. **Accept:** tests green; IDs documented.

### F09.5 Packaging

- [ ] T09.5.1 Pack the generator in the `AmberIndex.Generators` package (`analyzers/dotnet/cs`), with a `buildTransitive` props file that maps `*.tokens.json` items to `AdditionalFiles` when opted in. **Accept:** a sample project gets accessors by adding the package and one item.
- [ ] T09.5.2 Make generated code compile inside Unity: emitted source builds at C# 9 (Unity's language version) with nullable annotations guarded, and the generator assembly targets `netstandard2.0` and a `Microsoft.CodeAnalysis` version Unity's compiler loads (library code is unaffected; it compiles with a modern `LangVersion`). **Accept:** a snapshot test compiles the generated source with `LangVersion` 9; checked once in the Unity smoke project (F16.5).

## Done when

- A sample game with a token file gets typed accessors, reload updates them, and deleting a token breaks the build with a clear diagnostic.
- Snapshot and runtime tests green; AOT smoke clean; diagnostics documented; `CHANGELOG.md` updated.

## Decisions

- Chose lazy handle creation in generated code, because a large token file would otherwise create every handle at startup even if the game reads a few.

## Open questions

- [ ] Which Roslyn version does the generator target: 3.8 (Unity 2021.3 and 2022.3) or 4.3 (Unity 6, incremental generators)? Generated code must compile at C# 9 without `init`, records, covariant returns or module initializers (Unity), and the generator must not reference System.Text.Json. See `plan/research/netstandard2-unity.md`.
- [ ] Should generated members be handles (`GameTokens.Enemy.Speed.Value`) or plain values (`GameTokens.Enemy.Speed`) backed by handles? Recommendation: handles, matching the design doc's "typed properties ... wrapping handles" and giving per-token change events.
- [ ] One class per file, or one class merging several layer files (base plus overrides)? Recommendation: generate from the base file only; overrides are runtime layers.
