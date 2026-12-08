# Token editor

> **Experimental.** The token editor creates, opens, browses, searches and edits token files and saves them, but it is
> still being checked by hand on each operating system. Layer stacks and reloading a file changed outside the editor
> are planned in Phase 19.

The token editor is a standalone app for looking at and changing a DTCG token file without reading or writing JSON. It
is built on the library, so it shows exactly what a game that loads the same file gets, and it saves through the same
writer, so a file opened and saved keeps every byte it did not change.

It is built with [Avalonia](https://avaloniaui.net/) and runs on the desktop (Windows, Linux and macOS) and in the
browser, at <https://kaltinril.github.io/AmberIndex/editor/>. Both are the same editor. It has light and dark themes,
which follow the system until you switch with the sun or moon button in the toolbar; the editor remembers your choice.

## The window

- **Toolbar.** The open file as a tab, with a dot while it has unsaved changes and a button to close it; **New**, **Open...**, **Save as...**, **Undo** and **Redo** (their tooltips name the step and the shortcut), **Add**, **Save**, the command palette and the theme button. The window title, and in the browser the tab's title, reads `name* - AmberIndex Editor` while there are unsaved changes.
- **Tree.** The file's groups and tokens, in the file's order, with a search box and filters at the top (see [Searching](#searching)).
- **Inspector.** One card for the selected token or group (see [Editing a token](#editing-a-token)).
- **Problems.** Every error and warning in the file, the same list `TokenSet.Errors` gives (see [Errors and Strict](errors-and-strict.md)). Clicking one selects its token. The panel can be resized and closed (Ctrl+J).
- **Status bar.** The outcome of the last file command, or the open file's state.

The tree's width and the problems panel's height can be dragged, and the editor remembers them. With no file open,
the welcome screen offers **Open**, **New** and, on the desktop, the recent files.

## Opening and saving

- **Open.** On the desktop, the file named on the command line opens at startup. **Open...** (Ctrl+O) shows the system's open dialog, and dropping a token file anywhere on the window opens it too. A file with problems still opens, with its problems listed. In the browser, see [In the browser](#in-the-browser).
- **New.** **New** (Ctrl+N) starts an empty token file, `untitled.tokens.json`, holding exactly what `TokenDocument.Create()` writes: `{}` and a line break. It has no file on disk until you save it.
- **Save in place.** **Save** (Ctrl+S) writes the file over the one it opened, keeping a backup beside it until the write has finished.
- **Save under a new name.** **Save as...** (Ctrl+Shift+S) shows the system's save dialog, which asks before replacing an existing file, and later saves go to the file you chose. **Save** on a new file that was never saved does the same.
- **Unsaved changes.** **New**, **Open...**, **Close** (Ctrl+W), dropping a file and closing the window ask before discarding them; **Keep editing** cancels.

Saving writes the document's own text, as [Editing and saving](editing.md) describes: indentation, key order, number spelling, comments and line endings stay as they were, and only what you changed is different.

## Browsing

Groups start collapsed. A click on a group selects it and opens or closes it; the Right and Left arrow keys open and
close the selected group, and Enter works as in a file tree. Each row shows a type icon, or a swatch for a color;
groups show how many tokens they hold. Rows are marked `error`, `deprecated` or `inherited` (a token that exists only
through `$extends`). **Expand all** and **Collapse all** sit above the tree. The tree stays fast with thousands of
tokens in one group.

Right-click a row for **Rename**, **Duplicate**, **Delete**, **Copy path**, **Copy as alias** (`{Enemy.Speed}`),
**Copy value**, **Add token here**, **Add group here**, **Move to...**, **Expand all** and **Collapse all**, each with
its shortcut.

## Searching

The search box (Ctrl+F) filters the tree as you type. It matches a token's or group's name, path or description, and
also paths that hold the letters you type in order (`espd` finds `Enemy.Speed`), ranked below the plain matches. The
chips beside it narrow the tree to one type, to deprecated tokens or to tokens in error. The match count shows in the
box, matching text is highlighted, and the groups above a match open. Escape or the box's cross clears the search and
puts the tree back as it was.

To jump straight to a token, **Go to token** (Ctrl+P) finds it by typing part of its path.

## Editing a token

The inspector shows the selected token's name, path (with a copy button), type, value, description, deprecation,
problems and references, and edits each of them in place. An edit the library refuses, such as a name already taken or
one that would leave an alias pointing nowhere, shows the library's reason in a notice and leaves the file unchanged.

- **Name.** Type a new name and press Enter, or press F2 (or click a selected token's name again, slowly) to rename it in the tree; Enter commits and Escape cancels. A rename rewrites every alias, `$ref` and `$extends` in the file that names the token or group or anything in it.
- **Type.** A dropdown of the official DTCG types, plus **Inherit** (no `$type` of its own: it takes its group's or its alias target's type). An unofficial type the file uses is listed too. A value that fits the new type keeps its text. One that does not is converted in the same edit (`16` becomes `16px`, `4px` becomes `4`, `120` becomes `120ms`), with a notice offering **Undo**; when no conversion keeps it, the editor asks before replacing it with the new type's default.
- **Value.** A form for the token's type (below), or for an alias, a chip naming the target (see [Aliases](#aliases)).
- **Description** and **Deprecated** (with a reason). Each is written when its box loses the keyboard; Escape puts back what the file says.
- **Problems** of the selected token, and **Uses** (the alias chain down to the final value) and **Used by** (every token that names this one through an alias or a `$ref` pointer, also inside composite values). Click a row to go to that token.
- **Advanced.** The value as raw JSON, with **Apply**, and the token's `$extensions` as written. Use it for types without a form and for anything the form cannot express.

A value typed into a form is written to the token it was typed for even when the click that ends it selects another
row. A form never writes a value equal to the one shown, so looking at a token never marks the file as changed.

A group's inspector shows how many tokens it holds and **Add token** and **Add group** buttons. A token that exists
only through `$extends` says where to edit it instead.

### Value forms

Every official type has its own form:

| Type | Form |
|---|---|
| `number` | A number field |
| `dimension` | A number field and a `px` or `rem` unit; typing `1.5rem` sets both |
| `duration` | A number field and an `ms` or `s` unit |
| `color` | A swatch that opens a color picker (with alpha), a hex box and an opacity percentage for `srgb`. `srgb` channels show as 0 to 255, with a switch to 0 to 1 the editor remembers; a channel you type reads back as the same byte, and one you leave alone is never rewritten. A color in another space is edited through that space's own components and converted only when you click **Convert to sRGB**; its swatch shows the library's conversion to sRGB. A color written as a hex string stays one: each channel you set is stored as a whole byte. A `hex` fallback the color has is kept in step |
| `fontFamily` | The names in fallback order, each renamed, moved or removed in place, and a box that adds one |
| `fontWeight` | A weight by name (such as `bold`) or by number |
| `cubicBezier` | The curve with two draggable handles, the CSS presets (`ease`, `ease-in`, ...) and the four coordinates |
| `strokeStyle` | A keyword (`solid`, `dashed`, ...) or a dash pattern with a line cap |
| `border` | Color, width and style |
| `shadow` | One or more shadow layers, with a preview |
| `gradient` | A strip whose stops you drag, with each stop's color and position |
| `transition` | Duration, delay and the timing curve with its presets |
| `typography` | Font family, size, weight, letter spacing and line height, with a sample |

Every number field can be dragged to scrub the value (hold Shift for ten times the step, Ctrl or Alt for a tenth),
stepped with the Up and Down arrow keys or the mouse wheel, and takes simple arithmetic such as `12*2`. Changing a
unit keeps the number (`16px` becomes `16rem`), since the size of a rem is the platform's.

A composite value that holds an alias or a `$ref` inside it, a type outside the official set, and a value whose type
does not resolve are edited as JSON instead, so nothing is flattened or lost.

### Aliases

An alias token shows a chip naming its target with the value it resolves to:

- **Change target...** opens a searchable list of tokens of a compatible type. Tokens that would make a cycle are not offered.
- **Go to target** selects the target token.
- **Detach** replaces the alias with the value at the end of its chain, written as that token writes it.

**Make alias...** on a token with a value turns it into an alias, through the same list.

## Adding, moving and deleting

- **Add.** **Add** in the toolbar, **Add token** or **Add group** on a group, or **Add token here** in the right-click menu opens the add dialog: a name, a type (**Inherit** or an official type), the value through the type's form, starting from a default (black, `0px`, `0ms`, ...) or an alias to a token of that type, and an optional description. Enter adds, Escape cancels, and a refusal shows in the dialog. The new token or group goes into the selected group, the selected token's group, or the top level, is written like its neighbours, and is selected.
- **Move.** Drag a row onto a group to move it there; a label follows the pointer and the target group is outlined. Dropping onto a token moves into that token's group, and dropping below the rows moves to the top level. **Move to...** picks the group from a list instead. A move rewrites every alias, `$ref` and `$extends` that names what moved.
- **Duplicate.** **Duplicate** (Ctrl+D) copies the selected token or group, with everything it holds, right after it under a new name. The copy is the original's text, so `$extensions`, unknown members and comments inside it come along, and its aliases keep naming what they named.
- **Delete.** **Delete** (Del) removes the selected token, or the selected group with everything in it, and selects its neighbour. A notice offers **Undo**. A delete that would leave an alias pointing nowhere is refused.

## Undo and redo

**Undo** (Ctrl+Z) and **Redo** (Ctrl+Y or Ctrl+Shift+Z) step through every edit, putting back the file's exact bytes,
and select what was selected at that step. Undoing back to the saved file clears the unsaved mark. Opening, starting or
closing a file clears the history.

## Commands and shortcuts

Every command is in the command palette (Ctrl+Shift+P or Ctrl+K), which shows each one's shortcut. On macOS the
shortcuts use Cmd instead of Ctrl. While you type in a text box, the box keeps its own editing keys (copy, paste, undo
of the typing).

| Shortcut | Command |
|---|---|
| Ctrl+N | New |
| Ctrl+O | Open... |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save as... |
| Ctrl+W | Close |
| Ctrl+Z | Undo |
| Ctrl+Y, Ctrl+Shift+Z | Redo (Cmd+Shift+Z first on macOS) |
| Ctrl+F | Search the tree |
| Ctrl+Shift+P, Ctrl+K | Command palette |
| Ctrl+P | Go to token |
| F2 | Rename |
| Del | Delete (also Cmd+Backspace on macOS) |
| Ctrl+D | Duplicate |
| Ctrl+Shift+C | Copy path |
| Ctrl+J | Show or hide the problems panel |
| Escape | Close the open dialog, palette, rename or search |

Notices in the corner report saves, failed saves, deletes and moves (with **Undo**), duplicates, copies, refused edits
and undo or redo. They close by themselves after a few seconds (errors and notices with a button stay longer), and
hovering over one keeps it open.

## Settings

The editor remembers the theme, the window's position and size (moved back onto a screen if that screen is gone), the
tree's width, the problems panel's height and whether it is open, the color channel scale, the recent files and the last folder. On the desktop
they are in `AmberIndex/editor-settings.json` in your user application data folder (`%APPDATA%` on Windows,
`~/.config` on Linux, `~/Library/Application Support` on macOS); a damaged file is ignored and the defaults used. In
the browser they are in the page's local storage.

The recent files list (desktop only) keeps the last ten files, drops files that no longer exist, and treats paths that
differ only in case as one file on Windows and macOS.

## Download

From `0.2.0` on, the [GitHub Release](https://github.com/kaltinril/AmberIndex/releases) has the editor as a Native AOT program that needs no .NET installed: `AmberIndex.Editor-<version>-win-x64.zip`, `-linux-x64.zip` and `-osx-arm64.zip` (macOS on Apple silicon). Unzip it anywhere and run `AmberIndex.Editor.Desktop` (`AmberIndex.Editor.Desktop.exe` on Windows) from its folder, keeping the libraries beside it; a token file named on the command line opens at startup. On macOS it is a plain program, not an app bundle, so start it from Terminal.

Every zip is built by the repository's release workflow on GitHub Actions, never on a developer's machine, and carries a GitHub build provenance attestation that ties it to that workflow run; the release's `SHA256SUMS.txt` lists each zip's SHA-256. To check a download:

```bash
gh attestation verify AmberIndex.Editor-<version>-win-x64.zip --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main
```

> [!WARNING]
> The editor is not code-signed yet. Windows SmartScreen may warn before it runs ("More info", then "Run anyway"), and macOS Gatekeeper blocks a downloaded program until you allow it (System Settings > Privacy & Security > Open Anyway, or `xattr -dr com.apple.quarantine <folder>`).

## In the browser

Open <https://kaltinril.github.io/AmberIndex/editor/>. Nothing is installed, and your token files stay on your machine:
the editor runs in the page and reads and writes only the files you pick. Opening and saving depend on the browser:

| Browser | Open | Save | Save as |
|---|---|---|---|
| Chrome, Edge and other Chromium browsers | The system's open dialog | Writes back into the opened file (the browser asks once for permission to edit it) | The system's save dialog; later saves write to the file you chose |
| Firefox, Safari | The browser's file picker | Downloads the file under its name | Downloads it under the suggested name; later saves download too |

A downloaded file holds exactly the editor's bytes, so line endings and encoding do not change. The browser editor
needs Firefox 91, Safari 16.4, Chrome 113 or later. Leaving or reloading the page with unsaved changes asks first.

Browsers keep some shortcuts for themselves. The editor takes its own shortcuts, such as Ctrl+S, Ctrl+O, Ctrl+P and
Ctrl+F, from the browser, but no browser lets a page use Ctrl+N, Ctrl+W or Ctrl+T, so use **New** in the toolbar, the
file tab's close button or the palette instead. Firefox keeps Ctrl+Shift+P for a private window; use Ctrl+K for the
palette there. A file dropped on the page opens, and saving it downloads it, since the browser gives the page no way to
write back to a dropped file. The browser has no recent files list, because a browser gives a page no path it could
open again.

## Run it from source

The editor lives in the repository's `apps/` folder, with its own solution, so the library's build never depends on
Avalonia. The solution includes the browser version, which needs the .NET WebAssembly build tools once. From a clone of
the repository:

```bash
dotnet workload install wasm-tools
dotnet build apps/AmberIndex.Editor.slnx
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -- path/to/game.tokens.json
```

The path is optional. Without it the editor starts empty, **New** starts a file, and **Open...** picks one.
`dotnet run --project apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj` serves the browser version locally
instead.

The desktop app also publishes with Native AOT, as a native program that needs no .NET runtime installed.
Give the runtime identifier of the system (`win-x64`, `linux-x64` or `osx-arm64`):

```bash
dotnet publish apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -r win-x64 -o artifacts/editor-aot
```

A Native AOT publish needs the platform's native linker (on Windows, the Visual Studio C++ build tools). The
repository's [apps README](https://github.com/kaltinril/AmberIndex/blob/main/apps/README.md) has the details,
including how to publish the browser version.

## Off-screen snapshots

`--snapshot <out.png>` draws the editor into a PNG without showing a window or needing a display, which is how CI
checks each download. It opens the file named on the command line (if any), applies the steps given (select, edit the raw JSON value,
add, rename, delete, save), writes a 1280 by 800 picture, prints how long a frame took, and exits; the exit code is 1
when the named file does not open. `--theme light` or `--theme dark` picks the theme (light by default):

```bash
AmberIndex.Editor.Desktop path/to/game.tokens.json --snapshot editor.png --theme dark --select Enemy.Speed
```

The apps README lists every step option.

## Limits

- **One file at a time.** It opens a single file, not a stack of [layers](layers.md).
- **No reload on outside changes.** A file changed by another program while it is open is not reloaded; close and open it again.
- **Dragging does not scroll.** While dragging a row, the tree does not scroll by itself; collapse groups or use **Move to...** for a distant target.
- **Right-click on empty space acts on the selection.** The menu on the tree's empty area applies to the selected row.
- **Keep the `.tokens.json` extension.** A name typed in the save dialog without an extension may be saved with only `.json`, or as typed, depending on the system's dialog.
- **Safari is untested.** The browser editor is checked in Chromium browsers and Firefox. Dropping a file onto the browser editor is covered by automated tests only.
