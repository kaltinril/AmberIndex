# AmberIndex: Master Plan

> **Status**: Planning. Phase 01 is in progress (target-framework, test-host, licence, JSON-comment and reflection decisions recorded); no code exists yet.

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
| 01 | [phase-01-design.md](phase-01-design.md) | Spec conformance matrix, object model, public API draft, layout, packaging, testing, AOT and Unity strategy, decision records D-01 to D-12, and the solution-scaffold step (F01.9) | In Progress |
| 02 | [phase-02-read.md](phase-02-read.md) | Parse DTCG files into the document model; `$type` inheritance, aliases, `$ref`, `$extends`, `$root`; `number` resolution (every other type kept raw); layers merged as the Resolver Module defines; dot-path queries, `TokenError`s, conformance suite | Planning |
| 03 | [phase-03-write.md](phase-03-write.md) | Byte-identical save; value edits; structural edits (add, delete, rename, move with alias rewriting); atomic edits; new documents | Planning |
| 04 | [phase-04-editor-ui-gum.md](phase-04-editor-ui-gum.md) | Minimal standalone token editor built with Gum and `gumcli` on KNI (Native AOT desktop on Windows, Linux, macOS, plus a WebAssembly head): load, browse a tree, view, edit values, save. Beyond design doc; Victor to review | Planning |
| 05 | [phase-05-object-to-token.md](phase-05-object-to-token.md) | Convert any object into a DTCG document or update an existing file in place, through a source generator. Beyond design doc; Victor to review | Planning |
| 06 | [phase-06-token-to-class-mapping.md](phase-06-token-to-class-mapping.md) | Populate a consumer's class (for example `BossEnemyAnimation`) from a token set through generated code: matching rules, attributes, conversions, missing/extra data, live binding. Beyond design doc; Victor to review | Planning |
| 07 | [phase-07-live-token-sets.md](phase-07-live-token-sets.md) | Handles, snapshot diff, `Reload`, layer switching, `Changed`/`Errors` events, `TokenFileWatcher` and `ApplyPendingChanges` | Planning |
| 08 | [phase-08-consumer-adoption.md](phase-08-consumer-adoption.md) | First prerelease NuGet package plus a consumer spike; one value read by several consumers; Gum, FRB2 runtime, FRB editor, ShadowDusk and KernSmith adoption paths. Victor owns the AnimationEditor's adoption | Planning |
| 09 | [phase-09-typed-accessor-generator.md](phase-09-typed-accessor-generator.md) | Source generator emitting typed accessors (`GameTokens.Enemy.Speed`) over handles from token files | Planning |
| 10 | [phase-10-more-value-types.md](phase-10-more-value-types.md) | The remaining official DTCG types in order: `dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, then the composite types; accessors, edits, handles | Planning |
| 13 | [phase-13-robustness-hardening.md](phase-13-robustness-hardening.md) | Limits, algorithmic safety, mutation testing, watcher path handling for untrusted token files | Planning |
| 14 | [phase-14-benchmarks-performance.md](phase-14-benchmarks-performance.md) | BenchmarkDotNet baselines, zero-allocation guards for per-frame paths, regression check | Planning |
| 15 | [phase-15-docs-and-samples.md](phase-15-docs-and-samples.md) | Docfx site, articles, console/MonoGame/KNI web samples, README placeholders replaced | Planning |
| 16 | [phase-16-ci-release-nuget.md](phase-16-ci-release-nuget.md) | Full CI matrix (`net8.0`, `net10.0`, the `net48` `netstandard2.0` host), package validation, release workflow with Trusted Publishing, manual Unity smoke check | Planning |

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
  +--> after 02/03/07: 13 Hardening | 14 Benchmarks | 15 Docs and samples                                  (parallel)
  +--> Future: 19 Editor UI expansion (after 04), 11 Avalonia panel (after 03 + 04 editor core),
  |            12 CLI (after 03, 07), 17 Resolver Module documents, 18 Non-standard type extensions
  +--> On Hold: 20 Design-doc conflicts (waits for Victor)
```

- The first milestone is **01, 02, 03 (value edits), 07, 16, then 08**: the first prerelease NuGet package and a sample or consumer spike that uses it. Phases 04, 05, 06 and 09 do not block it. The AnimationEditor's switch is Victor's, not a milestone of this plan.
- Phase 03's structural edits (F03.5 to F03.8) can be built alongside Phase 04 or Phase 19.
- Phases 05 and 06 share mapping rules, attributes and the `AmberIndex.Generators` project with Phase 09; whichever starts first creates them, and they must not edit the same files in parallel.

