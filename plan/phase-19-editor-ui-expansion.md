# Phase 19: Editor UI expansion

> **Status**: Partial. Done: undo and redo (F19.1), drag and drop of files (T19.2.3; the browser's drop is not yet tried in a real browser), search and filters (F19.3), references (F19.4), typed editors with previews and the color picker (F19.5), structural and metadata editing (F19.6 except T19.6.3), the typed value editors (F19.9), the app shell (F19.10) and the library's verbatim Duplicate and reference paths (F19.11). Open: layer stacks (T19.2.1, T19.2.2), the rename and move preview (T19.6.3), reloading files changed outside the editor (F19.7), visual regression in CI (F19.8), and the owner question on a type-plus-value edit (Open questions).

**Goal:** The minimal standalone editor from Phase 04 grows into a full token editor: undo and redo, layer stacks, smart search, two-way references, rich previews by type, structural editing, reloading files changed outside the editor, and visual regression checks, still Native AOT, WebAssembly and OS-agnostic. The owner widened it (2026-12-03) to the standards, staples and conveniences of the UI tools game and UI developers use, so a non-coder never needs to read JSON.

**Design doc:** Requirements table, Gum tool row ("an embedded editor panel that adds and edits tokens"); Writing token files, build order ("structural edits with the editor panel"). Owner-requested standalone editor work: beyond design doc; owner-approved, and Victor may review it through a GitHub issue.

**Depends on:** Phase 04 (editor core, both heads); Phase 03 structural edits (F03.5 to F03.8) for F19.6; Phase 07 for F19.7; Phase 10 for the typed editors and the color picker.

**Can run in parallel with:** Phase 11 (both build on `AmberIndex.Editor.Core`; logic added here lives in editor core so the panel can reuse it).

**Why an extra phase:** the owner asked to start the editor simple and expand later; these features were cut from Phase 04 so its first version stays small.

## Scope

- Every feature cut from Phase 04 (its Decisions list the original task IDs), each built in editor core first with unit tests, then in both heads.
- The owner's 2026-12-03 additions (Decisions): typed form editors for every official type, the app shell's conveniences, and the library's verbatim Duplicate and `$ref`-aware reference paths.

### Out of scope

- The Avalonia panel inside the Gum tool (Phase 11).
- Any token-file semantics beyond the library's read and edit API.
- Mobile heads and designer features outside the spec (as in Phase 04).

## Features

### F19.1 Undo and redo

- [x] T19.1.1 Write the failing tests (editor unit tests): ten mixed edits then ten undos give the original bytes; redo re-applies them exactly. **Accept:** red. Done: `UndoRedoTests`.
- [x] T19.1.2 Implement undo and redo as document-text snapshots (or inverse edits) per document, so undo is exact to the byte. **Accept:** tests green. Done: `EditorViewModel.History.cs`: each step keeps the byte spans it changed and reloads the whole text; at most 1,000 steps; open, new, close and an edit made outside the view model clear the history; an edit made of several library calls rolls back whole; `IsDirty` compares bytes with the saved text. Toolbar tooltips name the step and the shortcut.

### F19.2 Layer stacks and drag and drop

- [ ] T19.2.1 Write the failing tests (editor unit tests): opening an ordered layer stack; reordering layers; the overridden-by-layer view shows which layer wins; the search filter by defining layer; a rename that touches several layers marks all of them dirty. **Accept:** red.
- [ ] T19.2.2 Implement layer stacks in editor core and both heads. **Accept:** tests green; both heads open a two-layer stack.
- [x] T19.2.3 Support drag and drop of files onto the window (desktop and web) if Avalonia exposes it on both; otherwise record the gap. **Accept:** works, or the gap is in Open questions. Done: a token file dropped on the window opens through the toolbar's open, asking first about unsaved changes; in the browser through `PickerFileAccess.OpenDroppedAsync` (`PickerFileAccessTests`), saved by download. The browser's drop is tested headless only, not yet by hand in a browser.

### F19.3 Smart search and filters

- [x] T19.3.1 Write the failing tests (editor unit tests): search by path substring and fuzzy match, by description text; filter by `$type`, deprecated and has-errors; group counts in the tree. **Accept:** red. Done: `FilterTests`, `TreeCommandTests`. The defining-layer filter waits for layer stacks (T19.2.1).
- [x] T19.3.2 Build the search box and filter chips. **Accept:** manual check in both heads. Done: the search box (Ctrl+F) at the top of the tree pane with the match count, chips for a type, Deprecated and Errors, matches ranked (substring before fuzzy) and highlighted, the groups above a match expanded and the expansion restored on clearing; Expand all, Collapse all; `TreeInteractionTests`, `UiSnapshotTests`.

### F19.4 Two-way references

- [x] T19.4.1 Write the failing tests (editor unit tests): "used by" (reverse references, including aliases inside raw composite values) and "uses" (the alias chain to the final value, showing each step). **Accept:** red. Done: `ReferencesTests`, following curly aliases and `$ref` pointers.
- [x] T19.4.2 Build the references pane: alias chain with the resolved value at each step, clickable to navigate; "used by" list. **Accept:** navigating a three-step chain works in both heads. Done: the inspector's Uses and Used by lists, each row clickable; Go to target on an alias chip (`InspectorTests`).

### F19.5 Rich previews and the color picker

- [x] T19.5.1 Write the failing tests (editor unit tests): the preview model per official type: `color` (swatch from `srgb` components or `hex`), `dimension` and `duration` (value plus unit), `cubicBezier` (curve), `fontWeight` (number or named value), `shadow`, `gradient`, `border`, `typography`, `transition`, `strokeStyle` (structured summary); unknown and non-standard types stay raw JSON. **Accept:** red. Done: `TypedValueTests` (core), `TypedValuesTests` and the `ValueEditors/` tests (UI).
- [x] T19.5.2 Implement the richer previews (`color` swatch, `cubicBezier` curve, `gradient` strip, `shadow` sketch) from the library's typed values. **Accept:** previews match the values in a fixture file; colors outside `srgb` never show a wrong color. Done: swatches in the tree and inspector, the bezier curve, the gradient strip, the shadow, border and stroke previews and the typography sample (`ValueEditorRenderTests`); a color in another space shows the library's gamut-mapped sRGB conversion and is edited in its own components.
- [x] T19.5.3 Use a color picker (Avalonia's `ColorPicker`, a separate package that needs the owner's approval) for `srgb` colors. **Accept:** the owner approves the package. Done: `Avalonia.Controls.ColorPicker` 12.1.6, approved by the owner (Decisions), in a flyout with alpha, hex and opacity (`ColorEditorTests`).

### F19.6 Structural and description editing

- [x] T19.6.1 Write the failing tests (editor unit tests): description edit; an alias picker that offers only tokens of a compatible type and refuses cycles; add token or group (path, type, value); move; duplicate; delete refused when referenced. **Accept:** red. Done: `MetadataEditTests`, `InspectorEditTests`, `AddDeleteTests`, `RenameTests`.
- [x] T19.6.2 Implement through Phase 03's structural and metadata edits. **Accept:** refused edits show the library's error text. Done: description, deprecation with a reason, type, alias (Make alias..., Change target..., an explicit Detach that writes the end of the chain's value as written), add (a dialog with typed defaults or an alias), rename (inspector, F2 or a slow click in the tree), move (Move to... or dragging a row onto a group), duplicate (Ctrl+D, the library's verbatim `Duplicate`, F19.11) and delete (an Undo toast); a refusal shows the library's reason in a toast (`InspectorTests`, `AddDialogTests`, `TreeInteractionTests`, `CommandWiringTests`).
- [ ] T19.6.3 Write the failing tests, then build a preview of the aliases a rename or move will rewrite, before it is applied. **Accept:** the preview lists exactly the references the library rewrites.

### F19.7 External changes (desktop)

- [ ] T19.7.1 Write the failing tests (change events, integration-tagged): a file changed on disk while open and not dirty reloads in place through Phase 07; while dirty, the user is asked. **Accept:** red.
- [ ] T19.7.2 Implement using `TokenFileWatcher` and `ApplyPendingChanges()` once per frame on the UI thread; disabled on the web head (`[UnsupportedOSPlatform("browser")]`). **Accept:** tests green; the web head compiles without the watcher.

### F19.8 Visual regression

- [ ] T19.8.1 Add the desktop head's `--snapshot` renders of the editor's main states, in both themes, to CI as a visual smoke (compared against committed PNGs with a tolerance). **Accept:** a deliberate layout change fails the check. Today `UiSnapshotTests`, `ShellSnapshotTests` and `ValueEditorRenderTests` draw the main states in both themes and check each frame in memory, without committed PNGs to compare against.

### F19.9 Typed value editors (owner, 2026-12-03)

- [x] T19.9.1 Write the failing tests (editor UI tests): every official type has a form editor that shows the typed value, commits the library's struct once per real change and never a no-op, and gives the bytes of the library's `SetValue`. **Accept:** red. Done: the `ValueEditors/` tests (`ValueEditorRoundTripTests`, `ValueEditorFactoryTests`, one per editor) and `NumberFieldTests`, `NumberExpressionTests`.
- [x] T19.9.2 Build the editors for all 13 official types with the raw JSON moved under the inspector's Advanced. **Accept:** a non-coder edits every official type without JSON; an alias or `$ref` inside a composite falls back to the raw JSON box. Done: `ValueEditorFactory`; `NumberField` with drag scrub, arrows, wheel, arithmetic and unit suffixes; colors with the picker, hex, alpha, per-space components and an explicit Convert to sRGB; font weights by name or number; a curve with presets; stroke keywords or dashes with a cap; shadow layers; gradient stops dragged on the strip.

### F19.10 App shell and conveniences (owner, 2026-12-03)

- [x] T19.10.1 Write the failing tests (editor UI tests): one command registry drives the shortcuts, the palette and the context menu; text boxes keep their editing keys; toasts time out and pause on hover; settings persist and survive a damaged file; recent files dedupe and drop missing files. **Accept:** red. Done: `Shell/` tests (`ShortcutInstallerTests`, `StandardGesturesTests`, `TextEditingGesturesTests`, `CommandPaletteTests`, `ToastQueueTests`, `ToastHostTests`, `SettingsTests`, `PersistenceTests`, `RecentFilesTests`, `WindowPlacementTests`), `CommandWiringTests`, `LayoutTests`.
- [x] T19.10.2 Build the shell and wire it into `MainView`. **Accept:** both heads. Done: standard shortcuts (Cmd on macOS; the browser keeps Ctrl+N, W and T), the command palette and Go to token, toasts, the tree's context menu, inline rename, drag to move with a drop label, the add dialog, a file tab with an unsaved dot, titles marking unsaved changes, resizable remembered panes, remembered theme and window placement, and the welcome screen with recent files (desktop).

### F19.11 Library: verbatim Duplicate and reference paths (owner, 2026-12-03)

- [x] T19.11.1 Write the failing tests (edit before/after; resolution): a duplicate keeps `$extensions`, `$extends`, unknown members, comments inside it and number text, and is refused with the document unchanged for a taken or invalid name or a copy that would add an error; `ReferencedPath` and `GetReferencedPaths()` name alias and `$ref` targets, inside composites too. **Accept:** red. Done: `Writing/DuplicateEditTests`, `Resolution/TokenListingTests`.
- [x] T19.11.2 Add `TokenDocument.Duplicate(string path, string newName)`, `TokenInfo.ReferencedPath` and `TokenInfo.GetReferencedPaths()`, and use them in the editor core (`DuplicateSelected`, the Uses chain and Used by). **Accept:** tests green; `PublicAPI.Unshipped.txt` lists them.

## Done when

- Every feature above works in both heads with zero trim or AOT warnings, logic lives in editor core with unit tests, and `CHANGELOG.md` `[Unreleased]` notes each addition.

## Decisions

- Chose to keep each expansion as its own feature so it can ship one at a time after the minimal editor.
- Owner (2026-12-03): make the editor "more user friendly" with "all the standards and staples and conveniences of UI tools that game devs and UI devs are accustomed to", after noting that a non-coder does not want to read JSON. This approved typed form editors for every official type with the raw JSON under Advanced (F19.9), the `Avalonia.Controls.ColorPicker` 12.1.6 package (T19.5.3), and the conveniences beyond the original list (F19.10): command palette, toasts, settings persistence, recent files, drag and drop, context menus, inline rename and an add dialog with typed defaults.
- Owner (2026-12-03): fix two limits. Duplicate dropped `$extensions` and unknown members, so it is now the library's verbatim `TokenDocument.Duplicate`; references ignored `$ref`, so they now follow `TokenInfo.ReferencedPath` and `GetReferencedPaths()` (F19.11).
- The defaults the session chose while building this (undo design, delete with an Undo toast, focus-loss commits, Escape, Detach, drop targets, typed defaults, code-built editors, color rounding, unit switches) are in `project_decisions.md`, Plan governance, tagged (default, coordinator).

## Open questions

- [x] Which expansions first once Phase 04 ships? Recommendation: undo and redo (F19.1), then search (F19.3), then structural editing (F19.6). Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): undo and redo (F19.1), then search (F19.3), then structural editing (F19.6).
- [ ] **Q37** Changing a token's type to one its value does not fit (a `number` to `dimension`, say) is refused today, because the library has no edit that changes `$type` and `$value` together atomically, so the user edits the raw JSON under Advanced first. Should the library gain an atomic type-plus-value edit (a new public API) so the inspector can convert in one step? Recommendation: yes, a `TokenDocument` edit taking the type and the new value together, refused as one; the editor then offers the type's default value or a converted one.
