# Phase 15: Documentation site and samples

> **Status**: In Progress

**Goal:** A new user installs the package, follows a getting-started page, and has layered tokens with hot reload running in a console app, a MonoGame/KNI game and a browser build, with an API reference generated from the XML docs.

**Design doc:** API sketch; Requirements (each consumer row); Writing token files; Migration (an informational guide for Victor, who owns the AnimationEditor's adoption).

**Depends on:** Phases 02, 03 and 07 for the core articles and samples; later phases add their pages as they land (04 editor, 05 and 06 mapping, 09 generator, 10 types, 12 CLI).

**Can run in parallel with:** every phase after 07; pages are written as features stabilize, never for unbuilt features (`project_rules.md`).

**Why an extra phase:** the sibling projects (ShadowDusk, KernSmith) publish docfx sites, and the README's Usage section is a placeholder until real API docs exist.

## Scope

- A docfx site under `docs/`: API reference from XML docs, articles, and hosting on GitHub Pages (with the Phase 04 web editor if decided there).
- Samples under `samples/`: console (load, layers, read, edit, save), MonoGame/KNI desktop with `TitleContainer` and watcher hot reload, KNI web with `Reload` from a fetched stream, generator and mapping samples when those phases land.
- README Usage and Installation sections filled in.

### Out of scope

- Engine integration packages (see Phase 08 Decisions).
- Docs for unbuilt features.

## Features

### F15.1 Docfx site

- [ ] T15.1.1 Write the failing check first: a CI docs build that fails on docfx warnings and broken links. **Accept:** red until the site exists. Note: `.github/workflows/docs.yml` runs `dotnet docfx docs/docfx.json --warningsAsErrors` (docfx checks links between pages and to API pages, not external links); its deploy job stays commented out until the owner enables GitHub Pages.
- [ ] T15.1.2 Create the docfx project, theme and navigation, and publish to GitHub Pages from the release or main branch. **Accept:** site builds clean and is reachable. Note: the docfx project exists (`docs/docfx.json`, modern template, Home and API reference navigation, the API reference from the core's `net10.0` XML docs); publishing waits for the owner to enable GitHub Pages.

### F15.2 Articles

- [ ] T15.2.1 Write getting started, layers and overrides, hot reload and threading, errors and `Strict` (including comments, trailing commas, the two inputs the reader cannot load (a comment between a property name and its colon, and a `//` comment containing U+2028 or U+2029, both reported as `MalformedJson`), and why a `"comment"` member should be `$description`), editing and the round-trip promise, value types (the official DTCG types, and how non-standard types such as `boolean`/`string` are kept raw), one value driving several systems (the water "submersion" example from F08.7), AOT and trimming, using AmberIndex in Unity (T15.2.3), and an informational note on moving from the AnimationEditor parser for Victor. **Accept:** every code snippet compiles (snippets come from compiled sample files, not pasted text).
- [ ] T15.2.2 Add pages for later phases as they complete (editor, mapping, generators, types, CLI). **Accept:** each phase's done bar includes its page.
- [ ] T15.2.3 Write the Unity install guide. List the DLLs to copy from each package's `lib/` folder (never its analyzers): the AmberIndex `netstandard2.0` DLL plus, for Unity 2021.2 and later, `System.Text.Json`, `System.Text.Encodings.Web`, `System.IO.Pipelines`, `Microsoft.Bcl.AsyncInterfaces` (its `netstandard2.1` build) and `System.Runtime.CompilerServices.Unsafe` (about 0.93 MiB with the 10.x package), and for older Unity versions also `System.Memory`, `System.Buffers`, `System.Numerics.Vectors` and `System.Threading.Tasks.Extensions`. Warn that Unity 2021.2 and later already provide `System.Memory` and its siblings (a second copy fails to compile) and that the project must hold exactly one copy of `System.Runtime.CompilerServices.Unsafe` (some Unity packages ship their own). Cover IL2CPP (no `link.xml` needed) and hot reload through `Reload(layerIndex, stream)` instead of the watcher. Source: `plan/research/netstandard2-unity.md` and `project_decisions.md` (Platforms and targets). **Accept:** the list matches the pinned `System.Text.Json` version and the F16.5 smoke check's results.

### F15.3 Samples

- [ ] T15.3.1 Write the failing check: CI builds every sample and runs the console sample, comparing output. **Accept:** red until samples exist.
- [ ] T15.3.2 Create the console, MonoGame/KNI desktop and KNI web samples. **Accept:** CI green; desktop sample hot-reloads on file save; web sample reloads from a fetched stream.

### F15.4 README

- [ ] T15.4.1 Replace the README's placeholders (Installation, Usage, Building from source) with content verified against the code. **Accept:** `docs-maintenance` skill checklist passed.

## Done when

- Docs site published with API reference and core articles; samples build and run in CI; README placeholders gone; `CHANGELOG.md` updated.

## Decisions

- None yet.

## Open questions

- [ ] Host docs on GitHub Pages under the repo, or a custom domain? Recommendation: GitHub Pages, as the siblings do.
