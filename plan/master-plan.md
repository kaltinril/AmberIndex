# AmberIndex: Master Plan

> **Status**: In Progress. Complete phases are archived in `done/`; Phases 08, 15 and 16 are Partial, with their deferred or open items named in their rows; the rest are Future.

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
| 08 | [phase-08-consumer-adoption.md](phase-08-consumer-adoption.md) | First prerelease NuGet package plus a consumer spike; one value read by several consumers; Gum, FRB2 runtime, FRB editor, ShadowDusk and KernSmith adoption paths. Victor owns the AnimationEditor's adoption | Partial: the owner items are open: handing the Gum list to Victor (T08.3.2) and the owner-directed Gum, FRB2 runtime and FlatRedBall editor spikes (T08.3.1, T08.4.1, T08.4.2) |
| 15 | [phase-15-docs-and-samples.md](phase-15-docs-and-samples.md) | Docfx site, articles, console and KNI desktop samples, README placeholders replaced | Partial: the browser build and the KNI web sample are blocked upstream by KNI's BlazorGL platform (T15.3.3), and the Unity guide's check in a real Unity Editor is deferred (T15.2.4, with T16.5.2) |
| 16 | [phase-16-ci-release-nuget.md](phase-16-ci-release-nuget.md) | Full CI matrix (`net10.0`, the `net48` `netstandard2.0` host), package validation, release workflow with Trusted Publishing (`0.1.0-preview.1`, `0.1.0-preview.2`, `0.2.0`, `0.3.0` and `0.4.0` published through `release.yml`), manual Unity smoke check | Partial: the Unity smoke has not run (T16.5.2, T16.5.5; Unity 2022.3.5f1 is installed, the Hub is not logged in) and Unity CI automation (T16.5.4) |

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
  +--> after 03 (+07): 04 Minimal editor | 05 Object to token | 06 Token to class | 09 Typed accessors   (parallel)
  +--> after 05 and 06: 20 Optional reflection package (AmberIndex.Reflection)
  +--> after 02/03/07: 13 Hardening | 14 Benchmarks | 15 Docs and samples                                  (parallel)
  +--> after 04: 21 Finish the editor, then 19 Editor UI expansion
  +--> after 03 and 07: 12 CLI
  +--> Future: 11 Avalonia panel (after 03 + 04 editor core),
  |            17 Resolver Module documents, 18 Non-standard type extensions
