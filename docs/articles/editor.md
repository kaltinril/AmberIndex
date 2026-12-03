# Token editor

> **Experimental.** The token editor works for creating, opening, browsing, adding, deleting, renaming, editing values and saving, but it is minimal, and it is
> still being checked by hand on each operating system. Richer editing is planned in Phase 19.

The token editor is a small standalone app for looking at and changing a DTCG token file without opening it as JSON. It
is built on the library, so it shows exactly what a game that loads the same file gets, and it saves through the same
writer, so a file opened and saved keeps every byte it did not change.

It is built with [Gum](https://github.com/vchelaru/Gum) on KNI and runs on the desktop: Windows, Linux and macOS.

## What it does

- **Opens one token file.** The file named on the command line opens at startup. **Open...** shows the operating system's open dialog for any other. A file with problems still opens, with its problems listed.
- **Creates a new file.** **New** starts an empty token file, `untitled.tokens.json`, holding exactly what `TokenDocument.Create()` writes: `{}` and a line break. It has no file on disk until you save it.
- **Shows the file as a tree** of groups and tokens, in the file's order. Groups start collapsed, and a click on a group opens or closes it. Rows are marked `[error]`, `[deprecated]` or `[inherited]` (a token that exists only through `$extends`).
- **Shows the selected token or group:** its path, type, value, `$description`, whether it is deprecated and why, its `$extensions` as JSON (read-only), and its problems. A `number` shows its resolved value. Any other type shows its value as JSON, as written. An inherited token says where to edit it instead.
- **Lists every problem in the file,** the same list `TokenSet.Errors` gives (see [Errors and Strict](errors-and-strict.md)). Clicking a problem selects its token.
- **Edits values.** A `number` token takes a number in a field that refuses anything else. Every other token takes one JSON value. **Apply** changes only that value's text in the file. An edit the library refuses, such as one that would leave invalid JSON or an alias pointing nowhere, shows the library's reason and leaves the file unchanged.
- **Adds tokens and groups.** The add form under the value editor adds to the selected group, to the group of the selected token, or to the top level of the file when nothing is selected; its heading says which. A token takes a name, a type (such as `number`), a value (one JSON value, or an alias such as `{Enemy.Speed}`) and an optional description; **Add group** takes only the name. The new token or group is written like its neighbours and selected.
- **Deletes and renames.** **Delete** removes the selected token, or the selected group with everything in it, and selects its neighbour. **Rename** gives it the name in the box beside the button and rewrites every alias, `$ref` and `$extends` in the file that names it or anything in it.
- **Refuses what the library refuses.** An add, delete or rename that would break the file, such as a name already taken, an invalid name, or a delete that would leave an alias pointing nowhere, shows the library's reason and leaves the file unchanged.
- **Saves in place.** **Save** writes the file over the one it opened, keeping a backup beside it until the write has finished. The file line marks unsaved changes, and **New**, **Open...** and **Close** ask before discarding them.
- **Saves under a new name.** **Save as...** shows the operating system's save dialog, which asks before replacing an existing file, and later saves go to the file you chose. **Save** on a new file that was never saved does the same.

Saving writes the document's own text, as [Editing and saving](editing.md) describes: indentation, key order, number spelling, comments and line endings stay as they were, and only the values you changed are different.

## Download

From `0.2.0` on, the [GitHub Release](https://github.com/kaltinril/AmberIndex/releases) has the editor as a Native AOT program that needs no .NET installed: `AmberIndex.Editor-<version>-win-x64.zip`, `-linux-x64.zip` and `-osx-arm64.zip` (macOS on Apple silicon). Unzip it anywhere and run `AmberIndex.Editor.Desktop` (`AmberIndex.Editor.Desktop.exe` on Windows) from its folder, keeping the `Content` folder and libraries beside it; a token file named on the command line opens at startup. On macOS it is a plain program, not an app bundle, so start it from Terminal.

Every zip is built by the repository's release workflow on GitHub Actions, never on a developer's machine, and carries a GitHub build provenance attestation that ties it to that workflow run; the release's `SHA256SUMS.txt` lists each zip's SHA-256. To check a download:

```bash
gh attestation verify AmberIndex.Editor-<version>-win-x64.zip --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main
```

> [!WARNING]
> The editor is not code-signed yet. Windows SmartScreen may warn before it runs ("More info", then "Run anyway"), and macOS Gatekeeper blocks a downloaded program until you allow it (System Settings > Privacy & Security > Open Anyway, or `xattr -dr com.apple.quarantine <folder>`).

## Run it from source

The editor lives in the repository's `apps/` folder, with its own solution, so the library's build never depends on KNI
or Gum. From a clone of the repository:

```bash
dotnet tool restore
dotnet build apps/AmberIndex.Editor.slnx
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -- path/to/game.tokens.json
```

The path is optional. Without it the editor starts empty, **New** starts a file, and **Open...** picks one. On Linux the
open and save dialogs need `zenity` or `kdialog`.

The desktop app also publishes with Native AOT, as a native program that needs no .NET runtime installed.
Give the runtime identifier of the system (`win-x64`, `linux-x64` or `osx-arm64`):

```bash
dotnet publish apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -r win-x64 -o artifacts/editor-aot
```

A Native AOT publish needs the platform's native linker (on Windows, the Visual Studio C++ build tools). The
repository's [apps README](https://github.com/kaltinril/AmberIndex/blob/main/apps/README.md) has the details.

## Limits

- **No move, and no property editing.** It does not move a token or group into another group, and does not edit an existing token's `$type`, `$description` or other properties.
- **Delete does not ask, and there is no undo.** A deleted token or group is gone from the open file at once; the file on disk changes only when you save, so to get it back, **Close**, discard the changes and open the file again.
- **One file at a time.** It opens a single file, not a stack of [layers](layers.md).
- **An alias shows its target's value.** Applying that value unchanged keeps the alias. Applying a different value writes that value in place of the alias.
- **Types other than `number` are edited as JSON.** A color, a dimension or any other type is typed as its JSON value.
- **Closing the window does not ask.** Only **New**, **Open...** and **Close** ask about unsaved changes, so use **Close** first when there are any.
- **No default extension on Windows.** A name typed in the save dialog without an extension is saved as typed; keep the suggested `.tokens.json`.
- **Large files.** The tree draws every row of the groups you open, so a file with thousands of tokens is easier to work through a group at a time.
- **No browser version.** The repository has a browser build of the editor, but it does not start on .NET 10 because of a problem in KNI's browser support, so the editor runs on the desktop only.
