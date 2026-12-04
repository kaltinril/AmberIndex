# Phase 19: Editor UI expansion

> **Status**: Future

**Goal:** The minimal standalone editor from Phase 04 grows into a full token editor: undo and redo, layer stacks, smart search, two-way references, rich previews by type, structural editing, reloading files changed outside the editor, and visual regression checks, still Native AOT, WebAssembly and OS-agnostic.

**Design doc:** Requirements table, Gum tool row ("an embedded editor panel that adds and edits tokens"); Writing token files, build order ("structural edits with the editor panel"). Owner-requested standalone editor work: beyond design doc; owner-approved, and Victor may review it through a GitHub issue.

**Depends on:** Phase 04 (editor core, both heads); Phase 03 structural edits (F03.5 to F03.8) for F19.6; Phase 07 for F19.7; Phase 10 for typed previews and the color picker in F19.5. Un-defer when Phase 04 has shipped and the owner wants more than the minimal editor.

**Can run in parallel with:** Phase 11 (both build on `AmberIndex.Editor.Core`; logic added here lives in editor core so the panel can reuse it).

**Why an extra phase:** the owner asked to start the editor simple and expand later; these features were cut from Phase 04 so its first version stays small.

## Scope

- Every feature cut from Phase 04 (its Decisions list the original task IDs), each built in editor core first with unit tests, then in both heads.

### Out of scope

- The Avalonia panel inside the Gum tool (Phase 11).
- Any token-file semantics beyond the library's read and edit API.
- Mobile heads and designer features outside the spec (as in Phase 04).

## Features

### F19.1 Undo and redo

- [ ] T19.1.1 Write the failing tests (editor unit tests): ten mixed edits then ten undos give the original bytes; redo re-applies them exactly. **Accept:** red.
- [ ] T19.1.2 Implement undo and redo as document-text snapshots (or inverse edits) per document, so undo is exact to the byte. **Accept:** tests green.

### F19.2 Layer stacks and drag and drop

- [ ] T19.2.1 Write the failing tests (editor unit tests): opening an ordered layer stack; reordering layers; the overridden-by-layer view shows which layer wins. **Accept:** red.
- [ ] T19.2.2 Implement layer stacks in editor core and both heads. **Accept:** tests green; both heads open a two-layer stack.
- [ ] T19.2.3 Support drag and drop of files onto the window (desktop and web) if Avalonia exposes it on both; otherwise record the gap. **Accept:** works, or the gap is in Open questions.

### F19.3 Smart search and filters

- [ ] T19.3.1 Write the failing tests (editor unit tests): search by path substring and fuzzy match, by description text; filter by `$type`, deprecated, has-errors and defining layer; group counts in the tree. **Accept:** red.
- [ ] T19.3.2 Build the search box and filter chips. **Accept:** manual check in both heads.

### F19.4 Two-way references

- [ ] T19.4.1 Write the failing tests (editor unit tests): "used by" (reverse references, including aliases inside raw composite values) and "uses" (the alias chain to the final value, showing each step). **Accept:** red.
- [ ] T19.4.2 Build the references pane: alias chain with the resolved value at each step, clickable to navigate; "used by" list. **Accept:** navigating a three-step chain works in both heads.

### F19.5 Rich previews and the color picker

- [ ] T19.5.1 Write the failing tests (editor unit tests): the preview model per official type: `color` (swatch from `srgb` components or `hex`), `dimension` and `duration` (value plus unit), `cubicBezier` (curve), `fontWeight` (number or named value), `shadow`, `gradient`, `border`, `typography`, `transition`, `strokeStyle` (structured summary); unknown and non-standard types stay raw JSON. **Accept:** red.
- [ ] T19.5.2 Implement the richer previews (`color` swatch, `cubicBezier` curve, `gradient` strip, `shadow` sketch), reading raw JSON until Phase 10 provides typed values. **Accept:** previews match the values in a fixture file; colors outside `srgb` show a labelled fallback, not a wrong color.
- [ ] T19.5.3 Use a color picker (Avalonia's `ColorPicker`, a separate package that needs the owner's approval) for `srgb` colors once Phase 10 color writing exists. **Accept:** gated behind Phase 10.

### F19.6 Structural and description editing

- [ ] T19.6.1 Write the failing tests (editor unit tests): description edit; an alias picker that offers only tokens of a compatible type and refuses cycles; add token or group (path, type, value); rename and move with a preview of the aliases that will be rewritten; delete refused when referenced, showing the referrers; a rename that touches several layers marks all of them dirty. **Accept:** red.
- [ ] T19.6.2 Implement through Phase 03's structural and metadata edits. **Accept:** rename in the UI rewrites aliases in all open layers; refused edits show the library's error text.

### F19.7 External changes (desktop)

- [ ] T19.7.1 Write the failing tests (change events, integration-tagged): a file changed on disk while open and not dirty reloads in place through Phase 07; while dirty, the user is asked. **Accept:** red.
- [ ] T19.7.2 Implement using `TokenFileWatcher` and `ApplyPendingChanges()` once per frame on the UI thread; disabled on the web head (`[UnsupportedOSPlatform("browser")]`). **Accept:** tests green; the web head compiles without the watcher.

### F19.8 Visual regression

- [ ] T19.8.1 Add the desktop head's `--snapshot` renders of the editor's main states, in both themes, to CI as a visual smoke (compared against committed PNGs with a tolerance). **Accept:** a deliberate layout change fails the check.

## Done when

- Every feature above works in both heads with zero trim or AOT warnings, logic lives in editor core with unit tests, and `CHANGELOG.md` `[Unreleased]` notes each addition.

## Decisions

- Chose to keep each expansion as its own feature so it can ship one at a time after the minimal editor.

## Open questions

- [x] Which expansions first once Phase 04 ships? Recommendation: undo and redo (F19.1), then search (F19.3), then structural editing (F19.6). Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): undo and redo (F19.1), then search (F19.3), then structural editing (F19.6).