## Future and deferred phases

| # | Document | Description | Status |
|---|----------|-------------|--------|
| 11 | [phase-11-gum-tool-avalonia-panel.md](phase-11-gum-tool-avalonia-panel.md) | The design doc's Avalonia editor panel embedded inside the Gum tool, reusing Phase 04's editor core. Un-defer when D-11 says it is wanted | Future |
| 12 | [phase-12-cli-tool.md](phase-12-cli-tool.md) | `amberindex` CLI: `check` for consumer CI, `list`, `get`, `diff`, `set`, `rename`, `move`. Beyond design doc; Victor to review. Owner approved as a Future phase | Future |
| 17 | [phase-17-resolver-module-spec-versions.md](phase-17-resolver-module-spec-versions.md) | Reading DTCG Resolver Module documents (sets, modifiers) into layer stacks, and a policy for future Format Module versions. Un-defer when Victor agrees to lift the design doc's v1 non-goal | Future |
| 18 | [phase-18-non-standard-type-extensions.md](phase-18-non-standard-type-extensions.md) | **Non-standard type extensions**: `boolean` and `string` (not DTCG types; Terrazzo and others add them), resolved with `GetBoolean`/`GetString`. Un-defer when the owner approves | Future |
| 19 | [phase-19-editor-ui-expansion.md](phase-19-editor-ui-expansion.md) | Editor UI expansion beyond Phase 04's minimal editor: undo and redo, layer stacks, smart search, two-way references, rich previews, structural editing, external-change reload, visual regression. Beyond design doc; Victor to review | Future |

## On hold phases

Work that contradicts the design doc, paused until Victor (its author) agrees. Each item names the section it conflicts with.

| # | Document | Description | Status |
|---|----------|-------------|--------|
| 20 | [phase-20-on-hold-design-doc-conflicts.md](phase-20-on-hold-design-doc-conflicts.md) | Reflection-based object-to-token conversion and token-to-class mapping (conflicts with "no reflection serialization") | On Hold |

---

## Completed phases (archived in `done/`)

| # | Document | Description |
|---|----------|-------------|

---

## Open questions

Questions that span phases. A question that belongs to one phase lives in that phase's doc.

- [ ] **Beyond the design doc:** Phases 04, 05, 06, 12 and 19 are not in Victor's design doc (they do not contradict it). Does Victor agree they live in AmberIndex, generator-first so the "no reflection serialization" rule holds? (Phase 01 D-10.)
- [ ] **Which token editor(s) (D-11):** there are two different editor ideas. Phase 04 is a small **standalone app** built with Gum that runs by itself on Windows, Linux, macOS and in a browser (the owner's idea). Phase 11 is the design doc's **Avalonia panel embedded inside the existing Gum editor tool**, so Gum users edit tokens without leaving it. Build the standalone app, the embedded panel, or both? If both, all editing logic lives once in a shared `AmberIndex.Editor.Core` library and each editor is a thin UI over it. Recommendation: both, sharing `AmberIndex.Editor.Core`; the standalone app comes first (Phase 04, kept minimal) and the panel stays Future. Needs the owner and Victor.
- [ ] **Layer merging where the spec is silent (D-05):** layers merge as the DTCG Resolver Module 2025.10 defines (later wins; aliases resolve after the merge). The spec does not say whether a later layer may change a token's `$type`, whether an override replaces the whole token or only the members it sets, or how group-level `$type`/`$description`/`$deprecated` combine when a group appears in several layers. These need an answer, ideally Victor's; no rule is invented meanwhile. (Phase 02 F02.8; Phase 07 F07.4.)
- [ ] **Repository URL:** `origin` is `https://github.com/kaltinril/AmberIndex.git`. Is that the permanent home for package metadata, SourceLink and Trusted Publishing? (Phase 01 T01.5.1; Phase 16.)
- [ ] **`System.Text.Json` weight on `netstandard2.0`:** keep the package (and the DLLs it pulls into Unity projects), or replace it there with an in-repo `Utf8JsonReader`-style reader if the Unity smoke check (F16.5) shows the DLL set clashes or weighs too much? Recommendation: keep the package until the smoke check shows a real problem. (Phase 01 T01.4.5.)
- [ ] **Release trigger (deferred):** tag push or manual dispatch for the publish workflow. Deliberately not decided; the `/release` skill stays as written until the owner revisits it. (Phase 16 F16.3.)
