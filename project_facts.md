# Project Facts

Source of truth for statements about the project. One short fact per line. Update in place; delete facts that become false. No status counts or inventories that drift; record what is load-bearing.

## Why AmberIndex exists

- One value in a standards-based (DTCG) token file can drive behavior in several systems and consumer projects at once. AmberIndex is the shared, standards-following source of truth they all read, so they agree on what each value means.
- The owner's example: a single water "submersion" `number` token changes ShadowDusk's water-reflection shader parameter, the resistance a character moves with in the game, and the AnimationEditor's switch to the swimming animation (driven by a number threshold, not a string, to stay within the official DTCG types).
- The intended readers are ShadowDusk, KernSmith, Gum, FlatRedBall (FRB), FlatRedBall 2 (FRB2) and the AnimationEditor. Nobody yet knows exactly which values each one will read; the library must not assume a fixed set.

## Identity

- The library is **AmberIndex** (capital A, capital I). The name answers the design doc's "Library name" open question (styled like the owner's other library names; nothing suggesting AI or crypto, no easily misspelled words).
- Owner and author: Jeremy Swartwood (GitHub `kaltinril`). Confirmed by the owner.
- The design doc, [design-token-library.md](design-token-library.md), is by Victor Chelaru (`vchelaru`, author of Gum and FlatRedBall). Confirmed by the owner. It is Victor's original document and is not edited; overrides are recorded in `project_decisions.md`.
- Git remote `origin` is `https://github.com/kaltinril/AmberIndex.git`; history starts at the initial MIT LICENSE commit.
- Status: Phase 01 (Design) is complete and archived in `plan/done/`; the status of every later phase is in `plan/master-plan.md`.
- License: MIT, in [LICENSE](LICENSE) at the repo root (copyright Jeremy Swartwood). The sibling projects are MIT too.
- NuGet package ID and root namespace: `AmberIndex` (the core package). Every later package and project is named in *Packages and projects* below.
- Version source of truth: `<Version>` in `Directory.Build.props`.

## Consumers

