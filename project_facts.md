# Project Facts

Source of truth for statements about the project. One short fact per line. Update in place; delete facts that become false. No status counts or inventories that drift.

## Why AmberIndex exists

- One value in a standards-based (DTCG) token file can drive behavior in several systems and consumer projects at once; AmberIndex is the shared, standards-following source of truth they all read.
- The owner's example: one water "submersion" `number` token sets ShadowDusk's water-reflection shader parameter, the resistance a character moves with, and the AnimationEditor's switch to the swimming animation (a number threshold, to stay within the official types).
- Intended readers: ShadowDusk, KernSmith, Gum, FlatRedBall (FRB), FlatRedBall 2 (FRB2) and the AnimationEditor. Nobody knows yet which values each will read; the library assumes no fixed set.

## Identity

- The library is **AmberIndex** (capital A, capital I); the name answers the design doc's "Library name" open question.
- Owner and author: Jeremy Swartwood (GitHub `kaltinril`). The design doc, [design-token-library.md](design-token-library.md), is by Victor Chelaru (`vchelaru`, author of Gum and FlatRedBall); it is his original and is not edited, overrides live in `project_decisions.md`.
- Remote `origin`: `https://github.com/kaltinril/AmberIndex.git`. Licence: MIT ([LICENSE](LICENSE), copyright Jeremy Swartwood), like the sibling projects.
- Package ID and root namespace: `AmberIndex`. Version source of truth: `<Version>` in `Directory.Build.props`, the version the build stamps, currently `0.2.0`. The latest on nuget.org is `0.1.0-preview.2` (published 2026-12-02), alongside `0.1.0-preview.1`. Phase status is in `plan/master-plan.md`.

## Consumers

- Every consumer references AmberIndex as a NuGet package; a project reference or a local feed only during development.
- FRB2 AnimationEditor: parse, resolve, per-token errors, a token list for a picker, reload on change. Victor owns its adoption and switches it himself, later; its parser lives in the FlatRedBall2 repo, and `.achx` references (`{Boss:Shubby.Eye.SpreadRight}`), file aliases, re-baking, locks and paste mapping stay there.
- Gum tool: the same plus an embedded editor panel. FRB2 game runtimes (desktop, mobile, web): loading from a stream, per-frame reads by path, hot reload. FlatRedBall editor: parse and resolve. ShadowDusk and KernSmith: intended consumers whose needs the design doc does not list. Unity: the reason `netstandard2.0` exists (Mono and IL2CPP).

## Stack

- C#, `netstandard2.0;net10.0` (the design doc's `net8.0` became `net10.0`: .NET 8 left support on 2026-11-10). `IsAotCompatible` applies to `net10.0`; `netstandard2.0` cannot declare it.
- The core's only package dependency is `System.Text.Json` 10.0.15, on `netstandard2.0` only. Its closure is nine DLLs, about 1.28 MiB: `System.Text.Json`, `Microsoft.Bcl.AsyncInterfaces`, `System.IO.Pipelines`, `System.Text.Encodings.Web` (all 10.0.15), `System.Memory` 4.6.3, `System.Numerics.Vectors` 4.6.1, `System.Buffers` 4.6.1, `System.Threading.Tasks.Extensions` 4.6.3, `System.Runtime.CompilerServices.Unsafe` 6.1.2 (`plan/research/netstandard2-unity.md`, section 1). `net8.0` and `net9.0` consumers get this asset; 11.0.0 would fail them under warnings as errors, so `eng/Test-PackageDependencies.ps1` rejects a dependency above major 10 and `TargetAssetTests` asserts the `net48` host runs 10.0.
- A Unity 2021.2+ consumer ships five of those DLLs, about 0.93 MiB: `System.Text.Json`, `System.Text.Encodings.Web`, `System.IO.Pipelines`, `Microsoft.Bcl.AsyncInterfaces` (its `netstandard2.1` build) and `System.Runtime.CompilerServices.Unsafe`; the other four are in Unity's .NET Standard 2.1 profile and a second copy breaks compilation. Unity 2021.1 and older need all nine. A project keeps exactly one `System.Runtime.CompilerServices.Unsafe.dll` (some Unity packages ship their own).
- Library code uses a modern C# `LangVersion` on every target; only source-generator output is limited by the consumer's language version.
- Tests: xUnit v3 + Shouldly in Microsoft.Testing.Platform mode (`--project`/`--solution`; no VSTest flags such as `--logger`), on `net10.0` and `net48`. `net48` is the `netstandard2.0` host: `AmberIndexUseNetStandardAssets` swaps `System.Text.Json` and its closure to their `lib/netstandard2.0` builds (NuGet would pick `lib/net462`), asserted by `TargetAssetTests`; the benchmark project does the same except `System.Buffers`. `net48` is added only on Windows by default (`-p:AmberIndexNetFrameworkHost=true|false` overrides).
- Pinned: SDK 10.0.100 (`global.json`, rollForward `latestFeature`); System.Text.Json 10.0.15 (the generator bundles 11.0.0 beside its Roslyn 4.4 build); xunit.v3 4.0.3; Shouldly 4.3.0; BenchmarkDotNet 0.15.8; BannedApiAnalyzers and PublicApiAnalyzers 5.6.0 (build-only; BannedApiAnalyzers in the core, PublicApiAnalyzers in the core and AmberIndex.Reflection). Versions live in `Directory.Packages.props`.

