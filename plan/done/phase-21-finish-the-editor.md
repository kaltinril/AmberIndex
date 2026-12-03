# Phase 21: Finish the standalone editor

> **Status**: Complete

**Goal:** The standalone editor meets the owner's bar, "load, edit, create and save token files in an easy-to-use UI": a user creates a new token file, adds, deletes and renames tokens and groups, edits values and saves, in a decent theme. Today it loads, browses, edits values and saves (Phase 04).

**Design doc:** Requirements table, Gum tool row ("an embedded editor panel that adds and edits tokens"); Writing token files ("structural edits with the editor panel"). Beyond design doc; owner-approved (Victor may review it through a GitHub issue), like Phase 04.

**Depends on:** Phase 04 (the editor core and the desktop head); Phase 03's structural edits (`TokenDocument.Create`, `AddToken`, `AddGroup`, `Delete`, `TokenSet.Rename`), which exist.

**Can run in parallel with:** Phases 19 and 11; logic lands in `AmberIndex.Editor.Core` first so both reuse it.

## Scope

- Create a new, empty token file and save it where the user chooses.
- Add a token (path, type, value, optional description) and a group; delete a token or group; rename a token or group, the library rewriting the aliases.
- A decent theme: readable layout, spacing, focus and hover states and dialogs on the Dark Pro base the editor already uses.

### Out of scope

- The rest of Phase 19: undo and redo, layer stacks, search, references, rich previews, external-change reload, visual regression, and F19.6's remaining parts (description editing, the alias picker, move with a preview, multi-layer rename).
- The Avalonia panel (Phase 11) and the browser head (blocked upstream, Phase 04 T04.2.4).
- Any token-file semantics: the editor calls the library's edit API and never writes token text itself.

## Features

### F21.1 New file

- [x] T21.1.1 Write the failing tests (editor unit tests): a new document opens empty and clean; Save As writes `TokenDocument.Create()`'s bytes through `IFileAccess`; reopening it gives the same bytes. **Accept:** red.
- [x] T21.1.2 Implement New and Save As in the editor core (`IFileAccess` gains a save-as pick) and the desktop head (a native save dialog beside the open dialog). **Accept:** tests green; a file created and saved from the desktop head loads in the library.

### F21.2 Add and delete

- [x] T21.2.1 Write the failing tests (editor unit tests, edit before/after): adding a token under the selected group with a type, value and description, and adding a group, give `AddToken`'s and `AddGroup`'s bytes; deleting a token or group gives `Delete`'s bytes; a refused add or delete (an existing path, a referenced token) shows the library's error and changes nothing. **Accept:** red.
- [x] T21.2.2 Implement the add and delete commands and their forms in the editor core and the desktop head, keeping the selection on the new node or the deleted node's neighbour. **Accept:** tests green.

### F21.3 Rename

- [x] T21.3.1 Write the failing tests (editor unit tests, edit before/after): renaming a token or group gives `TokenSet.Rename`'s bytes with every alias rewritten; a refused rename (an existing path, an invalid name) shows the error and changes nothing. **Accept:** red.
- [x] T21.3.2 Implement rename in the editor core and the desktop head. **Accept:** tests green.

### F21.4 Theme

- [x] T21.4.1 Decide the look within the Dark Pro theme (spacing, type scale, focus and hover states, the add and rename dialogs), with a `--snapshot` of each screen before and after. **Accept:** decision recorded in Decisions below.
- [x] T21.4.2 Apply it to every screen and dialog of the desktop head. **Accept:** snapshots match the decision; no new trim or AOT warnings.

## Done when

- From an empty start the desktop head creates a file, adds groups and tokens, renames and deletes some, edits values and saves; the saved bytes equal what the library's edits produce.
- Editor-core tests cover every command; full `dotnet test` green; the desktop AOT publish stays green on all three RIDs.
- `docs/articles/editor.md` drops its "values only" limit; `CHANGELOG.md` `[Unreleased]` notes the editor.

## Decisions

- Structural edits go only through the core's existing `AddToken`, `AddGroup`, `Delete` and `Rename`; the editor never writes token text itself (as in Phase 04).
- New shows the document `TokenDocument.Create()` returns (not its bytes reloaded), so later adds use its default formatting (two-space indent, LF). It is named `untitled.tokens.json` (`IsUntitled`) until its first save, and Save on it asks where, as Save As does.
- The editor core runs one file command at a time (open, new, close, save, save as); one asked for meanwhile returns `false`. The system dialogs leave the window live, and the file-system head saves into the file it last opened or saved as, so an open or save as finishing inside another command could point later saves at a file other than the one shown.
- Add, delete and rename live in the details pane, under the value editor, not in the tree or the top bar (the open question's recommendation): one place shares the edit message line, and the top bar is full. Rename and delete act on the selection; add puts the new token or group in the selected group, the selected token's group, or the top level (`EditorViewModel.AddParent`), and takes the value as the value box does (one JSON value, or `{alias}`, written as its JSON string); an empty type or description writes none.
- After an add or a rename the new path is selected, and a renamed group keeps its own and its groups' expanded state; after a delete the next item in its group is selected, else the one before, else its group. Delete asks nothing: the file changes only on Save, as for value edits.
- Every structural edit rebuilds the tree when it returns, whether or not the set raised an event, because adding or deleting an empty group changes no resolved value and raises none.
- Save As onto an existing file writes into it in place (`InPlaceFileWriter.Write`, keeping attributes and links); a new name is created with `FileMode.CreateNew` (`InPlaceFileWriter.Create`). The system's save dialog asks before replacing a file; the Windows dialog sets no default extension, because the documented `lpstrDefExt` appends only three characters.
- The look (T21.4.1) stays inside Dark Pro and adds no colour beyond the editor's existing error red and warning amber. One spacing scale: 4 between a field's label and its box, 8 between controls in a row and between rows, 16 at the window's edge, between panes, inside a pane and between sections; every button and text box is 32 high, every button 96 wide. Three type sizes: titles 12 px medium, upper case and muted (TOKENS, DETAILS, PROBLEMS and the details sections); body the theme's 14 px; secondary 12 px muted (field labels, hints, counts, type badges, pills, problem locations).
- Focus, hover and selection are the theme's own: the accent (`#007ACC`) focus ring, the hover fill and border (`Surface2`, `BorderHover`), and the tree's `AccentDark` selection (`Accent` while the list has focus). The accent-filled Save also draws its border in the text colour when focused, because an accent ring vanishes against an accent fill. A refused edit shows as a red callout (the error red on a tinted fill, as the details' problem callouts) at the end of the section whose button was used.
- The details pane is three sections divided by rules: the read-only details (a 128 px label column); EDIT, the value box with Apply and the name box with Rename and Delete; and ADD, with its target beside the title, name and type then value and description in two columns, and Add token and Add group at the right edge. Form fields put their label above the box. Long details scroll, with a lane kept free for the scroll bar; the tree list takes its scroll bar's place while the whole tree fits; a problem row wraps so its whole message shows; the unsaved-changes prompt is a card in the middle of the details pane, which it dims.
