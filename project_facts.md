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
- Status: Phase 01 (Design) in progress; the solution scaffold exists (see File Map) but no product code yet.
- License: MIT, in [LICENSE](LICENSE) at the repo root (copyright Jeremy Swartwood). The sibling projects are MIT too.
- NuGet package ID and root namespace: `AmberIndex` (the core package). The editor-panel and source-generator packages have no names yet (T01.5.3, D-09); `AmberIndex.Generators` in the plan is a working name.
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
- The only allowed package dependency of the core is `System.Text.Json`, on `netstandard2.0` only (it is in-box on `net10.0`). On `netstandard2.0` it brings its own dependency DLLs (`System.Memory`, `System.Buffers`, `System.Runtime.CompilerServices.Unsafe`, `System.Text.Encodings.Web` and others, depending on the version).
- Library code uses a modern C# `LangVersion` on every target; only source-generator output is limited by the consumer's language version.
- Testing is xUnit v3 + Shouldly in Microsoft.Testing.Platform mode: pass projects as `dotnet test --project <csproj>` or `--solution <sln>`; VSTest flags such as `--logger` do not exist there.
- Tests run on `net10.0` and `net48`. The `net48` target is the `netstandard2.0` host: it consumes the core's `netstandard2.0` asset, and its `AmberIndexUseNetStandardAssets` target swaps System.Text.Json and its dependency closure to their `lib/netstandard2.0` builds (NuGet would pick `lib/net462`; Unity uses `netstandard2.0`). `TargetAssetTests` asserts this at run time. The `net48` target is added only on Windows by default (`-p:AmberIndexNetFrameworkHost=true|false` overrides).
- Pinned: SDK 10.0.100 (`global.json`, rollForward `latestFeature`, Microsoft.Testing.Platform runner); System.Text.Json 11.0.0; xunit.v3 4.0.3; Shouldly 4.3.0. Versions live in `Directory.Packages.props` (Central Package Management).

## Unity

- Unity runs .NET code on Mono (JIT) or IL2CPP (ahead-of-time compiled, with managed-code stripping). IL2CPP does not support `System.Reflection.Emit` and strips code reached only by reflection, and several Unity platforms (iOS, WebGL, consoles) are IL2CPP-only, so the library must work under IL2CPP.
- Unity does not include `System.Text.Json`; a Unity project must contain the package DLL and its `netstandard2.0` dependencies.
- `FileSystemWatcher` is missing or unreliable on some Unity players (WebGL, mobile, consoles); hot reload there goes through `Reload(layerIndex, stream)`.
- Unity's C# compiler accepts C# 9, which matters only for code a source generator emits into a Unity project.
- Unity reach is checked by a manual Unity smoke check (Phase 16, F16.5), not by CI.

## DTCG spec

