# Phase 08: First prerelease and consumer adoption

> **Status**: Done except owner items: the Gum list for Victor (T08.3.2) and the owner-directed Gum, FRB2 runtime and FlatRedBall editor spikes (T08.3.1, T08.4.1, T08.4.2)

**Goal:** The first AmberIndex prerelease is on nuget.org and a sample or consumer spike uses it as a package; one token value is shown driving several consumers at once; and the Gum tool, the FRB2 runtimes, the FlatRedBall editor, ShadowDusk and KernSmith each have a proven path to adopt it. Victor owns the AnimationEditor's adoption.

**Design doc:** Requirements table (every consumer row); Purpose ("so the AnimationEditor, Gum, FRB2 game runtimes and the FRB editor all agree on what a token file means"); Migration (overridden: Victor adopts the library in the AnimationEditor himself; see `project_decisions.md`, Migration and consumers).

**Depends on:** Phase 02 (read and resolve), Phase 03 value edits (F03.1 to F03.4), Phase 07 (reload on change), Phase 16 (a prerelease package the consumers can reference).

**Can run in parallel with:** Phases 04, 05, 06, 09, 10 (none of them block the first prerelease).

**Why an extra phase:** AmberIndex exists so that **one value in a standards-based token file can drive behavior across several systems and consumer projects at once** (the owner's example: one water "submersion" value sets ShadowDusk's reflection shader parameter, a character's movement resistance and the AnimationEditor's switch to the swimming animation). That promise is only real once consumers can reference a published package and read the same file. The project rules also require proving changes on consumers' real files.

## Scope

- The first prerelease NuGet package and a sample or consumer spike that references it as a package.
- One end-to-end demonstration of a single value driving several consumers.
- Adoption guides and spikes for the Gum tool and runtimes, the FRB2 runtimes (desktop, mobile, web), the FlatRedBall editor, and a fit evaluation for ShadowDusk and KernSmith.
- Every consumer references AmberIndex as a NuGet package; a local project reference or a local package feed is fine during development.

### Out of scope

- **The AnimationEditor switch-over and parity work.** Victor owns the AnimationEditor's adoption and will switch it himself, later, in the FlatRedBall2 repo where its parser lives. Informational only: the design doc's *Migration* section lists what moves into the library and what stays in the AnimationEditor, and Phase 15 can supply a migration note if he wants one.
- Integration packages per engine (MonoGame, KNI, FRB, Gum). The core needs none: loading through `TitleContainer.OpenStream` is one call. Samples in Phase 15 show it instead. Revisit only if a consumer shows repeated glue code.
- The Gum tool's embedded editor panel (Phase 11).
- Changing any consumer's content-file conventions (design non-goal).

## Features

### F08.6 First prerelease package and consumer spike

The first milestone of the whole plan.

- [x] T08.6.1 Write the failing check first (platforms): a spike project under `samples/` (or a consumer branch, owner-directed) that references AmberIndex **by package version from a local feed**, not by project reference, loads a base and `Hard.tokens.json` from streams, reads handles and reloads one layer. **Accept:** red until the package exists; green against a locally packed `.nupkg`.
- [x] T08.6.2 Publish `0.1.0-preview` through Phase 16's release workflow and switch the spike to the nuget.org prerelease. **Accept:** the spike restores from nuget.org and runs; the version is recorded in `CHANGELOG.md`. Done: `0.1.0-preview.1` published to nuget.org on 2026-12-01 by `release.yml`; clean `net10.0` and `net8.0` console projects restored it from nuget.org and loaded, resolved, edited and saved a token file. `samples/PackageSpike` keeps its local feed so it tests the current code.
- [x] T08.6.3 Hand Victor an informational adoption note for the AnimationEditor: package ID and version, the API that covers parse, resolve, per-token errors, the picker list and reload, and the design doc's list of what stays in the AnimationEditor. **Accept:** note delivered; no AnimationEditor change is made from this plan. Done (2026-12-01): the owner sent Victor `dotnet add package AmberIndex --prerelease`; he works from the repository and its docs.

### F08.7 One value, several consumers

- [x] T08.7.1 Write the failing test (change events) for the owner's example: one token file holds `Water.Submersion` as a `number`; three independent stand-in consumers each hold a handle on it (a shader parameter, a movement-resistance factor, and an animation selector that switches to "swim" when the value crosses a number threshold); a reload that changes the value updates all three, and each reacts exactly once. Official DTCG types only (the threshold is a `number`, not a string). **Accept:** red, then green; the test doubles as the Phase 15 sample for the "why".
- [x] T08.7.2 Keep a shared-value inventory in `plan/phase-08-appendix/shared-values.md`: which token paths each consumer reads, filled in only as consumers actually adopt (nobody yet knows which values each one will use). **Accept:** the file exists and assumes nothing a consumer has not stated.

### F08.3 Gum adoption path