- Every consumer references AmberIndex as a NuGet package; a local project reference or local feed is used only during development.
- The **FRB2 AnimationEditor** (Victor's Animation Editor) needs parse, resolve, per-token errors, a token list for a picker, and reload on change. **Victor owns its adoption** and will switch it to AmberIndex himself, later; AmberIndex's plan does no switch-over or parity work for it.
- The **Gum tool** needs the same plus an embedded editor panel that adds and edits tokens.
- The **FRB2 game runtimes** (desktop, mobile, web) need loading from a stream, per-frame reads by path, and hot reload.
- The **FlatRedBall editor** needs parse and resolve.
- The owner's own projects, **ShadowDusk** and **KernSmith**, are intended consumers too; the design doc does not list their needs.
- **Unity** projects are a reason the `netstandard2.0` target exists (Mono and IL2CPP backends).
- The AnimationEditor's current DTCG parser lives in the FlatRedBall2 repo (the design doc names `AnimationEditor.Core/Tokens/DesignTokenFile.cs` plus the resolver in the same folder). For Victor's own switch, the design doc says what stays in the AnimationEditor: `.achx` token references (`{Boss:Shubby.Eye.SpreadRight}`), file aliases, finding token files, re-baking, locks and paste mapping.

## Stack

- C#. Target frameworks: `netstandard2.0;net10.0` (decided by the owner, agreed by Victor; see `project_decisions.md`). The design doc says "multi-targets `net8.0` and `netstandard2.0`"; `net8.0` was replaced by `net10.0` because .NET 8 left Microsoft support on 2026-11-10.
- `IsAotCompatible` applies to `net10.0`; `netstandard2.0` cannot declare it.
- The only allowed package dependency of the core is `System.Text.Json`, on `netstandard2.0` only (it is in-box on `net10.0`), pinned to 10.0.15. Its `netstandard2.0` closure is nine DLLs: `System.Text.Json`, `Microsoft.Bcl.AsyncInterfaces`, `System.IO.Pipelines` and `System.Text.Encodings.Web` (all 10.0.15), `System.Memory` 4.6.3, `System.Numerics.Vectors` 4.6.1, `System.Buffers` 4.6.1, `System.Threading.Tasks.Extensions` 4.6.3 and `System.Runtime.CompilerServices.Unsafe` 6.1.2, about 1.28 MiB. The 11.0.0 package brings the same set; 8.0.x has no `System.IO.Pipelines`.
- A `net8.0` or `net9.0` consumer gets the core's `netstandard2.0` asset and its `System.Text.Json` dependency (the next asset down from `net10.0`). `System.Text.Json` 11.0.0 and its dependencies (`System.Text.Encodings.Web`, `System.IO.Pipelines`, `Microsoft.Bcl.AsyncInterfaces`) carry `buildTransitive` targets that warn "doesn't support net8.0 ... set SuppressTfmSupportBuildWarnings" (and the same for `net9.0`). They are MSBuild warnings, so `-warnaserror` or `MSBuildTreatWarningsAsErrors` fails the consumer's build (the `TreatWarningsAsErrors` property alone leaves them warnings). 8.0.6, 9.0.23 and 10.0.15 build clean on both (checked 2026-11-30 with a bare `PackageReference` on each framework). So the dependency is pinned to 10.0.15 (`project_decisions.md`, Accepted by default (2026-11-30)), the `net48` test host asserts it runs 10.0 (`TargetAssetTests`), and `eng/Test-PackageDependencies.ps1` fails a pack whose `System.Text.Json` dependency is above major version 10. 10.0.x is an LTS line supported to 2028-11-14 and has no open advisory (GitHub Advisory Database, 2026-11-30); 8.0.x left support with .NET 8 on 2026-11-10.
- A Unity 2021.2+ consumer (2021 LTS, 2022 LTS, Unity 6, either API compatibility level) ships five of those DLLs: `System.Text.Json`, `System.Text.Encodings.Web`, `System.IO.Pipelines`, `Microsoft.Bcl.AsyncInterfaces` (its `netstandard2.1` build) and `System.Runtime.CompilerServices.Unsafe`, about 0.93 MiB. The other four are part of Unity's .NET Standard 2.1 profile and must not be shipped: a second `System.Memory` breaks compilation. Unity 2021.1 and older need all nine.
- The known Unity clash is a second `System.Runtime.CompilerServices.Unsafe.dll` (Unity Collections before 2.6.8 and some other Unity packages ship one), which breaks compilation; a Unity project keeps exactly one copy.
- `Utf8JsonReader` alone covers the parser's needs on `netstandard2.0` (token start offsets, value spans, comments as tokens, trailing commas), but does not reduce the DLL set: it ships only inside `System.Text.Json.dll`, which references the whole closure. Measurements and sources: `plan/research/netstandard2-unity.md`, section 1.
- Library code uses a modern C# `LangVersion` on every target; only source-generator output is limited by the consumer's language version.
- Testing is xUnit v3 + Shouldly in Microsoft.Testing.Platform mode: pass projects as `dotnet test --project <csproj>` or `--solution <sln>`; VSTest flags such as `--logger` do not exist there.
- Tests run on `net10.0` and `net48`. The `net48` target is the `netstandard2.0` host: it consumes the core's `netstandard2.0` asset, and its `AmberIndexUseNetStandardAssets` target swaps System.Text.Json and its dependency closure to their `lib/netstandard2.0` builds (NuGet would pick `lib/net462`; Unity uses `netstandard2.0`). `TargetAssetTests` asserts this at run time. The benchmark project's `net48` target carries a copy of that target with one difference: System.Buffers keeps its `lib/net462` build, because BenchmarkDotNet's dependencies reference an assembly version above its `netstandard2.0` build's (MSB3277); `LoadBenchmarks` checks the other swaps at run time. The `net48` target is added only on Windows by default (`-p:AmberIndexNetFrameworkHost=true|false` overrides).
- Pinned: SDK 10.0.100 (`global.json`, rollForward `latestFeature`, Microsoft.Testing.Platform runner); System.Text.Json 10.0.15 (the core's `netstandard2.0` dependency; the generator bundles 11.0.0 beside its Roslyn 4.4 build, `AmberIndexGeneratorSystemTextJsonVersion`); xunit.v3 4.0.3; Shouldly 4.3.0; BenchmarkDotNet 0.15.8 (MIT, benchmarks project only); Microsoft.CodeAnalysis.BannedApiAnalyzers and PublicApiAnalyzers 5.6.0 (build-only, `PrivateAssets="all"`, core only). Versions live in `Directory.Packages.props` (Central Package Management).

## Packages and projects

Names are decided (T01.5.3, D-09; `project_decisions.md`, Packaging and versioning); a project is created only when its phase starts. Each project's tests go in `tests/<Project>.Tests/`.

| Name | What it is | Home | Phase |
|---|---|---|---|
| `AmberIndex` | NuGet package: the core (reader, writer, resolver, layers, handles, watcher) and the shared mapping attributes (`AmberIndex.Mapping` namespace) | `src/AmberIndex/` | 01 onward |
| `AmberIndex.Generators` | NuGet analyzer package holding every source generator: object to token, token to class, typed accessors | `src/AmberIndex.Generators/` | 05, 06, 09 (first one creates it) |
| `AmberIndex.Editor.Core` | NuGet package: editor view models, no UI dependency, shared by both editors | `src/AmberIndex.Editor.Core/` | 04 |
| `AmberIndex.Editor.Avalonia` | NuGet package: the Avalonia editor panel for the Gum tool | `src/AmberIndex.Editor.Avalonia/` | 11 |
| `AmberIndex.Editor` | App: the standalone Gum editor's shared UI (never packed) | `apps/AmberIndex.Editor/` | 04 |
| `AmberIndex.Editor.Desktop` | App head: Native AOT desktop build, a release artifact | `apps/AmberIndex.Editor.Desktop/` | 04 |
| `AmberIndex.Editor.Web` | App head: KNI BlazorGL browser build, a release artifact | `apps/AmberIndex.Editor.Web/` | 04 |
| `AmberIndex.Cli` | .NET tool package, command `amberindex`, plus Native AOT binaries as release artifacts | `tools/AmberIndex.Cli/` | 12 |
| `AmberIndex.Benchmarks` | BenchmarkDotNet project, never packed | `benchmarks/AmberIndex.Benchmarks/` | 14 |
| `AmberIndex.WasmBenchmarks` | browser-wasm per-frame read measurement run by Node.js (a `Stopwatch` harness, not in the `.slnx`, never packed; CI publishes and starts it in the browser-wasm job) | `benchmarks/AmberIndex.WasmBenchmarks/` | 14 |
| `AmberIndex.Reflection` | Optional, opt-in NuGet package: reflection-based object-to-token conversion and token-to-class mapping, annotated `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`, not for Native AOT or IL2CPP; the core never references it | `src/AmberIndex.Reflection/` | 20 |

## Unity

- Unity runs .NET code on Mono (JIT) or IL2CPP (ahead-of-time compiled, with managed-code stripping). IL2CPP does not support `System.Reflection.Emit` and strips code reached only by reflection, and several Unity platforms (iOS, WebGL, consoles) are IL2CPP-only, so the library must work under IL2CPP.
- Unity does not include `System.Text.Json`; a Unity project must contain the DLLs listed under *Stack*.
- `FileSystemWatcher` is missing or unreliable on some Unity players (WebGL, mobile, consoles); hot reload there goes through `Reload(layerIndex, stream)`.
- Unity's C# compiler accepts C# 9, which matters only for code a source generator emits into a Unity project.
- The manual Unity smoke check (F16.5) is the procedure in `samples/Unity/README.md` (Editor, Mono and IL2CPP players); the `/release` skill runs it when the `netstandard2.0` build changed. Each run's results are recorded here. It has not been run yet.
- Unity reach is checked by a manual Unity smoke check (Phase 16, F16.5), not by CI.

## DTCG spec

- Implemented spec: [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) (Community Group final report, 2025-10-28).
- The official types are `color`, `dimension`, `fontFamily`, `fontWeight`, `duration`, `cubicBezier` and `number` (spec §8), plus the composite types `strokeStyle`, `border`, `transition`, `shadow`, `gradient` and `typography` (spec §9).
- **The color model** (spec §8.1 defers to the [DTCG Color Module 2025.10](https://www.designtokens.org/tr/2025.10/color/), Community Group final report [CG-FINAL-color-20251028](https://www.w3.org/community/reports/design-tokens/CG-FINAL-color-20251028/)). A `color` `$value` is an object with `colorSpace` (required string), `components` (required array) and the optional `alpha` (a number in [0, 1], "MUST be assumed to be 1" when omitted) and `hex` (§4.1). The Color Module lists fourteen spaces, each with three components (§4.2; brackets inclusive, parentheses exclusive): `srgb`, `srgb-linear`, `display-p3`, `a98-rgb`, `prophoto-rgb`, `rec2020` R, G, B in [0, 1]; `xyz-d65`, `xyz-d50` X, Y, Z in [0, 1]; `hsl` hue [0, 360), saturation and lightness [0, 100]; `hwb` hue [0, 360), whiteness and blackness [0, 100]; `lab` L [0, 100], a and b unbounded; `lch` L [0, 100], chroma [0, ∞), hue [0, 360); `oklab` L [0, 1], a and b unbounded; `oklch` L [0, 1], chroma [0, ∞), hue [0, 360). By deference to CSS Color 4 (§2.1), a hue is an angle in degrees and saturation, lightness, whiteness and blackness are percentages from 0 to 100. Later versions may add spaces (§4.3). Each component is a number or the keyword `none`, allowed in any component, lightness included, meaning "not applicable or not specified" (§4.1.1.1), which is not the same as 0 (a hue of `none` "MAY be rendered differently" from 0); the Color Module gives no conversion rule for `none` and points to CSS Color 4's missing components, which a conversion reads as 0. `hex` is a fallback that "MUST be formatted in 6 digit CSS hex color notation", so transparency lives only in `alpha`. Gamut mapping is non-normative (§5: tools "MAY use the gamut mapping algorithm that best fits the use case"), and the Color Module defines no clipping or other out-of-gamut rule for converting to sRGB. Before 2025.10, drafts wrote colors as a string "containing a hex triplet/quartet including the preceding # character" (such as `"#ff0000"` and `"#00000088"`); 2025.10 has no string form. Spec §6.8 ("SHOULD provide warnings for deprecated patterns") is the basis for warning on it. How AmberIndex reads each of these is in plan/done/phase-10-more-value-types.md, Decisions.
- `boolean` and `string` are **not** DTCG types. They are non-standard extensions some tools add (Terrazzo ships them; DTCG proposal #234 asks for them). Spec §8 says every design token MUST use one of the spec's types.
- AmberIndex resolves only official types. A token of any other type is kept as raw JSON in the default lenient mode and rejected under `Strict`.
- `$deprecated` and `$extensions` are read and exposed but never interpreted.
- The spec sets no limit on file size, nesting depth or alias chain length. AmberIndex's defaults: 16 MB of UTF-8 input (`TokenLoadOptions.MaxFileSize`, `FileTooLarge`), 64 levels of nesting (`NestingTooDeep`, fixed), and 1,024 links of whole-value references (`TokenLoadOptions.MaxAliasChainLength`, `AliasChainTooLong`, held per layer). `$extends` stops at 65,536 inherited tokens and groups plus 64 per written one (`ExtendsTooLarge`, fixed). The token editor (`EditorViewModel.OpenAsync`) opens with `MaxFileSize` raised to 256 MB, since the user chose the file.
- Math expressions are a Tokens Studio extension, not part of the spec, and are not supported.
- The [DTCG Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/) is published by the Design Tokens Community Group and says "This specification is considered stable" (it is not a W3C Standard). It defines sets, modifiers and a `resolutionOrder`: sources are combined in order and the most recent occurrence wins on conflict (§6.2), the result "behaves the same as if it were one source", and aliases "MUST NOT be resolved until" after that merge (§6.3).
- The Resolver Module does not say whether a later source may change a token's `$type`, nor whether an override replaces the whole token or only the members it sets (its Example 16, non-normative, shows a whole-token replacement).
- AmberIndex's override layers follow the Resolver Module's merge rules; reading resolver documents themselves is not in v1 (Phase 17).
- The Format Module says token files are JSON (§4) but never mentions comments or trailing commas in normative text; several of its non-normative examples contain both.
- `$description` is the spec's place for a human note (§5.2.1) and `$extensions` the place for tool or team data (§5.2.3). A group may contain only tokens, groups and `$`-prefixed properties (§6.1), so a plain `"comment": "..."` member in a group is not valid DTCG.
- Prior art: [Terrazzo](https://github.com/terrazzoapp/terrazzo) (JavaScript, MIT, actively maintained) is the reference parser and resolver. FnTools.DesignTokens is the only full .NET implementation; it is F# and AGPL-3.0.
- **DTCG conformance tests.** An official fixture set exists: the DTCG test suite in [design-tokens/community-group `test-suite/`](https://github.com/design-tokens/community-group/tree/main/test-suite) (added September 2026, PR #413), with 220 Format Module 2025.10 fixtures (93 valid, 127 invalid) and 30 Resolver Module fixtures, listed in `manifest.json` files and judged valid or invalid only. Licence: W3C 3-clause BSD for test suites (W3C Software and Document License for reports); vendorable with the notice. Terrazzo (MIT) has spec-area tests written inline in TypeScript (portable as test ideas with attribution) and large real-world token files usable in the round-trip corpus (GitHub Primer and Figma SDS content, MIT upstream). Style Dictionary (Apache-2.0) has no DTCG conformance set. Details: `plan/done/phase-01-appendix/dtcg-conformance-matrix.md`, section T01.1.3. AmberIndex runs the Format fixtures through a token set (`Conformance/FormatSuiteResolutionTests`): all 93 valid ones resolve with no error, 59 invalid ones are rejected under `Strict` for a recorded reason, 67 wait for Phase 10's value validation, and one is a deliberate deviation (`json-pointer-missing-value.json`: a `$ref` to a whole token object reads its value, matrix A07 (3), spec Example 21).

## Vocabulary

- **Token**: a JSON object with `$value`. **Group**: an object without `$value` that nests tokens and groups and can carry `$type`, `$description`, `$extends`, `$root`.
- **Path**: the dot-separated name of a token (`Enemy.Speed`), the same path DTCG aliases use inside braces (`{Enemy.Speed}`).
- **Layer**: one `TokenDocument` in a `TokenSet`'s ordered stack; later layers override earlier ones by path.
- **Handle**: a `TokenHandle<T>` cached reference to one path, updated in place on reload.
- **Raw JSON**: a value kept as its source text because AmberIndex does not resolve its type (not yet, or ever, for non-standard types).
- **Round trip**: load then save with no edits; it must return the exact input bytes.

## Repo and git

- `.gitattributes` normalizes text to LF (`* text=auto eol=lf`) but marks fixtures (`tests/**/fixtures/**`, `tests/**/Fixtures/**`, `*.tokens`, `*.tokens.json`) `-text`, so git never converts their line endings. The owner's machine runs with `core.autocrlf=true`, which would otherwise turn LF fixtures into CRLF on checkout.
- `.gitignore` carries `!tests/AmberIndex.Tests/Fixtures/**/[Pp]ackages/*` because the standard Visual Studio rule `**/[Pp]ackages/*` would otherwise silently drop vendored fixtures whose upstream path starts with `packages/` (Terrazzo); the vendored-fixture tests fail if any file is missing.
- `main` has classic branch protection requiring these 7 status checks, the display names of the `ci.yml` jobs: `Build and test (macos-latest)`, `Build and test (ubuntu-latest)`, `Build and test (windows-latest)`, `Native AOT smoke (linux-x64)`, `Native AOT smoke (osx-arm64)`, `Native AOT smoke (win-x64)`, `browser-wasm publish smoke`. Not strict (a branch need not be up to date with `main`), not enforced for admins, and force pushes and deletion of `main` are disallowed. The docs workflow is not a required check.
- `.claude/settings.json`, `agents/`, `skills/` and `commands/` are committed; `.claude/settings.local.json` and `.claude/worktrees/` are gitignored.

## File Map

| What | Location |
|------|----------|
| Design doc (purpose, requirements, API sketch); Victor's original, not edited | `design-token-library.md` |
| Licence (MIT) | `LICENSE` |
| Plan conventions | `plan/README.md` |
| Plan index and phase status | `plan/master-plan.md` |
| Phase 01 appendices (conformance matrix, object model, public API draft, corpus plan) | `plan/done/phase-01-appendix/` |
| Background research (Unity and `netstandard2.0`, the reader spike) | `plan/research/` |
| Phase doc template | `plan/templates/phase-template.md` |
| Completed phases | `plan/done/` |
| Changelog | `CHANGELOG.md` |
| Logo and icon | `AmberIndex.svg`, `AmberIndex-icon.svg` |
| Agents, skills, commands, shared settings | `.claude/` |
| Solution | `AmberIndex.slnx` |
| Shared build settings, version, package pins | `Directory.Build.props`, `Directory.Packages.props`, `global.json` |
| Core library | `src/AmberIndex/` |
| Reader (loader, tree builder, error collector) and resolver (type determination, alias chains; internal until `TokenSet`) | `src/AmberIndex/Reading/`, `src/AmberIndex/Resolving/` |
| Tests | `tests/AmberIndex.Tests/` |
| Byte-exact fixtures (embedded; `-text` in `.gitattributes`) and the `Fixture` helper | `tests/AmberIndex.Tests/Fixtures/`, `tests/AmberIndex.Tests/Support/Fixture.cs` |
| Corpus-drift guard: SHA-256 manifest of every non-vendored fixture, its reader and comparison, its test, and the script that records new fixtures | `tests/AmberIndex.Tests/Fixtures/fixtures.sha256`, `tests/AmberIndex.Tests/Support/FixtureManifest.cs`, `tests/AmberIndex.Tests/RoundTrip/CorpusDriftTests.cs`, `eng/Update-FixtureManifest.ps1` |
| Vendored external fixtures (DTCG test suite Format 2025.10, Terrazzo real-world files; licence and provenance in each folder's `README.md`) and their upstream blob-id table | `tests/AmberIndex.Tests/Fixtures/dtcg-test-suite/`, `tests/AmberIndex.Tests/Fixtures/terrazzo/`, `tests/AmberIndex.Tests/Support/VendoredFixtures.cs` |
| Test folders by category (round trip, resolution, errors, edits, events, platform, conformance, numbers, robustness) | `tests/AmberIndex.Tests/<Category>/`; convention in `project_rules.md`, Testing |
| Mutation-test engine, seed corpus and harness (F13.3), and the seeded generator they and the number tests share | `tests/AmberIndex.Tests/Support/Mutator.cs`, `MutationCorpus.cs`, `MutationHarness.cs`, `SplitMix64.cs` |
| Editor core (Phase 04: `EditorViewModel` with the tree, selection, details, errors, value edits, the dirty flag and save, `TokenNodeViewModel`, `TokenDetails`, the `IFileAccess` and `IUserPrompt` abstractions, and the internal `FileSystemFileAccess` and `InPlaceFileWriter` (in-place save with a backup) that disk-backed heads reach through `InternalsVisibleTo`; `net10.0`, no UI code, and no platform code beyond internal file-system helpers) and its editor unit tests (which embed Phase 03's `set-*` edit pairs) | `src/AmberIndex.Editor.Core/`, `tests/AmberIndex.Editor.Core.Tests/` |
| Optional reflection package (Phase 20: `TokenReflectionContext` and its internal writer and reader over the shared mapping rules) and its tests (mirrors of the generator test types, compiled by the in-repo generator; the seeded hostile-input test) | `src/AmberIndex.Reflection/`, `tests/AmberIndex.Reflection.Tests/` |
| Native AOT smoke | `tests/AmberIndex.AotSmoke/` |
| browser-wasm publish smoke (not in the `.slnx`) | `tests/AmberIndex.WasmSmoke/` |
| Package spike (Phase 08): the first consumer by package version, run against a fresh pack by its script (not in the `.slnx`; run by CI); the package checks share `eng/LocalPackageFeed.ps1` | `samples/PackageSpike/`, `eng/Test-PackageSpike.ps1`, `eng/LocalPackageFeed.ps1` |
| Generator package check: packs the core and `AmberIndex.Generators`, checks the package layout, and builds and runs a consumer restored from that package alone (not in the `.slnx`; run by CI) | `eng/Test-GeneratorPackage.ps1`, `tests/AmberIndex.Generators.PackageSmoke/` |
| Generator package files and in-repository use: buildTransitive props and targets, the compiler-assembly pattern both share, and the import that runs the generator from source | `src/AmberIndex.Generators/buildTransitive/`, `src/AmberIndex.Generators/AnalyzerDependencies.props`, `eng/AmberIndex.Generators.InRepo.targets` |
| Benchmarks (BenchmarkDotNet, in the `.slnx`, skipped by `dotnet test`; run commands and recorded results in its README); the regression check compares a run with a recorded baseline, run by the manual Benchmarks workflow and the `/release` skill | `benchmarks/AmberIndex.Benchmarks/`, `benchmarks/README.md`, `benchmarks/regression-baseline.json`, `eng/Test-BenchmarkRegression.ps1`, `.github/workflows/benchmarks.yml` |
| browser-wasm per-frame measurement (T14.1.2; not in the `.slnx`; interpreter and WebAssembly AOT builds run under Node.js, commands and numbers in `benchmarks/README.md`; it uses internals through `InternalsVisibleTo` for the shared synthetic file generator) | `benchmarks/AmberIndex.WasmBenchmarks/` |
| CI and release (the .NET SDK and NuGet cache setup is one composite action; the docs build is its own path-filtered workflow; the release workflow is run by hand, see the `/release` skill) | `.github/workflows/ci.yml`, `.github/workflows/docs.yml`, `.github/workflows/release.yml`, `.github/actions/setup-dotnet-cached/` |
| Build and CI scripts (package dependency check) | `eng/` |
| Later packages and projects (reserved; created when their phase starts) | `src/AmberIndex.<Area>/`, `apps/`, `tools/`, `tests/<Project>.Tests/`; names in *Packages and projects* |
| Samples (in `AmberIndex.slnx`; the console sample's output is checked in CI against `expected-output.txt`; the KNI desktop sample is in `apps/samples/KniDesktop`, built with the editor solution; `samples/Unity/` holds the manual Unity smoke procedure, not a project; reserved: the KNI web sample) | `samples/`, `samples/Console/`, `samples/Unity/README.md`, `samples/README.md`, `apps/samples/KniDesktop/` |
| Docs site (docfx; API reference generated from the `net10.0` XML doc comments of the core and `AmberIndex.Reflection` into the gitignored `docs/api/*.yml`, output in the gitignored `docs/_site/`; docfx is a local tool in `.config/dotnet-tools.json`; built by `.github/workflows/docs.yml`, not deployed until GitHub Pages is enabled) | `docs/docfx.json`, `docs/toc.yml`, `docs/index.md` |
