# Phase 11: Avalonia editor panel for the Gum tool

> **Status**: Future

**Goal:** The Gum tool (and any other Avalonia app, such as the AnimationEditor) embeds an AmberIndex panel that lists, adds and edits tokens, sharing all editing logic with the standalone editor from Phase 04.

**Design doc:** Requirements table, Gum tool row ("an embedded editor panel that adds and edits tokens"); Design ("an Avalonia editor panel" in its own package); Writing token files, build order ("structural edits with the editor panel").

**Depends on:** Phase 03 (value and structural edits); Phase 04 F04.1 (`AmberIndex.Editor.Core`), plus whatever Phase 19 has added to editor core; Phase 01 D-11 (whether this panel exists alongside the standalone editor). Un-defer when D-11 is answered yes and the Gum tool is ready to host it.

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

- None yet.

## Open questions

- [ ] D-11: build this embedded panel as well as the standalone app (Phase 04), with both sharing `AmberIndex.Editor.Core`? Recommendation: yes, because the Gum tool and the AnimationEditor are Avalonia apps whose users want tokens inside the tool, not in a separate window; it stays Future until the standalone app exists.
- [ ] Which Avalonia version does the Gum tool pin? The package must match the host's major version.