- Implemented spec: [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) (Community Group final report, 2025-10-28).
- The official types are `color`, `dimension`, `fontFamily`, `fontWeight`, `duration`, `cubicBezier` and `number` (spec §8), plus the composite types `strokeStyle`, `border`, `transition`, `shadow`, `gradient` and `typography` (spec §9).
- `boolean` and `string` are **not** DTCG types. They are non-standard extensions some tools add (Terrazzo ships them; DTCG proposal #234 asks for them). Spec §8 says every design token MUST use one of the spec's types.
- AmberIndex resolves only official types. A token of any other type is kept as raw JSON in the default lenient mode and rejected under `Strict`.
- `$deprecated` and `$extensions` are read and exposed but never interpreted.
- Math expressions are a Tokens Studio extension, not part of the spec, and are not supported.
- The [DTCG Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/) is published by the Design Tokens Community Group and says "This specification is considered stable" (it is not a W3C Standard). It defines sets, modifiers and a `resolutionOrder`: sources are combined in order and the most recent occurrence wins on conflict (§6.2), the result "behaves the same as if it were one source", and aliases "MUST NOT be resolved until" after that merge (§6.3).
- The Resolver Module does not say whether a later source may change a token's `$type`, nor whether an override replaces the whole token or only the members it sets (its Example 16, non-normative, shows a whole-token replacement).
- AmberIndex's override layers follow the Resolver Module's merge rules; reading resolver documents themselves is not in v1 (Phase 17).
- The Format Module says token files are JSON (§4) but never mentions comments or trailing commas in normative text; several of its non-normative examples contain both.
- `$description` is the spec's place for a human note (§5.2.1) and `$extensions` the place for tool or team data (§5.2.3). A group may contain only tokens, groups and `$`-prefixed properties (§6.1), so a plain `"comment": "..."` member in a group is not valid DTCG.
- Prior art: [Terrazzo](https://github.com/terrazzoapp/terrazzo) (JavaScript, MIT, actively maintained) is the reference parser and resolver. FnTools.DesignTokens is the only full .NET implementation; it is F# and AGPL-3.0.
- **DTCG conformance tests.** An official fixture set exists: the DTCG test suite in [design-tokens/community-group `test-suite/`](https://github.com/design-tokens/community-group/tree/main/test-suite) (added September 2026, PR #413), with 220 Format Module 2025.10 fixtures (93 valid, 127 invalid) and 30 Resolver Module fixtures, listed in `manifest.json` files and judged valid or invalid only. Licence: W3C 3-clause BSD for test suites (W3C Software and Document License for reports); vendorable with the notice. Terrazzo (MIT) has spec-area tests written inline in TypeScript (portable as test ideas with attribution) and large real-world token files usable in the round-trip corpus (GitHub Primer and Figma SDS content, MIT upstream). Style Dictionary (Apache-2.0) has no DTCG conformance set. Details: `plan/phase-01-appendix/dtcg-conformance-matrix.md`, section T01.1.3.

## Vocabulary

- **Token**: a JSON object with `$value`. **Group**: an object without `$value` that nests tokens and groups and can carry `$type`, `$description`, `$extends`, `$root`.
- **Path**: the dot-separated name of a token (`Enemy.Speed`), the same path DTCG aliases use inside braces (`{Enemy.Speed}`).
- **Layer**: one `TokenDocument` in a `TokenSet`'s ordered stack; later layers override earlier ones by path.
- **Handle**: a `TokenHandle<T>` cached reference to one path, updated in place on reload.
- **Raw JSON**: a value kept as its source text because AmberIndex does not resolve its type (not yet, or ever, for non-standard types).
- **Round trip**: load then save with no edits; it must return the exact input bytes.

## Repo and git

- `.gitattributes` normalizes text to LF (`* text=auto eol=lf`) but marks fixtures (`tests/**/fixtures/**`, `tests/**/Fixtures/**`, `*.tokens`, `*.tokens.json`) `-text`, so git never converts their line endings. The owner's machine runs with `core.autocrlf=true`, which would otherwise turn LF fixtures into CRLF on checkout.
- `.claude/settings.json`, `agents/`, `skills/` and `commands/` are committed; `.claude/settings.local.json` and `.claude/worktrees/` are gitignored.

## File Map

| What | Location |
|------|----------|
| Design doc (purpose, requirements, API sketch); Victor's original, not edited | `design-token-library.md` |
| Licence (MIT) | `LICENSE` |
| Plan conventions | `plan/README.md` |
| Plan index and phase status | `plan/master-plan.md` |
| Phase doc template | `plan/templates/phase-template.md` |
| Completed phases | `plan/done/` |
| Changelog | `CHANGELOG.md` |
| Logo and icon | `AmberIndex.svg`, `AmberIndex-icon.svg` |
| Agents, skills, commands, shared settings | `.claude/` |
| Solution | `AmberIndex.slnx` |
| Shared build settings, version, package pins | `Directory.Build.props`, `Directory.Packages.props`, `global.json` |
| Core library | `src/AmberIndex/` |
| Tests | `tests/AmberIndex.Tests/` |
| Byte-exact fixtures (embedded; `-text` in `.gitattributes`) and the `Fixture` helper | `tests/AmberIndex.Tests/Fixtures/`, `tests/AmberIndex.Tests/Support/Fixture.cs` |
| Native AOT smoke | `tests/AmberIndex.AotSmoke/` |
| CI | `.github/workflows/ci.yml` |