## Packages and projects

Names are decided (D-09); a project is created when its phase starts; its tests go in `tests/<Project>.Tests/`.

| Name | What it is | Home | Phase |
|---|---|---|---|
| `AmberIndex` | NuGet: the core and the mapping attributes (`AmberIndex.Mapping`) | `src/AmberIndex/` | 01 onward |
| `AmberIndex.Generators` | NuGet analyzer package: object to token, token to class and typed-accessor generators | `src/AmberIndex.Generators/` | 05, 06, 09 |
| `AmberIndex.Editor.Core` | Library (`net10.0`), not packed: editor view models, no UI dependency, shared by both editors | `src/AmberIndex.Editor.Core/` | 04 |
| `AmberIndex.Editor.Avalonia` | NuGet: the Avalonia editor panel for the Gum tool | `src/AmberIndex.Editor.Avalonia/` | 11 |
| `AmberIndex.Editor`, `.Desktop`, `.Web` | App: the standalone editor's shared UI, its Native AOT desktop head (zipped per RID on the GitHub Release, `AmberIndex.Editor-<version>-<rid>.zip`) and its KNI BlazorGL head (blocked upstream); never packed | `apps/` | 04 |
| `AmberIndex.Cli` | NuGet: the framework-dependent .NET tool, command `amberindex` (`net10.0`, `PublishAot` in the csproj), plus Native AOT zips on the GitHub Release (`amberindex-<version>-<rid>.zip`). Its tests, `tests/AmberIndex.Cli.Tests/`, are in the `.slnx` | `tools/AmberIndex.Cli/` | 12 |
| `AmberIndex.Benchmarks`, `AmberIndex.WasmBenchmarks` | BenchmarkDotNet project (in the `.slnx`, never packed); browser-wasm per-frame measurement under Node.js (not in the `.slnx`; CI publishes and starts it) | `benchmarks/` | 14 |
| `AmberIndex.Reflection` | Optional, opt-in NuGet: reflection-based conversion and mapping, not for Native AOT or IL2CPP; the core never references it | `src/AmberIndex.Reflection/` | 20 |

## Unity

- Unity runs .NET on Mono (JIT) or IL2CPP (ahead of time, with managed-code stripping: no `Reflection.Emit`, reflection-only code stripped); iOS, WebGL and consoles are IL2CPP-only.
- Unity does not include `System.Text.Json`; a project copies the DLLs under *Stack*. `FileSystemWatcher` is missing or unreliable on some players (WebGL, mobile, consoles), so hot reload there is `Reload(layerIndex, stream)`. Unity's compiler accepts C# 9 (generator output only).
- Unity reach is a manual smoke, not CI: procedure `samples/Unity/README.md`, ready project `samples/Unity/SmokeProject` (Editor, Mono and IL2CPP players; F16.5). **It has never run.** Unity 2022.3.5f1 is installed on the owner's machine (`C:\Program Files\Unity\Hub\Editor\2022.3.5f1`), but the Unity Hub is not logged in, so the Editor cannot run in batch mode. Unblock: log in to the Hub, run the smoke, record each run here (Unity version, backend, stripping level, problems and fixes), then put the Unity step back into the `/release` skill.

## DTCG spec

