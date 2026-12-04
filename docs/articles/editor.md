# Token editor

> **Experimental.** The token editor works for creating, opening, browsing, adding, deleting, renaming, editing values and saving, but it is minimal, and it is
> still being checked by hand on each operating system. Richer editing is planned in Phase 19.

The token editor is a small standalone app for looking at and changing a DTCG token file without opening it as JSON. It
is built on the library, so it shows exactly what a game that loads the same file gets, and it saves through the same
writer, so a file opened and saved keeps every byte it did not change.

It is built with [Avalonia](https://avaloniaui.net/) and runs on the desktop (Windows, Linux and macOS) and in the
browser, at <https://kaltinril.github.io/AmberIndex/editor/>. Both are the same editor. It has light and dark themes,
which follow the system until you switch with the sun or moon button in the header.

## What it does

- **Opens one token file.** On the desktop, the file named on the command line opens at startup. **Open...** shows the system's open dialog for any other (in the browser, see [In the browser](#in-the-browser)). A file with problems still opens, with its problems listed.
- **Creates a new file.** **New** starts an empty token file, `untitled.tokens.json`, holding exactly what `TokenDocument.Create()` writes: `{}` and a line break. It has no file on disk until you save it.
- **Shows the file as a tree** of groups and tokens, in the file's order. Groups start collapsed; a click on a group selects it and opens or closes it, and the Right and Left arrow keys open and close the selected group. Rows are marked `error`, `deprecated` or `inherited` (a token that exists only through `$extends`), and a color shows a swatch. The tree stays fast with thousands of tokens in one group.
- **Shows the selected token or group:** its path, type, value, `$description`, whether it is deprecated and why, its `$extensions` as JSON (read-only), and its problems. A `number` shows its resolved value. Any other type shows its value as JSON, as written. An inherited token says where to edit it instead.
- **Lists every problem in the file,** the same list `TokenSet.Errors` gives (see [Errors and Strict](errors-and-strict.md)), in a list you can collapse. Clicking a problem selects its token.
- **Edits values.** A `number` token takes a number in a field that refuses anything else. Every other token takes one JSON value. **Apply** changes only that value's text in the file. An edit the library refuses, such as one that would leave invalid JSON or an alias pointing nowhere, shows the library's reason and leaves the file unchanged.
- **Adds tokens and groups.** The add form under the value editor adds to the selected group, to the group of the selected token, or to the top level of the file when nothing is selected; its heading says which. A token takes a name, a type (such as `number`), a value (one JSON value, or an alias such as `{Enemy.Speed}`) and an optional description; **Add group** takes only the name. The new token or group is written like its neighbours and selected.
- **Deletes and renames.** **Delete** removes the selected token, or the selected group with everything in it, and selects its neighbour. **Rename** gives it the name in the box beside the button and rewrites every alias, `$ref` and `$extends` in the file that names it or anything in it.
- **Refuses what the library refuses.** An add, delete or rename that would break the file, such as a name already taken, an invalid name, or a delete that would leave an alias pointing nowhere, shows the library's reason and leaves the file unchanged.
- **Saves in place.** **Save** writes the file over the one it opened, keeping a backup beside it until the write has finished. The header marks unsaved changes, and **New**, **Open...**, **Close** and closing the window ask before discarding them; **Keep editing** cancels.
- **Saves under a new name.** **Save as...** shows the system's save dialog, which asks before replacing an existing file, and later saves go to the file you chose. **Save** on a new file that was never saved does the same.

Saving writes the document's own text, as [Editing and saving](editing.md) describes: indentation, key order, number spelling, comments and line endings stay as they were, and only the values you changed are different.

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
checks each download. It opens the file named on the command line (if any), applies the steps given (select, edit,
add, rename, delete, save), writes a 1280 by 800 picture, prints how long a frame took, and exits; the exit code is 1
when the named file does not open. `--theme light` or `--theme dark` picks the theme (light by default):

```bash
AmberIndex.Editor.Desktop path/to/game.tokens.json --snapshot editor.png --theme dark --select Enemy.Speed
```

The apps README lists every step option.

## Limits

- **No move, and no property editing.** It does not move a token or group into another group, and does not edit an existing token's `$type`, `$description` or other properties.
- **Delete does not ask, and there is no undo.** A deleted token or group is gone from the open file at once; the file on disk changes only when you save, so to get it back, **Close**, discard the changes and open the file again.
- **One file at a time.** It opens a single file, not a stack of [layers](layers.md).
- **An alias is edited as text.** The value box shows the alias as written (`{Enemy.Speed}`) and the details show the value it resolves to. Applying it unchanged keeps the alias; typing a plain value writes that value in place of the alias.
- **Types other than `number` are edited as JSON.** A color, a dimension or any other type is typed as its JSON value.
- **Keep the `.tokens.json` extension.** A name typed in the save dialog without an extension may be saved with only `.json`, or as typed, depending on the system's dialog.
- **Safari is untested.** The browser editor is checked in Chromium browsers and Firefox.