```

- The first milestone is **01, 02, 03 (value edits), 07, 16, then 08**: the first prerelease NuGet package and a sample or consumer spike that uses it. Phases 04, 05, 06 and 09 do not block it. The AnimationEditor's switch is Victor's, not a milestone of this plan.
- Phase 03's structural edits (F03.5 to F03.8) can be built alongside Phase 04 or Phase 19.
- Phases 05 and 06 share mapping rules, attributes and the generator package `AmberIndex.Generators` (D-09) with Phase 09; whichever starts first creates them, and they must not edit the same files in parallel.

## Future and deferred phases

| # | Document | Description | Status |
|---|----------|-------------|--------|
| 11 | [phase-11-gum-tool-avalonia-panel.md](phase-11-gum-tool-avalonia-panel.md) | The design doc's Avalonia editor panel embedded inside the Gum tool, reusing Phase 04's editor core. Built after Phase 04 (D-11: both editors) | Future |
| 17 | [phase-17-resolver-module-spec-versions.md](phase-17-resolver-module-spec-versions.md) | Reading DTCG Resolver Module documents (sets, modifiers) into layer stacks, and a policy for future Format Module versions. Un-defer when the owner decides to lift the design doc's v1 non-goal (Victor may weigh in through a GitHub issue) | Future |
| 18 | [phase-18-non-standard-type-extensions.md](phase-18-non-standard-type-extensions.md) | **Non-standard type extensions**: `boolean` and `string` (not DTCG types; Terrazzo and others add them), resolved with `GetBoolean`/`GetString`. Un-defer when the owner approves | Future |

## On hold phases

Work that contradicts the design doc, paused until the owner decides to lift the conflicting design-doc rule (Victor, its author, may weigh in through a GitHub issue). Each item names the section it conflicts with.

None at present.

---

## Completed phases (archived in `done/`)

| # | Document | Description |
|---|----------|-------------|
| 01 | [phase-01-design.md](done/phase-01-design.md) | Spec conformance matrix, object model, public API draft, layout, packaging, testing, AOT and Unity strategy, decision records D-01 to D-12, and the solution-scaffold step (F01.9) |
| 02 | [phase-02-read.md](done/phase-02-read.md) | Parse DTCG files into the document model; `$type` inheritance, aliases, `$ref`, `$extends`, `$root`; `number` resolution (every other type kept raw); layers merged as the Resolver Module defines; dot-path queries, `TokenError`s, conformance suite |
| 03 | [phase-03-write.md](done/phase-03-write.md) | Byte-identical save; value edits; structural edits (add, delete, rename, move with alias rewriting); atomic edits; new documents |
| 04 | [phase-04-editor-ui.md](done/phase-04-editor-ui.md) | Minimal standalone token editor on Avalonia: load, browse a tree, view, edit values, save; Native AOT desktop on Windows, Linux and macOS and a WebAssembly browser head on GitHub Pages, checked in CI by a headless-browser smoke. Beyond design doc; owner-approved (Victor may raise GitHub issues) |
| 05 | [phase-05-object-to-token.md](done/phase-05-object-to-token.md) | Convert any object into a DTCG document or update an existing file in place, through a source generator. Beyond design doc; owner-approved (Victor may raise GitHub issues) |
| 06 | [phase-06-token-to-class-mapping.md](done/phase-06-token-to-class-mapping.md) | Populate a consumer's class (for example `BossEnemyAnimation`) from a token set through generated code: matching rules, attributes, conversions, missing/extra data, live binding. Beyond design doc; owner-approved (Victor may raise GitHub issues) |
| 07 | [phase-07-live-token-sets.md](done/phase-07-live-token-sets.md) | Handles, snapshot diff, `Reload`, layer switching, `Changed`/`Errors` events, `TokenFileWatcher` and `ApplyPendingChanges` |
| 09 | [phase-09-typed-accessor-generator.md](done/phase-09-typed-accessor-generator.md) | Source generator emitting typed accessors (`GameTokens.Enemy.Speed`) over handles from token files |
| 10 | [phase-10-more-value-types.md](done/phase-10-more-value-types.md) | The remaining official DTCG types in order: `dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, then the composite types; accessors, edits, handles |
| 12 | [phase-12-cli-tool.md](done/phase-12-cli-tool.md) | `amberindex` CLI: `check` for consumer CI, `list`, `get`, `diff`, `set`, `rename`, `move`; the `AmberIndex.Cli` .NET tool package and Native AOT zips built by the release workflow. Beyond design doc; owner-approved (Q34; Victor may raise GitHub issues) |
| 13 | [phase-13-robustness-hardening.md](done/phase-13-robustness-hardening.md) | Limits, algorithmic safety, mutation testing, watcher path handling for untrusted token files |
| 14 | [phase-14-benchmarks-performance.md](done/phase-14-benchmarks-performance.md) | BenchmarkDotNet baselines, zero-allocation guards for per-frame paths, regression check |
| 19 | [phase-19-editor-ui-expansion.md](done/phase-19-editor-ui-expansion.md) | Editor UI expansion beyond Phase 04's minimal editor: undo and redo, search and filters, two-way references, typed value editors with previews and the color picker, structural and metadata editing with a rename and move preview, the app shell, the library's verbatim Duplicate and reference paths, layer stacks, reloading files changed on disk (desktop) and visual regression in CI. Beyond design doc; owner-approved (Victor may raise GitHub issues) |
| 20 | [phase-20-reflection-package.md](done/phase-20-reflection-package.md) | Optional `AmberIndex.Reflection` package: reflection-based object-to-token conversion and token-to-class mapping for consumers that cannot run a source generator, annotated `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]` and not for Native AOT or IL2CPP; the core stays reflection-free and the Phase 05 and 06 generators stay the recommended path. Owner decision (overrides the design doc's "no reflection serialization" for this package only) |
| 21 | [phase-21-finish-the-editor.md](done/phase-21-finish-the-editor.md) | Finish the standalone editor to the owner's bar ("load, edit, create and save token files in an easy-to-use UI"): create a new file, add, delete and rename tokens and groups through the core's structural edits, and a decent theme. Beyond design doc; owner-approved (Victor may raise GitHub issues) |

---

## Open questions

Questions that span phases. A question that belongs to one phase lives in that phase's doc. Owner questions are numbered across the whole plan (the last is Q38, below): Q29 (wide-gamut color mapping) is in [done/phase-10-more-value-types.md](done/phase-10-more-value-types.md), Open questions; Q31 (the public API trim before `0.1.0` final) is in [phase-08-consumer-adoption.md](phase-08-consumer-adoption.md), Open questions. Phase 12's owner question on printing a composite value with an alias inside it fully resolved (new core API) is in [done/phase-12-cli-tool.md](done/phase-12-cli-tool.md), Open questions.

- [x] **Q30** Reload threading: may `TokenFileWatcher` read, parse and resolve on its own thread, with only the snapshot publish on the caller's thread? Owner (2026-12-01): no. Hot reload is the design doc's request, not the spec's; the watcher stays optional and separately constructed, parse and resolve stay on the caller's thread, and the design doc's Threading rule stands. No phase follows.
- [x] **Q32** Commit the 2026-12-01 review as the record? Owner: yes; answered in [../REVIEW-2026-12-01.md](../REVIEW-2026-12-01.md).
- [x] **Q33** Phase order after Phase 04? Owner (2026-12-02): finish Phase 21 first, then Phase 12; Phases 11 and 19 wait.
- [x] **Q34** Start the Phase 12 CLI, with its own NuGet package ID and its own required checks on `main`? Owner (2026-12-02): yes.
- [x] **Q35** Editor downloads? Owner (2026-12-02): built only on GitHub Actions, so every download has a record that is not the owner's machine, and attached to the GitHub Release; unsigned until code signing is set up.
- [x] **Q36** What does the standalone editor's UI run on? Owner (2026-12-03): Avalonia for the desktop and browser heads, no Gum, because Victor (Gum's maintainer) is overloaded and asked for it. The design doc already plans an Avalonia panel (Phase 11), so scope is unchanged; Phase 04 records what moved ([done/phase-04-editor-ui.md](done/phase-04-editor-ui.md), Decisions).
- [x] **Q37** Changing a token's type to one its value does not fit: answered by the owner, in [done/phase-19-editor-ui-expansion.md](done/phase-19-editor-ui-expansion.md), Open questions.
- [ ] **Q38** A stream read for `TokenSet.Reload(Stream)`, `LoadFile` or a watched layer is read whole (its buffer doubling to about 2 GB) before `MaxFileSize` is checked, so a huge file replacing a watched layer can take that much memory before `FileTooLarge` is reported (found by the 0.5.0 release security review; true since 0.2.0). Capping the read is not safe as it stands: an oversized document keeps its bytes so saving writes them back unchanged (`TokenLoadOptions.MaxFileSize`, `FileTooLarge` docs), and a truncated document would destroy the file on save. Owner (0.5.0 release): deferred to the next release. Recommendation recorded: bound only the reload paths (`TokenSet.Reload(Stream)` and the watcher's pending read): past the limit, report an error and keep the layer's previous content, as a read failure does; `Load(Stream)` and `LoadFile` stay as they are. That changes `Reload`'s documented behavior for oversized content only.

- Token-to-class mapping (Phases 05, 06 and 20): a readonly struct with only a parameterized constructor is created at its default, with every member unmatched (found in the 2026-12-01 review). Supporting constructor binding would be new behavior; raise it with the owner before building it.

- Phase 02 is complete with owner questions still open, each built as recommended and pinned by a test, so an answer is a small, local change: listed in [done/phase-02-read.md](done/phase-02-read.md), Open questions (`$value: null` on non-standard types, N4; whether `Strict` on any layer makes the whole set strict, N6; a token against a group at one path, `$extends` set in several layers, and the merged listing order, F02.8). They touch Phases 03, 07, 10 and 18.