- [ ] T08.3.1 Write a spike (in a branch, owner-directed) that loads a token file in a Gum runtime project through the AmberIndex package and binds a value with a handle. **Accept:** spike runs on MonoGame desktop and KNI web; findings recorded.
- [ ] T08.3.2 List what the Gum tool needs beyond the core (the editor panel: Phase 11; token references in Gum projects: Gum's own convention). **Accept:** list handed to Victor.

### F08.4 FRB2 runtime and FlatRedBall editor adoption path

- [ ] T08.4.1 Write a runtime spike: load base and `Hard.tokens.json` from `TitleContainer`, read handles per frame, hot reload on desktop through the watcher and on web through `Reload`. **Accept:** runs on desktop and web; per-frame read cost measured (Phase 14 baseline).
- [ ] T08.4.2 Write a FlatRedBall editor parse-and-resolve spike. **Accept:** loads the editor's token files without errors, or the errors are real.

### F08.5 Owner's projects fit evaluation

- [x] T08.5.1 Evaluate where ShadowDusk and KernSmith would read tokens (for example ShadowDusk's water and lighting shader parameters, KernSmith's UI theme or generation presets) and whether any need differs from the design doc. **Accept:** a short note in this phase's Decisions or Open questions, and any concrete paths added to the shared-value inventory (T08.7.2); no code unless the owner asks.

## Done when

- `0.1.0-preview` is on nuget.org and a sample or consumer spike uses it as a package.
- The one-value-several-consumers test is green.
- Gum and FRB2 have working spikes and a written adoption path; Victor has the AnimationEditor adoption note.

## Decisions

- Dropped F08.1 (parity with the current AnimationEditor parser, T08.1.1 to T08.1.3) and F08.2 (AnimationEditor switch, T08.2.1 to T08.2.4): Victor owns the AnimationEditor's adoption and said the switch is not needed from us. The first milestone is now the first prerelease plus a spike (F08.6).
- Chose samples over engine integration packages, because the core's Stream/string input already covers `TitleContainer`, and the design doc keeps the core dependency-free with only heavy pieces in their own packages.
- T08.6.1: the spike is `samples/PackageSpike`, outside `AmberIndex.slnx`, referencing `AmberIndex` by version (`$(Version)`, central package management off for this one project, since the version is the repository's own). `eng/Test-PackageSpike.ps1` packs the core into a temporary feed and restores the spike from that feed alone, under a NuGet config of its own (so the machine's sources and package source mapping play no part) and into a temporary packages folder (so an earlier pack of the same version is never reused); CI runs it on Linux. Red: restoring the spike from a feed without the package fails with NU1101; green: against a fresh pack it prints "Package spike OK". It reads the console sample's `base.tokens.json` and `hard.tokens.json` (linked, not copied) through `File.OpenRead` streams, since a game's `TitleContainer` or HTTP stream needs the same `TokenDocument.Load(Stream)` call. The script shares `eng/LocalPackageFeed.ps1` with `eng/Test-GeneratorPackage.ps1`. T08.6.2 switches the spike to nuget.org once the owner publishes `0.1.0-preview`.
- T08.6.3: the informational note for Victor is `docs/articles/animation-editor.md` (what AmberIndex takes over, what stays in the AnimationEditor, behavior to check, trying a local pack); handing it over, with the published version, is the owner's.
- T08.7.1: `tests/AmberIndex.Tests/Events/OneValueSeveralConsumersTests.cs`: three stand-in consumers each hold their own handle on `Water.Submersion` (a shader parameter, a movement-resistance factor, an animation selector that compares with the `Water.SwimThreshold` number); a reload that changes the value reaches each exactly once, and one that changes no resolved value reaches none. It passed when first run, because Phase 07 already delivered the behavior it pins. The docs article `docs/articles/one-value-many-systems.md` is the Phase 15 sample for the "why".
- T08.7.2: `plan/phase-08-appendix/shared-values.md` exists with no rows: no consumer has adopted yet.
- F08.3, F08.4, F08.5: `plan/phase-08-appendix/adoption-paths.md` records each consumer's path, checked against the AmberIndex API and against each consumer's repository at a named commit. Facts that shape the open items: FlatRedBall2's runtimes read only the baked values of token bindings today; the FlatRedBall editor and Gum repositories hold no token files; ShadowDusk is a shader compiler with no run-time parameters of its own, so its users' games are the consumers; KernSmith's UI palette and generation presets are candidate `color` and `number` tokens. T08.5.1 is that note: no consumer needs anything beyond the design doc. T08.3.2's list is written there; handing it to Victor is the owner's.

## Open questions

- [x] Does ShadowDusk actually need tokens now, or is it an aspirational consumer? Recommendation: decide after F08.5's note. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): decide after F08.5's note.
- [x] **Q31** Public API trim before `0.1.0` final: remove the 51 `(TokenPath path)` overloads that only forward `.Text`, and make five `TokenScope` members internal? Owner (2026-12-01): remove, they are not part of the spec. Done in the review follow-up (CHANGELOG, Unreleased, Removed): 50 overloads in fact, 49 on `TokenSet` plus `TokenDocument.SetAlias(string, TokenPath)`, and the five `TokenScope` members.
- [x] Should the first spike live in this repo (`samples/`) or in a consumer repo (for example ShadowDusk)? Recommendation: `samples/` first, so it runs in this repo's CI; a consumer spike follows. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): `samples/` first; a consumer spike follows.
