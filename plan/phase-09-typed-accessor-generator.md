# Phase 09: Typed token accessor source generator

> **Status**: Done except owner items: the Visual Studio and Rider build check and the Unity generator check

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

- [x] T09.1.1 Write the failing tests (generator snapshot): a token file passed as `AdditionalFiles` with metadata (`AmberIndexClassName="GameTokens"`, namespace) produces the expected class tree; the generator re-runs incrementally only when the file changes. **Accept:** red.
- [x] T09.1.2 Decide how the generator parses DTCG without loading the runtime package into the compiler (options: compile the core's parser sources into the generator via linked files; a minimal reader inside the generator). Record the decision, since `System.Text.Json` version conflicts in analyzer hosts are a known hazard. **Accept:** decision recorded; the chosen option builds in Visual Studio, `dotnet build` and Rider.
- [x] T09.1.3 Implement the reader and incremental pipeline. **Accept:** tests green.

### F09.2 Typed properties over handles

- [x] T09.2.1 Write the failing tests (generator snapshot, change events): `GameTokens.Enemy.Speed` is a `TokenHandle<float>` (or `.Value`-returning property, per decision) bound to a `TokenSet` supplied at initialization; values update on reload; every other type (official types not yet resolved, non-standard and vendor types) maps to a raw handle until Phase 10 or Phase 18 adds a typed one; type comes from the same inheritance rules as Phase 02. **Accept:** red.
- [x] T09.2.2 Implement generation with lazy handle creation (so startup does not create thousands of handles) and an `Initialize(TokenSet)` entry point. **Accept:** tests green; AOT smoke with generated accessors clean.

### F09.3 Identifier sanitizing and collisions

- [x] T09.3.1 Write the failing tests (generator snapshot): names with spaces, hyphens, leading digits, C# keywords, `$root`, and names that differ only by case each produce valid, deterministic identifiers; two names that sanitize to the same identifier produce a diagnostic, not silent overwriting. **Accept:** red.
- [x] T09.3.2 Implement sanitizing rules and record them in the docs. **Accept:** tests green.

### F09.4 Diagnostics

- [x] T09.4.1 Write the failing tests: malformed JSON, missing type, circular alias and invalid names in the file each produce an `AMB` diagnostic pointing at the file and line. **Accept:** red.
- [x] T09.4.2 Implement diagnostics reusing `TokenErrorKind` names, so runtime and compile-time messages match. **Accept:** tests green; IDs documented.

### F09.5 Packaging

- [x] T09.5.1 Pack the generator in the `AmberIndex.Generators` package (`analyzers/dotnet/cs`), with a `buildTransitive` props file that maps `*.tokens.json` items to `AdditionalFiles` when opted in. **Accept:** a sample project gets accessors by adding the package and one item.
- [x] T09.5.2 Make generated code compile inside Unity: emitted source builds at C# 9 (Unity's language version) with nullable annotations guarded, and the generator assembly targets `netstandard2.0` and a `Microsoft.CodeAnalysis` version Unity's compiler loads (library code is unaffected; it compiles with a modern `LangVersion`). **Accept:** a snapshot test compiles the generated source with `LangVersion` 9; checked once in the Unity smoke project (F16.5).

## Owner manual checks

Checks no automated test can make here; each is the owner's to run and record:

- [ ] The generator's default build in Visual Studio and in Rider: a project with a token file as an `AdditionalFiles` item and `AmberIndexClassName` metadata shows the generated accessors in the editor and builds (T09.1.2; `dotnet build` is covered by the tests and the spike).
- [ ] The generator's Unity build (`bin/<Configuration>/roslyn3.8/`) in a Unity 2021.3 or 2022.3 Editor with the `RoslynAnalyzer` label: it generates the accessors (T09.1.2, T09.5.2; with the F16.5 smoke project).

## Done when

- A sample game with a token file gets typed accessors, reload updates them, and deleting a token breaks the build with a clear diagnostic.
- Snapshot and runtime tests green; AOT smoke clean; diagnostics documented; `CHANGELOG.md` updated.

## Decisions

- Owner-approved (Phase 09 questions): the `Microsoft.CodeAnalysis.CSharp` package in `Directory.Packages.props`, the projects `src/AmberIndex.Generators` and `tests/AmberIndex.Generators.Tests` in `AmberIndex.slnx`, and both generator builds in the one `AmberIndex.Generators` package: an `IIncrementalGenerator` against Microsoft.CodeAnalysis 4.x in `analyzers/dotnet/roslyn4.x/cs` and an `ISourceGenerator` against 3.8 in `analyzers/dotnet/roslyn3.8/cs` for Unity 2021.3 and 2022.3. A second, hand-written reader was rejected: the generator reads token files with the core's own code, never a copy (T09.1.2).
- F09.1: one project builds both generators. The default build (`AmberIndexRoslyn=4.4`, an `IIncrementalGenerator` over Microsoft.CodeAnalysis 4.4, the first version with the incremental step tracking the tests check) references the core; building it builds the Unity one after it (`AmberIndexRoslyn=3.8`, its own `obj/roslyn3.8` and `bin/<Configuration>/roslyn3.8` folders, `ROSLYN38` defined), whose package versions sit beside the others in `Directory.Packages.props`, chosen by that property. A file opts in with `AmberIndexClassName` item metadata and takes the item's `AmberIndexNamespace`, else the project's root namespace. The pipeline carries value tuples of strings, so an unchanged file, or a change that alters no generated text (a value), is not emitted again. Generated code is a static class per file with `Initialize(TokenSet)`, a nested static partial class per group in document order, and per readable token a lazily created handle (chosen by F09.2); its internals start with two underscores (`__set`, `__Set`, `__Reset`, `__Speed`), so they cannot clash with token names, and `Initialize` drops the handles cached for an earlier set. `UnityBuildTests` loads the Unity build on its own and checks it emits exactly what the default build emits.
- F09.2: generated members are the core's handles, chosen by what the token's value resolves to at compile time (`TokenInfo.Kind`): `SingleTokenHandle` (a `TokenHandle<float>`) for a number, Phase 10's `TypedTokenHandle<TokenDimension>` and the other eleven typed handles for the official types it resolves, and `RawTokenHandle` for everything the core keeps raw (a dimension in `em`, `boolean`, vendor types). The kind, not the declared `$type`, decides, so a value the core keeps raw never becomes a typed property that throws when read; a value edit that changes the kind (`px` to `em`) changes the property's type at the next build. Handles are created on first read through the set given to `Initialize`, so a reload updates them in place and a token missing from that set fails only when read; a second `Initialize` rebinds every accessor. Classes and members keep the file's names, so the generated file disables CS8981 (lower-case type names, C# 11 and later; a C# 9 compiler ignores the unknown ID), and the snapshot test compiles the output at the latest language version with no warning. The compiler loads a generator's dependencies only when they are passed as analyzers too: a package's analyzers folder does that (T09.5.1 must ship the core, System.Text.Json and its dependencies there), and inside this repository `eng/AmberIndex.Generators.InRepo.targets` does it for a project that uses the generator (the generator tests, which read accessors generated from `Fixtures/game.tokens.json`, and the Native AOT smoke, whose published binary carries no generator assembly).
- F09.3: a name becomes an identifier by keeping every character C# allows in one, replacing anything else with an underscore (formatting characters such as a zero-width joiner too, since C# ignores them when it compares identifiers and so would hide a collision), putting an underscore before a character that cannot start one (`2x` is `_2x`), and escaping a keyword with `@` (`@class`); `$root` is `Root`. Names that differ only by case stay distinct identifiers, as C# is case-sensitive. A name whose identifier a sibling shares (`max-hp`, `max_hp`; `$root` beside `Root`) is AMB1001, and one the generated class already uses (the class's own name, CS0542; `Initialize` in the file's class; anything starting with two underscores, the generated members' prefix, so `--gap` too) is AMB1002. Each such name gets a warning naming its path and one other, and no accessor, nor does anything inside it; none is kept in preference to another, because a document-order winner would let a reordered file silently swap which token an accessor reads. Warnings, not errors (coordinator-decided, revisitable): the file is valid DTCG and shared with other tools, so a name the generator cannot use costs only its own accessor, and a consumer who reads it gets a compile error at the use. The generated file also disables CS0108, so a token named like an `object` member (`Equals`) compiles without a warning. The diagnostics reach the compiler from a value-compared result, so the incremental pipeline still emits nothing again when a change leaves the source and the diagnostics as they were. The user article (`docs/articles/typed-accessors.md`) carries these rules and the AMB IDs, written with T09.5.1 once the package could be added (coordinator-decided, revisitable).
- F09.4: every entry of the set's `Errors` for the file is a diagnostic at the file, line and column the core gives, with the core's message, so a compile-time report says what the runtime's says. Its ID is AMB, then the `TokenErrorKind`'s number plus one in four digits (`MalformedJson` is AMB0001, `InvalidName` AMB0008, `MissingType` AMB0017, `CircularAlias` AMB0024), and its title is the kind's name; the kinds' numbers are pinned by the public API, so the IDs are stable. A core error is a build error; a core warning (a non-standard `boolean`, a dimension in `em`) is Info (coordinator-decided, revisitable), so a consumer who builds with warnings as errors never has to silence IDs because a design tool wrote such a value (seamless for the consumer), and the generator tests build their fixtures, which carry both, with no `NoWarn`. The core's findings come first, in its order (layer, line, column), then the naming findings of F09.3. A token in error at compile time gets no accessor, so code that reads it fails to compile beside the diagnostic that explains why. The Unity build reports exactly the same diagnostics (`UnityBuildTests`).
- F09.5: the package is the generator project's default build packed with `IncludeBuildOutput` off: `analyzers/dotnet/roslyn4.4/cs` holds the default build and every dependency in its output folder except the compiler's own assemblies (one pattern, `AnalyzerDependencies.props`, shared with the in-repository import), and `analyzers/dotnet/roslyn3.8/cs` the Unity build alone; the SDK loads the folder for the consumer's compiler. It depends on the `AmberIndex` package, because the generated code calls it, so a consumer adds one package. Opting a file in stays item metadata, not a file-name pattern: `buildTransitive/AmberIndex.Generators.props` makes `AmberIndexClassName` and `AmberIndexNamespace` visible to the compiler, and `.targets` adds every `None` or `Content` item that has `AmberIndexClassName` to `AdditionalFiles` (unless it is already there), so the one item that copies a token file to the output folder also generates its accessors. The in-repository import uses those same two files. `eng/Test-GeneratorPackage.ps1` (run by CI on Linux) packs both packages into a temporary feed, checks the layout and the `AmberIndex` dependency, and restores `tests/AmberIndex.Generators.PackageSmoke` from that feed alone into a temporary packages folder, so an earlier pack of the same version is never reused; the smoke builds with warnings as errors from a file holding a `boolean` and a dimension in `em` and must print "Generator package smoke OK". T09.5.2: generated source is C# 9 (the snapshot test checks the generated tree's language version and compiles it); the Unity Editor check stays with the owner (Owner manual checks), and the Unity article gains a generator section only once it passes, since articles cover only what is verified.
- T09.1.2, how the generator reads DTCG with no duplicated code, chosen per build, both evidenced on 2026-11-30:
  - The Roslyn 4.x build references the core `AmberIndex` (`netstandard2.0`) and calls the real `TokenDocument` and `TokenSet` (reader, merge, type determination) at compile time, shipping `AmberIndex.dll`, `System.Text.Json.dll` 11.0.0 and its `netstandard2.0` dependencies (`System.Text.Encodings.Web`, `System.IO.Pipelines`, `Microsoft.Bcl.AsyncInterfaces`, `System.Buffers`, `System.Memory`, `System.Numerics.Vectors`, `System.Runtime.CompilerServices.Unsafe`, `System.Threading.Tasks.Extensions`) beside the generator, the layout Roslyn's source-generator cookbook gives for generation-time dependencies ("Use functionality from NuGet packages"). Evidence: a spike generator built that way, loaded by a `net10.0` app through `Analyzer` items from one folder, read an `AdditionalFiles` token file through `TokenSet` under .NET SDK 10.0.404 (compiler server) and emitted the right token count and an alias's resolved value; the app's output folder held only its own files, so analyzer assemblies never reach a consumer's runtime, trimming or Native AOT.
  - The Roslyn 3.8 build for Unity cannot carry the core assembly: Unity's manual for 2021.3 and 2022.3 says "Unity only supports version 6.0.0-preview of the 'System.Text.Json' namespace" in analyzers and source generators, and the core is built against a later release (8.0.6 since 2026-11-30; 11.0.0 when this was written). So it compiles the core's own source files (`src/AmberIndex/**/*.cs`, linked, one source of truth) into the generator against System.Text.Json 6.0.0-preview, which Unity's compiler provides, plus one seam file compiled into that build alone: `Utf8JsonReader.ValueIsEscaped` and `CopyString`, the two members the core uses that arrived in System.Text.Json 7 (C# 14 extension members over the reader). Evidence: the core's sources compiled against System.Text.Json 6.0.0-preview.7 failed only on those two members (18 sites), and with the seam file built with no error.
  - Still to check by hand, as T09.1.2's acceptance asks: the 4.x build in Visual Studio and Rider (the spike ran under the .NET SDK), and the 3.8 build in a Unity Editor (F16.5).

- Chose lazy handle creation in generated code, because a large token file would otherwise create every handle at startup even if the game reads a few.

## Open questions

- [x] Should generated members be handles (`GameTokens.Enemy.Speed.Value`) or plain values (`GameTokens.Enemy.Speed`) backed by handles? Recommendation: handles, matching the design doc's "typed properties ... wrapping handles" and giving per-token change events. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): handles.
- [x] One class per file, or one class merging several layer files (base plus overrides)? Recommendation: generate from the base file only; overrides are runtime layers. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): generate from the base file only; overrides are runtime layers.