- Implemented: [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) (final report, 2025-10-28). Official types: `color`, `dimension`, `fontFamily`, `fontWeight`, `duration`, `cubicBezier`, `number` (§8) and the composites `strokeStyle`, `border`, `transition`, `shadow`, `gradient`, `typography` (§9). `boolean` and `string` are not DTCG types (Terrazzo ships them; DTCG proposal #234 asks for them); §8 says every token MUST use one of the spec's types.
- Colors follow the [DTCG Color Module 2025.10](https://www.designtokens.org/tr/2025.10/color/) ([CG-FINAL-color-20251028](https://www.w3.org/community/reports/design-tokens/CG-FINAL-color-20251028/)): `colorSpace`, `components`, optional `alpha` (assumed 1) and a 6-digit `hex` fallback; fourteen spaces, three components each; `none` allowed in any component (not the same as 0); gamut mapping non-normative (§5); later versions may add spaces (§4.3). Pre-2025.10 drafts wrote colors as hex strings; §6.8 is the basis for warning on them. How AmberIndex reads each: `plan/done/phase-10-more-value-types.md`, Decisions.
- `$deprecated` and `$extensions` are read and exposed, never interpreted. Math expressions (Tokens Studio) are not in the spec and not supported.
- The spec sets no limit on file size, nesting depth or alias chain length. Defaults: 16 MB of UTF-8 (`TokenLoadOptions.MaxFileSize`, `FileTooLarge`), 64 nesting levels (`NestingTooDeep`, fixed), 1,024 whole-value reference links (`MaxAliasChainLength`, `AliasChainTooLong`, per layer); `$extends` stops at 65,536 inherited tokens and groups plus 64 per written one (`ExtendsTooLarge`, fixed). The editor opens with `MaxFileSize` raised to 256 MB.
- The [DTCG Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/) calls itself stable (not a W3C Standard): sources combine in order, the most recent wins on conflict (§6.2), the result behaves as one source, aliases resolve only after the merge (§6.3). It does not say whether a later source may change a `$type` or whether an override replaces a whole token (its non-normative Example 16 shows whole-token replacement). Reading resolver documents is Phase 17.
- The Format Module calls token files JSON (§4) and never mentions comments or trailing commas normatively; several non-normative examples contain both. `$description` is for a human note (§5.2.1), `$extensions` for tool data (§5.2.3); a group holds only tokens, groups and `$` properties (§6.1), so a plain `"comment"` member is not valid DTCG.
- Prior art: [Terrazzo](https://github.com/terrazzoapp/terrazzo) (JavaScript, MIT) is the reference parser and resolver. FnTools.DesignTokens is the only full .NET implementation; F# and AGPL-3.0.
- Conformance: the DTCG test suite ([design-tokens/community-group `test-suite/`](https://github.com/design-tokens/community-group/tree/main/test-suite); W3C 3-clause BSD) is vendored; `Conformance/FormatSuiteResolutionTests` resolves every valid Format fixture without error and records each invalid one's outcome (rejected under `Strict`, or a listed deviation such as `json-pointer-missing-value.json`, matrix A07). Terrazzo's real-world files (GitHub Primer, Figma SDS; MIT) are in the round-trip corpus. Details: `plan/done/phase-01-appendix/dtcg-conformance-matrix.md`.

## Vocabulary

- **Token**: a JSON object with `$value`. **Group**: an object without `$value` that nests tokens and groups and can carry `$type`, `$description`, `$extends`, `$root`. **Path**: the dot-separated name of a token (`Enemy.Speed`), the same path aliases use inside braces.
- **Layer**: one `TokenDocument` in a `TokenSet`'s ordered stack; later layers override earlier ones by path. **Handle**: a `TokenHandle<T>` cached reference to one path, updated in place on reload. **Raw JSON**: a value kept as its source text because its type is not resolved. **Round trip**: load then save with no edits; it must return the exact input bytes.

## Repo and git

- `.gitattributes` normalizes text to LF but marks fixtures (`tests/**/[Ff]ixtures/**`, `*.tokens`, `*.tokens.json`) `-text`; the owner's machine runs `core.autocrlf=true`. `.gitignore` carries `!tests/AmberIndex.Tests/Fixtures/**/[Pp]ackages/*` because the Visual Studio rule `**/[Pp]ackages/*` would drop vendored Terrazzo fixtures.
- Branches: feature branches PR into `develop`; `develop` PRs into `main`. The full CI matrix (`ci.yml`, which calls `binaries.yml`; `docs.yml` and `editor.yml` on their paths) runs on pull requests into `main` and pushes to `main`. A pull request into `develop` runs `develop.yml` alone (job `Build and test (develop)`: ubuntu-latest, restore, build, `dotnet test --solution AmberIndex.slnx`); nothing runs on a plain push to `develop`. The Benchmarks and Release workflows are manual.
- `main` has classic branch protection requiring these 16 status checks, the job display names. From `ci.yml`: `Build and test (macos-latest)`, `Build and test (ubuntu-latest)`, `Build and test (windows-latest)`, `Native AOT smoke (linux-x64)`, `Native AOT smoke (osx-arm64)`, `Native AOT smoke (win-x64)`, `browser-wasm publish smoke`, and the CLI's (Q34) `CLI tool package (macos-latest)`, `CLI tool package (ubuntu-latest)`, `CLI tool package (windows-latest)`. From `binaries.yml`, called by `ci.yml`: `Binaries / CLI Native AOT (<rid>)` and `Binaries / Editor Native AOT (<rid>)` for `linux-x64`, `osx-arm64` and `win-x64` (added 2026-12-02 after PR #70 reported them green). Not strict, not enforced for admins; force pushes and deletion of `main` are disallowed. The docs, editor and develop workflows are not required checks.
- Release files (Q35): every package, editor zip and `amberindex` zip comes only from `release.yml`'s run on GitHub Actions, never a local machine; the release job attests the zips and the `AmberIndex.Cli` package with GitHub build provenance (`gh attestation verify <file> --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main`) and attaches the zips and `SHA256SUMS.txt` to the GitHub Release. Nothing is code-signed yet, so Windows SmartScreen and macOS Gatekeeper warn about the binaries.
- `.claude/settings.json`, `agents/`, `skills/` and `commands/` are committed; `.claude/settings.local.json` and `.claude/worktrees/` are gitignored.

## File Map

Only what a directory listing would not tell.

| What | Location |
|------|----------|
| Plan conventions, index, template, research, archived phases | `plan/README.md`, `plan/master-plan.md`, `plan/templates/`, `plan/research/`, `plan/done/` |
| Corpus-drift manifest, its test and recording script; vendored fixtures and their blob-id table; mutation harness and seeded generator | `tests/AmberIndex.Tests/Fixtures/fixtures.sha256`, `RoundTrip/CorpusDriftTests.cs`, `eng/Update-FixtureManifest.ps1`; `Fixtures/dtcg-test-suite/`, `Fixtures/terrazzo/`, `Support/VendoredFixtures.cs`; `Support/MutationHarness.cs`, `Support/SplitMix64.cs` |
| Editor core (`EditorViewModel`, `IFileAccess`, `IUserPrompt`, internal `InPlaceFileWriter` reached through `InternalsVisibleTo`) | `src/AmberIndex.Editor.Core/` |
| Native AOT smoke; browser-wasm publish smoke (not in the `.slnx`) | `tests/AmberIndex.AotSmoke/`, `tests/AmberIndex.WasmSmoke/` |
| CLI entry point (`CliApp.Run` with injected writers and `IFileSource`, which reads, writes and lists files; the disk writes through the editor core's `InPlaceFileWriter`, compiled in by link) and its in-memory test files; the CLI article's checked outputs | `tools/AmberIndex.Cli/CliApp.cs`, `tests/AmberIndex.Cli.Tests/Support/`; `tests/AmberIndex.Cli.Tests/CliArticleTests.cs` |
| Package spike and the local-feed helper; generator package check and its consumer; generator buildTransitive files and in-repo import | `samples/PackageSpike/`, `eng/Test-PackageSpike.ps1`, `eng/LocalPackageFeed.ps1`; `eng/Test-GeneratorPackage.ps1`, `tests/AmberIndex.Generators.PackageSmoke/`; `src/AmberIndex.Generators/buildTransitive/`, `eng/AmberIndex.Generators.InRepo.targets` |
| Benchmark commands and recorded results; the allocation baseline and its check (a `/release` step, also on demand) | `benchmarks/README.md`, `benchmarks/regression-baseline.json`, `eng/Test-BenchmarkRegression.ps1`, `.github/workflows/benchmarks.yml` |
| CI (full matrix; light develop job; path-filtered docs and editor workflows), the reusable Native AOT zips workflow (called by `ci.yml` and `release.yml`), the composite SDK-and-cache action, the manual release workflow, the package dependency check, the tool package install check | `.github/workflows/ci.yml`, `develop.yml`, `docs.yml`, `editor.yml`, `binaries.yml`, `release.yml`, `.github/actions/setup-dotnet-cached/`, `eng/Test-PackageDependencies.ps1`, `eng/Test-ToolPackage.ps1` |
| Samples (console output checked in CI; KNI desktop sample built with the editor solution; the manual Unity smoke) | `samples/Console/`, `apps/samples/KniDesktop/`, `samples/Unity/` |
| Docs site (docfx local tool; API reference generated into gitignored `docs/api/*.yml`, output in gitignored `docs/_site/`; deployed to GitHub Pages on pushes to `main`) | `docs/docfx.json`, `docs/toc.yml`, `docs/articles/` |
