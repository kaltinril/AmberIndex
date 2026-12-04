# Phase 15: Documentation site and samples

> **Status**: Partial. Deferred: the browser build and the KNI web sample (T15.3.3, blocked upstream by KNI's BlazorGL platform on net10.0, `upstream_outstanding_issues.md`), and the Unity guide's check in a real Unity Editor (T15.2.4, with T16.5.2). The docs site deploys to https://kaltinril.github.io/AmberIndex/ on every push to `main`.

**Goal:** A new user installs the package, follows a getting-started page, and has layered tokens with hot reload running in a console app, a MonoGame/KNI game and a browser build, with an API reference generated from the XML docs.

**Design doc:** API sketch; Requirements (each consumer row); Writing token files; Migration (an informational guide for Victor, who owns the AnimationEditor's adoption).

**Depends on:** Phases 02, 03 and 07 for the core articles and samples; later phases add their pages as they land (04 editor, 05 and 06 mapping, 09 generator, 10 types, 12 CLI).

**Can run in parallel with:** every phase after 07; pages are written as features stabilize, never for unbuilt features (`project_rules.md`).

**Why an extra phase:** the sibling projects (ShadowDusk, KernSmith) publish docfx sites, and the README's Usage section is a placeholder until real API docs exist.

## Scope

- A docfx site under `docs/`: API reference from XML docs, articles, and hosting on GitHub Pages, with the Phase 04 browser editor published beside it under `editor/` (`docs.yml`).
- Samples under `samples/`: console (load, layers, read, edit, save), MonoGame/KNI desktop with `TitleContainer` and watcher hot reload, KNI web with `Reload` from a fetched stream, generator and mapping samples when those phases land.
- README Usage and Installation sections filled in.

### Out of scope

- Engine integration packages (see Phase 08 Decisions).
- Docs for unbuilt features.

## Features

### F15.1 Docfx site

- [x] T15.1.1 Write the failing check first: a CI docs build that fails on docfx warnings and broken links. **Accept:** red until the site exists. Done: `.github/workflows/docs.yml` runs `dotnet docfx docs/docfx.json --warningsAsErrors` (docfx checks links between pages and to API pages, not external links); its deploy job publishes the site to GitHub Pages on pushes to main (T15.1.2).
- [x] T15.1.2 Create the docfx project, theme and navigation, and publish to GitHub Pages from the release or main branch. **Accept:** site builds clean and is reachable. Note: the docfx project exists (`docs/docfx.json`, modern template, Home and API reference navigation, the API reference from the core's `net10.0` XML docs). Done for the workflow: GitHub Pages is enabled (build type: workflow), and `.github/workflows/docs.yml` uploads `docs/_site` with `actions/upload-pages-artifact` and deploys it with `actions/deploy-pages` (`pages: write`, `id-token: write`, environment `github-pages`) on pushes to main only. The site is live at https://kaltinril.github.io/AmberIndex/.

### F15.2 Articles

- [x] T15.2.1 Write getting started, layers and overrides, hot reload and threading, errors and `Strict` (including comments, trailing commas, the two inputs the reader cannot load (a comment between a property name and its colon, and a `//` comment containing U+2028 or U+2029, both reported as `MalformedJson`), and why a `"comment"` member should be `$description`), editing and the round-trip promise, value types (the official DTCG types, and how non-standard types such as `boolean`/`string` are kept raw), one value driving several systems (the water "submersion" example from F08.7), AOT and trimming, using AmberIndex in Unity (T15.2.3), and an informational note on moving from the AnimationEditor parser for Victor. **Accept:** every code snippet compiles (snippets come from compiled sample files, not pasted text). Done: every article is in `docs/articles/` (getting started, layers and overrides, hot reload and threading, value types, errors and `Strict`, editing and saving, one value many systems, Native AOT and trimming, Unity, and the note for Victor in `animation-editor.md`), each snippet a region of a test in `tests/AmberIndex.Tests/Docs/` run on `net10.0` and `net48`. The value types page grows when composite reads land (T15.2.2).
- [x] T15.2.2 Add pages for later phases as they complete (editor, mapping, generators, types, CLI). **Accept:** each phase's done bar includes its page. Done for the phases built so far: `typed-accessors.md` (Phase 09), `mapping.md` (Phases 05, 06 and 20: writing with `ToDocument` and `Update`, reading with `Populate`, `Create` and `Bind`, the mapping rules and diagnostics, and when to choose `AmberIndex.Reflection` over the generators) and `editor.md` (Phase 04: what the editor does, how to run it, its limits, marked experimental). Later phases (10 types, 12 CLI, 19 editor expansion) add their pages under their own done bars.
- [x] T15.2.3 Write the Unity install guide. List the DLLs to copy from each package's `lib/` folder (never its analyzers): the AmberIndex `netstandard2.0` DLL plus, for Unity 2021.2 and later, `System.Text.Json`, `System.Text.Encodings.Web`, `System.IO.Pipelines`, `Microsoft.Bcl.AsyncInterfaces` (its `netstandard2.1` build) and `System.Runtime.CompilerServices.Unsafe` (about 0.93 MiB with the 10.x package), and for older Unity versions also `System.Memory`, `System.Buffers`, `System.Numerics.Vectors` and `System.Threading.Tasks.Extensions`. Warn that Unity 2021.2 and later already provide `System.Memory` and its siblings (a second copy fails to compile) and that the project must hold exactly one copy of `System.Runtime.CompilerServices.Unsafe` (some Unity packages ship their own). Cover IL2CPP (no `link.xml` needed) and hot reload through `Reload(layerIndex, stream)` instead of the watcher. Source: `plan/research/netstandard2-unity.md` and `project_decisions.md` (Platforms and targets). **Accept:** the guide exists, its DLL list matches the pinned `System.Text.Json` version, and every AmberIndex call in it is checked by a test. Done: `docs/articles/unity.md`, on the current API (typed reads, handles and `Reload`); the DLL list matches the pinned `System.Text.Json` 10.0.15. Its `MonoBehaviour` code needs UnityEngine, so it is shown as written, and every AmberIndex call in it is checked by `UnityGuideSnippets`. Checking it in a real Unity Editor is T15.2.4.
- [ ] T15.2.4 Check the Unity guide in a real Unity Editor: follow it with the F16.5 smoke check (T16.5.2) and correct the guide where the Editor disagrees. **Accept:** the guide matches the smoke check's results. Deferred with T16.5.2.

### F15.3 Samples

- [x] T15.3.1 Write the failing check: CI builds every sample and runs the console sample, comparing output. **Accept:** red until samples exist. Done: the samples are in `AmberIndex.slnx`, so the CI build builds them, and `ci.yml` runs the console sample on Linux and compares its output with `samples/Console/expected-output.txt` (`diff --strip-trailing-cr`); seen red before the sample existed, green after.
- [x] T15.3.2 Create the console, MonoGame/KNI desktop and KNI web samples. **Accept:** CI green; desktop sample hot-reloads on file save. Done: the console sample (`samples/Console`, output checked in CI) and the KNI desktop sample (`apps/samples/KniDesktop`, in `apps/AmberIndex.Editor.slnx` so the editor workflow builds it with the editor's KNI pins; owner ruling). The desktop sample hot-reloads on save: run on a copy of its token file, a changed `Box.Speed` printed one reload, a half-written file one `MalformedJson` problem with the box unchanged, and the restored file the reload back. The KNI web sample is T15.3.3.
- [ ] T15.3.3 Create the KNI web sample. **Accept:** CI green; the web sample reloads from a fetched stream. Blocked upstream: KNI's BlazorGL platform does not run on net10.0 (`upstream_outstanding_issues.md`, KNI and nkast.Wasm; the editor's browser head now runs on Avalonia instead).

### F15.4 README

- [x] T15.4.1 Replace the README's placeholders (Installation, Usage, Building from source) with content verified against the code. **Accept:** `docs-maintenance` skill checklist passed. Done: the three sections hold the working API (excerpts of the tested article snippets), the build, test and docs commands, and links to the articles; the status line says what works and what is planned.

## Done when

- Docs site published with API reference and core articles; samples build and run in CI; README placeholders gone; `CHANGELOG.md` updated.

## Decisions

- Article snippets come from `#region`s of tests in `tests/AmberIndex.Tests/Docs/` (included with docfx `[!code-csharp]`), and the example token files from `docs/articles/examples/` (included with `[!code-json]`, embedded into the test assembly under their own prefix so they stay out of the byte-exact fixture corpus and its seeded robustness draws), not from sample projects, because the tests also run each snippet and check what the article says about it, on `net10.0` and the `net48` host, inside the existing test project (no new project before the samples, F15.3). Samples may later share or replace them. The mapping article's snippets are the exception: they need the source generator and `AmberIndex.Reflection`, so they are regions of `tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs`, which builds with the in-repo generator and runs on `net10.0` and `net48`; that project embeds the `boss*.tokens.json` examples under the same `DocExamples/` prefix, and `bosses.tokens.json` is also an `AdditionalFiles` item so the article's compile-time file check runs on it.

## Open questions

- [x] Host docs on GitHub Pages under the repo, or a custom domain? Recommendation: GitHub Pages, as the siblings do. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): GitHub Pages.
