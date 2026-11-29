# Phase 15: Documentation site and samples

> **Status**: Planning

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

- [ ] T15.1.1 Write the failing check first: a CI docs build that fails on docfx warnings and broken links. **Accept:** red until the site exists.
- [ ] T15.1.2 Create the docfx project, theme and navigation, and publish to GitHub Pages from the release or main branch. **Accept:** site builds clean and is reachable.

### F15.2 Articles

- [ ] T15.2.1 Write getting started, layers and overrides, hot reload and threading, errors and `Strict` (including comments, trailing commas and why a `"comment"` member should be `$description`), editing and the round-trip promise, value types (the official DTCG types, and how non-standard types such as `boolean`/`string` are kept raw), one value driving several systems (the water "submersion" example from F08.7), AOT and trimming, using AmberIndex in Unity (the DLLs to copy, IL2CPP, `Reload` instead of the watcher), and an informational note on moving from the AnimationEditor parser for Victor. **Accept:** every code snippet compiles (snippets come from compiled sample files, not pasted text).
- [ ] T15.2.2 Add pages for later phases as they complete (editor, mapping, generators, types, CLI). **Accept:** each phase's done bar includes its page.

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
