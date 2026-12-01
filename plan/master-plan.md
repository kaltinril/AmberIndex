# AmberIndex: Master Plan

> **Status**: In Progress. Phases 01, 02, 06, 07 and 20 are Complete (archived in `done/`); Phases 05, 08 and 09 are done except owner items; each open phase's status is in the tables below.

This is the top-level index. Each phase is detailed in its own document; how phases, features and tasks are organized (file naming, IDs, status values, the phase template) is in [README.md](README.md).

---

## The purpose (what every phase serves)

AmberIndex is one .NET library that reads, resolves, writes and hot-reloads [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) token files, so the FRB2 AnimationEditor, the Gum tool, the FRB2 game runtimes, the FlatRedBall editor, ShadowDusk and KernSmith all agree on what a token file means.

**Why:** one value in a standards-based token file can drive behavior across several systems and consumer projects at once. The owner's example: one water "submersion" `number` sets ShadowDusk's reflection shader parameter, the character's movement resistance and the AnimationEditor's swim-animation threshold. AmberIndex is the shared, standards-following source of truth they all read, and nobody yet knows exactly which values each one will use, so it follows the DTCG spec rather than any one consumer's needs.

The full statement, requirements and non-goals are in [../design-token-library.md](../design-token-library.md) (Victor's original design doc), [../project_facts.md](../project_facts.md) and [../CLAUDE.md](../CLAUDE.md). If a phase starts redefining that goal, it has drifted: stop and re-anchor here.

## Decisions made

Architecture decisions and their rationale, including every place the owner overrides the design doc, live in [../project_decisions.md](../project_decisions.md). They are not restated here.

---

## Active and planned phases

> **Table scope**: only phase docs that live in `plan/`. Anything archived under `plan/done/` belongs in Completed phases below.

| # | Document | Description | Status |
|---|----------|-------------|--------|
| 03 | [phase-03-write.md](phase-03-write.md) | Byte-identical save; value edits; structural edits (add, delete, rename, move with alias rewriting); atomic edits; new documents | In Progress (everything but F03.8 done; F03.8 `$type` and `$deprecated` edits, comments travelling with a moved or deleted member, and refusing moves that retype are being built on `owner-decisions-2`) |
| 04 | [phase-04-editor-ui-gum.md](phase-04-editor-ui-gum.md) | Minimal standalone token editor built with Gum and `gumcli` on KNI (Native AOT desktop on Windows, Linux, macOS, plus a WebAssembly head): load, browse a tree, view, edit values, save. Beyond design doc; owner-approved (Victor may raise GitHub issues) | In Progress (editor core, desktop head, open dialog, unsaved-changes prompt, value edits and save done; open: the `GameLoopSynchronizationContext` tests (T04.3.4) and showing an alias's written value once the raw `$value` accessor from `owner-decisions-2` lands; owner items: manual checks on each OS, the 5,000-token frame time, the font decision; blocked upstream: the web head and the AOT known-warnings list) |
| 05 | [phase-05-object-to-token.md](phase-05-object-to-token.md) | Convert any object into a DTCG document or update an existing file in place, through a source generator. Beyond design doc; owner-approved (Victor may raise GitHub issues) | Done except owner items: the owner's review of the mapping rules appendix (T05.1.1) |
| 08 | [phase-08-consumer-adoption.md](phase-08-consumer-adoption.md) | First prerelease NuGet package plus a consumer spike; one value read by several consumers; Gum, FRB2 runtime, FRB editor, ShadowDusk and KernSmith adoption paths. Victor owns the AnimationEditor's adoption | Done except owner items: publishing `0.1.0-preview` (T08.6.2), handing Victor the adoption note and the Gum list (T08.6.3, T08.3.2), and the owner-directed Gum, FRB2 runtime and FlatRedBall editor spikes (T08.3.1, T08.4.1, T08.4.2) |
| 09 | [phase-09-typed-accessor-generator.md](phase-09-typed-accessor-generator.md) | Source generator emitting typed accessors (`GameTokens.Enemy.Speed`) over handles from token files | Done except owner items: the Visual Studio and Rider build check and the Unity generator check |
| 10 | [phase-10-more-value-types.md](phase-10-more-value-types.md) | The remaining official DTCG types in order: `dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, then the composite types; accessors, edits, handles | In Progress (every official type read, edited and handled; open: the `srgb-linear`, `hsl` and `hex` conversions (T10.3.3); conversions from spaces wider than sRGB wait for the owner's gamut rule) |
| 13 | [phase-13-robustness-hardening.md](phase-13-robustness-hardening.md) | Limits, algorithmic safety, mutation testing, watcher path handling for untrusted token files | In Progress (the limits T13.1.x, paths built on demand T13.2.4 and the symlink policy T13.4.x are being built on `owner-decisions-2`; the `security-auditor` review of the watcher follows them) |
| 14 | [phase-14-benchmarks-performance.md](phase-14-benchmarks-performance.md) | BenchmarkDotNet baselines, zero-allocation guards for per-frame paths, regression check | In Progress (everything done but the browser-wasm per-frame measurement, T14.1.2) |
| 15 | [phase-15-docs-and-samples.md](phase-15-docs-and-samples.md) | Docfx site, articles, console/MonoGame/KNI web samples, README placeholders replaced | In Progress (README, articles, the console and KNI desktop samples done; open: a mapping article for Phases 05, 06 and 20 and an editor page (T15.2.2); owner items: enabling GitHub Pages, the Unity guide's F16.5 check; blocked upstream: the KNI web sample) |
| 16 | [phase-16-ci-release-nuget.md](phase-16-ci-release-nuget.md) | Full CI matrix (`net10.0`, the `net48` `netstandard2.0` host), package validation, release workflow with Trusted Publishing, manual Unity smoke check | In Progress (CI matrix, package validation and the prerelease channel done; open: the Unity smoke project and its procedure (T16.5.1, T16.5.3); owner items: the release trigger and `release.yml`, the `/release` revision, the Unity run) |

## Ordering and parallel work

Phase numbers 01 to 06 keep the order the owner set; 07 onwards were added for work the design doc requires, the consumers need, or the owner asked for. Execution order follows dependencies, not numbers:

```
01 Design (F01.9 = solution scaffold)
 |
 +--> 16 CI/release ...................................... (parallel with 02, 03)
 |
 02 Read and resolve (number; other types raw)
  |
  +--> 03 Write (value edits first) --+
  +--> 07 Live token sets ------------+--> 08 First prerelease package + consumer spike (needs 16)
  +--> 10 More official types (in order, any time after 02)
  |
  +--> after 03 (+07): 04 Minimal Gum editor | 05 Object to token | 06 Token to class | 09 Typed accessors   (parallel)
  +--> after 05 and 06: 20 Optional reflection package (AmberIndex.Reflection)
  +--> after 02/03/07: 13 Hardening | 14 Benchmarks | 15 Docs and samples                                  (parallel)
  +--> Future: 19 Editor UI expansion (after 04), 11 Avalonia panel (after 03 + 04 editor core),
  |            12 CLI (after 03, 07), 17 Resolver Module documents, 18 Non-standard type extensions
```

- The first milestone is **01, 02, 03 (value edits), 07, 16, then 08**: the first prerelease NuGet package and a sample or consumer spike that uses it. Phases 04, 05, 06 and 09 do not block it. The AnimationEditor's switch is Victor's, not a milestone of this plan.
- Phase 03's structural edits (F03.5 to F03.8) can be built alongside Phase 04 or Phase 19.
- Phases 05 and 06 share mapping rules, attributes and the generator package `AmberIndex.Generators` (D-09) with Phase 09; whichever starts first creates them, and they must not edit the same files in parallel.

## Future and deferred phases

| # | Document | Description | Status |
|---|----------|-------------|--------|
| 11 | [phase-11-gum-tool-avalonia-panel.md](phase-11-gum-tool-avalonia-panel.md) | The design doc's Avalonia editor panel embedded inside the Gum tool, reusing Phase 04's editor core. Built after Phase 04 (D-11: both editors) | Future |
| 12 | [phase-12-cli-tool.md](phase-12-cli-tool.md) | `amberindex` CLI: `check` for consumer CI, `list`, `get`, `diff`, `set`, `rename`, `move`. Beyond design doc; owner-approved as a Future phase (Victor may raise GitHub issues) | Future |
| 17 | [phase-17-resolver-module-spec-versions.md](phase-17-resolver-module-spec-versions.md) | Reading DTCG Resolver Module documents (sets, modifiers) into layer stacks, and a policy for future Format Module versions. Un-defer when the owner decides to lift the design doc's v1 non-goal (Victor may weigh in through a GitHub issue) | Future |
| 18 | [phase-18-non-standard-type-extensions.md](phase-18-non-standard-type-extensions.md) | **Non-standard type extensions**: `boolean` and `string` (not DTCG types; Terrazzo and others add them), resolved with `GetBoolean`/`GetString`. Un-defer when the owner approves | Future |
| 19 | [phase-19-editor-ui-expansion.md](phase-19-editor-ui-expansion.md) | Editor UI expansion beyond Phase 04's minimal editor: undo and redo, layer stacks, smart search, two-way references, rich previews, structural editing, external-change reload, visual regression. Beyond design doc; owner-approved (Victor may raise GitHub issues) | Future |

## On hold phases

Work that contradicts the design doc, paused until the owner decides to lift the conflicting design-doc rule (Victor, its author, may weigh in through a GitHub issue). Each item names the section it conflicts with.

None at present.

---

## Completed phases (archived in `done/`)

| # | Document | Description |
|---|----------|-------------|
| 01 | [phase-01-design.md](done/phase-01-design.md) | Spec conformance matrix, object model, public API draft, layout, packaging, testing, AOT and Unity strategy, decision records D-01 to D-12, and the solution-scaffold step (F01.9) |
| 02 | [phase-02-read.md](done/phase-02-read.md) | Parse DTCG files into the document model; `$type` inheritance, aliases, `$ref`, `$extends`, `$root`; `number` resolution (every other type kept raw); layers merged as the Resolver Module defines; dot-path queries, `TokenError`s, conformance suite |
| 06 | [phase-06-token-to-class-mapping.md](done/phase-06-token-to-class-mapping.md) | Populate a consumer's class (for example `BossEnemyAnimation`) from a token set through generated code: matching rules, attributes, conversions, missing/extra data, live binding. Beyond design doc; owner-approved (Victor may raise GitHub issues) |
| 07 | [phase-07-live-token-sets.md](done/phase-07-live-token-sets.md) | Handles, snapshot diff, `Reload`, layer switching, `Changed`/`Errors` events, `TokenFileWatcher` and `ApplyPendingChanges` |
| 20 | [phase-20-reflection-package.md](done/phase-20-reflection-package.md) | Optional `AmberIndex.Reflection` package: reflection-based object-to-token conversion and token-to-class mapping for consumers that cannot run a source generator, annotated `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]` and not for Native AOT or IL2CPP; the core stays reflection-free and the Phase 05 and 06 generators stay the recommended path. Owner decision (overrides the design doc's "no reflection serialization" for this package only) |

---

## Open questions

Questions that span phases. A question that belongs to one phase lives in that phase's doc.

- Phase 02 is complete with owner questions still open, each built as recommended and pinned by a test, so an answer is a small, local change: listed in [done/phase-02-read.md](done/phase-02-read.md), Open questions (`$value: null` on non-standard types, N4; whether `Strict` on any layer makes the whole set strict, N6; a token against a group at one path, `$extends` set in several layers, and the merged listing order, F02.8). They touch Phases 03, 07, 10 and 18.
