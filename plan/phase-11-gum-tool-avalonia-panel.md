# Phase 11: Avalonia editor panel for the Gum tool

> **Status**: Future

**Goal:** The Gum tool (and any other Avalonia app, such as the AnimationEditor) embeds an AmberIndex panel that lists, adds and edits tokens, sharing all editing logic with the standalone editor from Phase 04.

**Design doc:** Requirements table, Gum tool row ("an embedded editor panel that adds and edits tokens"); Design ("an Avalonia editor panel" in its own package); Writing token files, build order ("structural edits with the editor panel").

**Depends on:** Phase 03 (value and structural edits); Phase 04 F04.1 (`AmberIndex.Editor.Core`), plus whatever Phase 19 has added to editor core; Phase 01 D-11 (decided: both editors, this panel after the standalone app). Un-defer when the Gum tool is ready to host it: Phase 04's editor core exists, and so does its Avalonia view (below).

**Can run in parallel with:** Phase 04 UI work (F04.2 onwards) and Phase 19, once editor core exists.

**Why an extra phase:** the design doc plans this package explicitly. It is a different thing from Phase 04: Phase 04 is a standalone app that runs by itself; this is a panel that lives inside the existing Gum editor tool. Both are kept so neither is silently dropped.

## Scope

- An `AmberIndex.Editor.Avalonia` package with views over `AmberIndex.Editor.Core` view models.
- Embedding guidance for the Gum tool (Avalonia shell under `C:\git\gum\Gum.Avalonia\`) and the AnimationEditor (`C:\git\FlatRedBall2\tools\AnimationEditorAvalonia\`).

### Out of scope

- Any editing logic not in editor core (all logic lives there, tested once).
- Gum's own convention for referencing tokens from Gum projects (Gum's decision).

## Features

### F11.1 Avalonia views over editor core

- [ ] T11.1.1 Write the failing tests (editor UI, Avalonia headless): the panel shows the token tree, details, and errors for a fixture; an edit through the panel produces the same bytes as the library call. **Accept:** red.
- [ ] T11.1.2 Implement the views with compiled bindings only (trimming-safe). **Accept:** tests green; trim analysis clean.

### F11.2 Host integration

- [ ] T11.2.1 Write a host-integration test app that embeds the panel and supplies documents and a save callback. **Accept:** the panel works without owning file I/O.
- [ ] T11.2.2 Spike embedding in the Gum tool, owner- and Victor-directed. **Accept:** findings recorded; any host API change agreed with Victor.

## Done when

- The panel package works in a sample Avalonia app and in a Gum tool spike, reusing editor core with no duplicated logic; tests green; `CHANGELOG.md` updated.

## Decisions

- The standalone editor is Avalonia 12.1.6 too (owner, 2026-12-03; Phase 04, Decisions), and its shared view, `apps/AmberIndex.Editor`'s `MainView`, is already what this panel needs: a host-agnostic UserControl over the editor core that owns no file I/O (the host passes an `IFileAccess`), asks about unsaved changes in its own overlay card instead of a window, uses compiled bindings only and is tested headless (`apps/AmberIndex.Editor.Tests`). So this phase can package that view (and its theme resources) as `AmberIndex.Editor.Avalonia` instead of writing new views, with T11.1.1 and T11.1.2 building on its existing tests; matching the Gum tool's Avalonia major when the phase starts is the open question below.

## Open questions

- [x] Which Avalonia version does the Gum tool pin? The package must match the host's major version. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): match the Gum tool's Avalonia major version when Phase 11 starts (the session's recommendation; none was recorded).
