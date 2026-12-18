# AmberIndex editor apps

The standalone token editor, built with [Avalonia](https://avaloniaui.net/) 12 (Phase 04, ported from Gum and KNI). It
has its own solution, `AmberIndex.Editor.slnx`, and its own `Directory.Packages.props`, so the core library's build,
tests and dependency list never see Avalonia or KNI.

| Project | What it is |
|---|---|
| `AmberIndex.Editor` | Shared UI: `App` (the Fluent theme, the amber palette, the line icons and the editor's styles), `MainView`, a host-agnostic UserControl over `MainViewModel`, and `MainWindow`, the desktop window around it. All editing logic is the editor core's (`src/AmberIndex.Editor.Core`); the view owns no file I/O: its host passes an `IFileAccess`. `MainView` is the tree pane, the inspector (`InspectorView`), the problems panel, the add dialog (`AddTokenDialog`), the command palette and the toasts; see [Using the editor](#using-the-editor). `ValueEditors/` holds the typed value editors, `Shell/` the commands, shortcuts, palette, toasts, settings and recent files. The token tree is a virtualized list of the core's `VisibleNodes`, not Avalonia's `TreeView`, which realizes every row of an expanded group: a 2,500-token group took 3.8 s to expand as a `TreeView` and takes one screen of rows as a list |
| `AmberIndex.Editor.Desktop` | The desktop head (Windows, Linux, macOS): the window, the system's open and save dialogs through Avalonia's storage provider, the token files named on the command line (several open as a stack), the watcher that reloads files changed outside the editor (`ExternalFileWatcher`), and the off-screen `--snapshot` mode |
| `AmberIndex.Editor.Web` | The browser head (Avalonia.Browser, WebAssembly): `MainView` in a single-view lifetime, published as a static site that `docs.yml` puts on GitHub Pages at <https://kaltinril.github.io/AmberIndex/editor/>; see [Browser head](#browser-head-webassembly) |
| `AmberIndex.Editor.Tests` | Headless UI tests of `MainView`, `MainWindow` and `MainViewModel` (Avalonia's headless platform drawn with Skia, in-memory file access, no display, no disk), and the browser head's save decisions (`PickerFileAccess` over a fake picker) |
| `samples/KniDesktop` | The KNI desktop sample (Phase 15): a box whose size, speed and colors come from `Content/tuning.tokens.json`, hot-reloaded on save through `TokenFileWatcher` and `ApplyPendingChanges` in `Update`; it lives here to keep KNI out of the core's solution |

## Commands

Run from the repository root.

```bash
# The solution holds the browser head, whose build links Skia and HarfBuzz into dotnet.wasm: install the WebAssembly
# workload once first.
dotnet workload install wasm-tools
dotnet build apps/AmberIndex.Editor.slnx -c Release
dotnet test --solution apps/AmberIndex.Editor.slnx
# The desktop head opens the token files named on its command line, if any: several open as a stack of layers, the
# first as the base and each later one on top (a file that does not open stops the stack there). New starts an empty
# file; Open... and Save as... show the system's dialogs; Save writes back in place, keeping a hidden backup beside the
# file while it writes (a new file asks where). New, Open, Close and closing the window ask first about unsaved
# changes, and "Keep editing" cancels the close.
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -- path/to/game.tokens.json
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -- path/to/base.tokens.json path/to/hard.tokens.json
# The browser head (Debug, interpreted) on http://localhost:5235/; open that address in a browser.
dotnet run --project apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj
# The KNI sample, watching its own source folder: save Content/tuning.tokens.json and the box changes.
dotnet run --project apps/samples/KniDesktop/AmberIndex.Samples.KniDesktop.csproj -- apps/samples/KniDesktop/Content
```

The header's sun or moon button switches between light and dark; until it is used, the editor follows the system.

## Using the editor

A non-coder never needs to read or write JSON for the official DTCG types; the raw JSON stays reachable for everything
else.

| Area | What it does |
|---|---|
| Header | The open file as a tab (unsaved dot, close button), New, Open, Add layer, Save as, Undo and Redo (tooltips name the step and the shortcut), Add, Save, the command palette and the theme toggle. The window title, and the browser tab's, read `name* - AmberIndex Editor` while there are unsaved changes, with `(N layers)` after the name for a stack |
| Layers | With two or more files open, a list above the tree, top layer first: each file's name, an unsaved dot, `base` on the base and an accent bar on the active layer; click a row to make it active, move it up or down, or remove it (asking first over unsaved changes); + adds a file on top. Add token and Add group write into the active layer; an edit to an existing token goes to the file that defines it; Save writes every file with unsaved changes, base first; Save as saves the active layer. A layer filter chip shows only the tokens one file defines |
| Tree | A search box (Ctrl+F; the match count shows inside it) and filter chips (a type, Deprecated, Errors; Esc or the cross clears them), Expand all and Collapse all. Rows show a type icon or a color swatch, groups their token count, filter matches in amber. A click on a group's row toggles it; Right, Left and Enter work as in a file tree. Right-click: Rename (F2), Duplicate (Ctrl+D), Delete (Del), Copy path, Copy as alias, Copy value, Add token here, Add group here, Move to..., Expand all, Collapse all. F2 or a slow second click on a token's name renames it in place (Enter commits, Esc cancels). Drag a row onto a group (or below the rows for the top level) to move it; a label follows the pointer and the target group is outlined. A rename or move that rewrites aliases, `$ref` pointers or `$extends` elsewhere (in any layer) first lists each of them, its file in a stack, with what it is written as now and what it becomes; Apply (Enter) or Cancel (Esc). One that rewrites none applies at once |
| Inspector | One card for the selection: swatch or type icon, the name (an edit box; Enter renames), the path with a copy button, the type as a dropdown of the official types (plus Inherit and an unofficial type in use; a type the value does not fit converts it in one step, 16 to 16px, 4px to 4, 120 to 120ms, with an Undo notice, and asks before replacing any other value with the type's default), the value through the type's form editor (a color's sRGB channels as 0 to 255, or 0 to 1 with the switch beside them, remembered in the settings) (or, for an alias, a chip naming the target with the resolved value, Change target..., Go to target and an explicit Detach; Make alias... turns a value into an alias), the description and Deprecated with a reason (written when the box loses the keyboard, to the token it was typed for even after a rename or a click on another row; text being typed survives a value edit made meanwhile; Esc puts back what the file says), the problems of the selection, Uses (the alias chain) and Used by, each clickable, and Advanced: the raw JSON value and `$extensions`. A group shows its token count and Add token / Add group |
| Add dialog | Name, type (Inherit or an official type), the value through the type's form editor starting from a default (black, 0px, 0ms, ...) or an alias picked from the tokens of that type, and a description; Enter adds, Esc cancels, and the library's refusal shows in the dialog |
| Problems | Every error and warning of the file (in a stack, each naming its file); clicking one selects its token. Resizable, and it remembers its height and whether it is open (Ctrl+J toggles it) |
| Feedback | Toasts for saves, failed saves, deletes and moves (with Undo), duplicates, copies, refused edits (the library's reason) and undo or redo |
| Commands | Every command is in the palette (Ctrl+Shift+P or Ctrl+K); Go to token is Ctrl+P. The editor takes the keyboard when it opens, so shortcuts work at once, in the browser too. On macOS the shortcuts use Cmd. While the prompt, the add dialog or the palette is open, the editing shortcuts behind it do nothing. Esc closes the nearest thing first: an open drop-down list, then an alias search's text, then the picker, dialog or palette |
| Files | The welcome screen has Open, New and (desktop) the recent files; on the desktop a file changed outside the editor reloads in place (with a notice), or, over unsaved changes, asks whether to reload it or keep your version, and a file deleted or moved away stays open, unsaved, until Save writes it back; dropping a token file anywhere on the window opens it, asking first about unsaved changes. In the browser a dropped file opens too (up to the editor's 256 MB, checked before it is read) and saving it downloads it, as the browser gives no handle to write it back (not yet tried by hand in a browser) |

The pane sizes (held to the window, so a damaged value cannot hide the inspector), the problems panel's state and the
color channel scale are kept in the editor's settings (`EditorSettings`): the desktop's settings file, the browser's
local storage. A value typed into a form editor is written to the token it was typed for
even when the click that ends it selects another row.

## Off-screen snapshots

`--snapshot <out.png>` never shows a window, needs no display and takes no input: it runs on Avalonia's headless
platform drawn with Skia, applies the steps below in this order through the view model's own commands (the ones the
buttons run), writes a 1280 by 800 PNG of the window, prints the frame time of that state, and exits: 0 on success, 1
with no PNG when a named file did not open (the reason is printed) or the PNG cannot be written to the `--snapshot`
path. With neither a file nor `--new` it shows the empty start.

| Option | Step |
|---|---|
| `[file...]` | open the token file, as Open does; each further file is added on top as a layer, as Add layer does |
| `--new` | start a new file instead, as New does |
| `--theme light` or `--theme dark` | draw that theme (default: light, the headless system's) |
| `--select <path>` | select a token or group |
| `--jump-error <index>` | pick a problem in the problems list, which selects its token |
| `--edit <text>` | type into the raw JSON value box (the inspector's Advanced section) and Apply |
| `--add-group <name>` | Add group |
| `--add-token <name>` with `--type`, `--value`, `--description` | Add token (the value as raw JSON) |
| `--rename <name>` | Rename the selection; when the rename rewrites references elsewhere, the step answers Apply on the card listing them, so the rename is applied and the frame shows the result |
| `--delete` | Delete the selection |
| `--save-as <path>` | Save as, to that path instead of the dialog |
| `--save` | Save |

```bash
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- path/to/game.tokens.json --snapshot editor.png --select Enemy.Speed --edit 140 --save
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- --snapshot new.png --theme dark --new --add-group Enemy --add-token Speed --type number --value 120 --save-as path/to/new.tokens.json
```

CI: `.github/workflows/editor.yml` builds the solution (with the wasm-tools workload) and runs its tests, which on its
Linux runner also compare every snapshot frame with its committed baseline (see below);
`.github/workflows/docs.yml` publishes the browser head into the docs site under `editor/` and runs the browser smoke on it; `.github/workflows/binaries.yml`, which
`ci.yml` calls on every pull request into `main`, publishes the desktop head with Native AOT on win-x64, linux-x64
and osx-arm64, fails on any new trim or AOT warning (see below), runs each binary's `--snapshot` with no display, and
zips each publish.

## Browser head (WebAssembly)

`AmberIndex.Editor.Web` is the same `MainView` in Avalonia.Browser's single-view lifetime, drawn into `index.html`'s
`out` element; nothing is installed. `docs.yml` publishes it each time it builds the docs site and copies `wwwroot/` into
the site under `editor/`; a push to `main` deploys it to <https://kaltinril.github.io/AmberIndex/editor/>.
Every path in `index.html` is relative and there is no `<base href="/">` (the job fails on one), because the site lives
in a subfolder. The page shows a branded splash (logo, name, an amber bar) while the runtime downloads, which Avalonia
hides when the editor draws; a `noscript` notice and a message for browsers too old for JavaScript modules or
WebAssembly; the logo as an SVG favicon; and the title "AmberIndex Editor".

```bash
# Release: trimmed and compiled to WebAssembly (RunAOTCompilation), about four minutes; zero trim or AOT warnings, and
# the repository's warnings-as-errors stays on, so any warning fails the publish (and docs.yml).
dotnet publish apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj -c Release -o artifacts/editor-web
# Try it as Pages serves it, from a subfolder:
mkdir -p /tmp/site/editor && cp -R artifacts/editor-web/wwwroot/. /tmp/site/editor/
python -m http.server 8080 --directory /tmp/site    # then open http://localhost:8080/editor/
```

`-p:RunAOTCompilation=false` publishes the interpreted build instead (about one minute). Measured with 12.1.6 on .NET
10.0.15 (the `_framework/` folder; Pages ignores the precompressed `.br` and `.gz` files, and whether it gzips `.wasm` on the
fly is not checked yet):

| Build | Files | gzip | brotli | Start, local server | Start, 20 Mbit/s, uncompressed | Open a 2,500-token file |
|---|---|---|---|---|---|---|
| AOT (shipped) | 40.3 MB | 12.9 MB | 8.8 MB | 1.2 s | 18.3 s | 0.43 s |
| Interpreted | 20.0 MB | 7.5 MB | 5.5 MB | 1.8 s | 9.1 s | 1.0 s |

Both are Chromium (Edge) timings on Windows. `dotnet.native.wasm` is most of it (28.9 MB with AOT, 8.5 MB without);
the Inter font is 1.8 MB. AOT costs about twice the download and makes every edit after it about twice as fast.

**Files.** The view model gets a `PickerFileAccess` (in the shared project, tested there) over `BrowserFilePicker`:

| Browser | Open | Save | Save as |
|---|---|---|---|
| Chrome, Edge and other Chromium browsers (File System Access API) | The system's picker through Avalonia's storage provider | Writes back into the opened file through its handle (the browser asks once for permission to edit it; it writes a copy and swaps it in on close, so a failed write leaves the file as it was) | The system's save dialog; later saves write to the chosen file |
| Firefox, Safari | A file input (`wwwroot/files.js`) | Downloads the file under its name | Downloads under the suggested name; later saves download too |

A download is exactly the editor's bytes (a binary blob, so no line ending or charset changes). Without the native
pickers Avalonia's storage provider falls back to the native-file-system-adapter polyfill, whose file input, in the
build Avalonia 12.1 pins, never answers a cancelled dialog and would leave Open waiting forever; `files.js` uses the
input's `cancel` event instead (Firefox 91, Safari 16.4, Chrome 113 and later). Any JavaScript failure is reported as a
file that could not be opened or saved. While there are unsaved changes, closing or reloading the tab asks first, with
the browser's own question.

Checked by hand in headless Edge and Firefox 160 over the DevTools protocol and WebDriver BiDi: the editor renders
in both themes; Edge's Open reaches the native picker; with the native pickers removed (as in Firefox and Safari) and in
Firefox itself, a token file with a byte order mark and CRLF line endings opens through the file input and Save
downloads it byte for byte; in Firefox a cancelled open leaves Open working. Safari is untested.

**Browser smoke.** `eng/editor-web-smoke.mjs` checks the published site in headless Chrome or Edge with Node alone (no
packages; the browser is driven over the DevTools protocol pipe, `--remote-debugging-pipe`). It serves `wwwroot/` under
`/editor/` as Pages does and removes the native pickers, so the page opens through the file input and saves by download,
the Firefox and Safari path (a headless browser cannot answer the system's picker). It presses Ctrl+O right after the
page loads (shortcuts must work before any click), opens a token file with a byte order mark, CRLF line endings, a
comment, `$extensions` and the number text `0.350`, selects `Enemy.Speed` with Ctrl+P, types 140 into the inspector's
number field, saves with Ctrl+S and compares the download byte for byte. A second run takes the Chromium path: the page's
File System Access pickers answer with handles in the origin's private file system, so it opens `base.tokens.json`, adds
`top.tokens.json` as a layer (the palette's Add layer...), edits a token each file defines, saves once, and checks that
each file was written back through its own handle, byte for byte, with nothing downloaded. Any page error or 404 fails
it. It prints
`Editor web smoke OK`. `docs.yml` runs it after the publish (step "Browser smoke of the editor") and uploads its
screenshots as the artifact `editor-web-smoke` when it fails. Locally, after the Release publish above (about 5 s):

```bash
node eng/editor-web-smoke.mjs artifacts/editor-web/wwwroot --screenshots artifacts/editor-web-smoke
```

It finds Chrome, Chromium or Edge in the usual places; `--browser <path>` or `EDITOR_SMOKE_BROWSER` names another.

## Native AOT (desktop head)

The desktop csproj sets `PublishAot`, so a publish needs only the runtime identifier. Every XAML binding is a compiled
binding (`AvaloniaUseCompiledBindingsByDefault`, an `x:DataType` on every view and template), checked at build time
with no reflection, and the shared project sets `IsAotCompatible`, so the trim and AOT analyzers fail a plain
`dotnet build` on anything reflection-based in our code. Never use `ReflectionBinding` or a binding without a data type.

```bash
# Windows in Git Bash: the native linker is found through vswhere.
export PATH="$PATH:/c/Program Files (x86)/Microsoft Visual Studio/Installer"
dotnet publish apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -r win-x64 \
  -o artifacts/editor-aot | tee publish.log
bash apps/aot-warning-gate.sh publish.log
artifacts/editor-aot/AmberIndex.Editor.Desktop.exe --snapshot artifacts/editor-snapshot.png docs/articles/examples/game.tokens.json
```

Use `-r linux-x64` or `-r osx-arm64` on those systems. Publish from a clean `obj/` when checking warnings: a native
compile that MSBuild finds up to date prints none. The publish folder holds the executable plus Skia's, HarfBuzz's
and (per OS) Avalonia's native libraries.

## Downloads

The editor downloads are the zips `binaries.yml` makes, `AmberIndex.Editor-<version>-<rid>.zip` for win-x64,
linux-x64 and osx-arm64: the publish folder (without debug symbols) plus `LICENSE`. They are built only on GitHub
Actions, never on a developer's machine, so every download has a build record that is not the owner's machine;
`release.yml` attaches them to the GitHub Release with `SHA256SUMS.txt` and a build provenance attestation for each,
checked with
`gh attestation verify <zip> --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main`
(the last two options reject an attestation from a branch copy of the workflow). A local publish is for checking
warnings and trying the binary, never for shipping. They are not code-signed yet, so Windows SmartScreen and
macOS Gatekeeper warn about them; `docs/articles/editor.md` tells users how to run them anyway.

## The AOT warning gate

`aot-warning-gate.sh` fails on any IL2xxx or IL3xxx warning not listed in `aot-known-warnings.txt`, which is empty:
the Avalonia editor publishes with none. Only a warning inside a package assembly that does not affect the editor and
that no documented mechanism can suppress one by one may be listed, each with a comment saying why and an entry in
`upstream_outstanding_issues.md`; listed warnings are still printed in the log and the job summary. Never add our own
code to it: fix the warning instead. While publishing, the desktop head logs warnings as warnings (the repository
otherwise makes them errors) so the gate sees all of them.

## Look

Avalonia's Fluent theme with an amber accent from the logo (`#E98A25`, darkened to `#B45309` in the light theme so
white text on it keeps a 4.5:1 contrast), warm neutral surfaces, Inter (`Avalonia.Fonts.Inter`) for text and the
system's monospace face (Cascadia Mono, Consolas, SF Mono, Menlo, DejaVu Sans Mono, Liberation Mono) for paths and values. Every color
the editor adds is a resource in `App.axaml`, one dictionary per theme; the styles are in `Themes/EditorStyles.axaml`;
the icons are line geometry in `Themes/Icons.axaml`, drawn by the `Icon` control in the inherited text color, so they
follow hover, disabled and theme states. Fluent's focus rectangles stay, so keyboard focus is always visible; the
unsaved-changes prompt takes the keyboard on "Keep editing", and Escape keeps editing. Every button, tree row (its
path) and problem row (its severity, kind, path and message) has an automation name for screen readers.

## Tests and the headless session

`UiSnapshotTests` draws the editor's main states in both themes (the welcome screen, the inspector for a color, a
shadow, an alias, a group, an error and an unofficial type, the filtered tree, the add dialog, the context menu, the
command palette and the narrowest window) and checks each frame in memory; with `AMBERINDEX_UI_SNAPSHOTS` set to a
folder it also writes them there as `ui2-*.png` to look at. `ShellSnapshotTests` does the same for the shell's
controls with `AMBERINDEX_SHELL_SNAPSHOTS`, and `ValueEditorRenderTests` for the typed value editors with
`AMBERINDEX_EDITOR_SNAPSHOT_DIR`.

**Visual regression.** On Linux, every frame those three classes draw is compared with its baseline,
`AmberIndex.Editor.Tests/Baselines/<name>.png` (embedded in the test assembly, so the tests read no disk), and fails
when more than 40 pixels differ by more than 24 in a channel (`Support/Baselines.cs`). Only Linux compares, because the
system's font stack rasterizes glyphs differently on each OS; there the tests draw paths and values in the bundled
Inter, so no frame depends on the machine's fonts. The two color picker frames are drawn but not compared, because
Avalonia's `ColorSpectrum` draws its gradient on a background task. A frame with no baseline fails on Linux, so a new
snapshot test commits its baseline in the same PR. When a frame differs in CI, `editor.yml` uploads the artifact
`editor-baseline-diffs` with `<name>.actual.png` (the frame drawn) and `<name>.diff.png` (the pixels that differ);
locally, `AMBERINDEX_BASELINE_DIFFS=<folder>` writes the same.

To update the baselines after an intended visual change, run the editor's tests on Linux (WSL Ubuntu 24.04 works;
CI runs `ubuntu-latest`) with `AMBERINDEX_UPDATE_BASELINES` set to a folder, which writes every frame there instead of
comparing; look at the frames and copy them into `AmberIndex.Editor.Tests/Baselines/`. Or take the `.actual.png` files
from the CI artifact, renamed to `<name>.png`. The committed baselines were made in WSL, not on a GitHub runner; if a
first CI run differs only by that, take the artifact's frames as the baselines.

```bash
AMBERINDEX_UPDATE_BASELINES=/tmp/baselines dotnet test --project apps/AmberIndex.Editor.Tests
```

```bash
AMBERINDEX_UI_SNAPSHOTS=/tmp/ui dotnet test --project apps/AmberIndex.Editor.Tests -- --filter-class "*UiSnapshotTests"
```

The UI tests call Avalonia.Headless's `HeadlessUnitTestSession` directly from xunit.v3 `[Fact]`s (`Support/Headless.cs`)
instead of using `Avalonia.Headless.XUnit`: every 12.x release of that package is built against xunit.v3 3.2 and fails
test discovery under the repository's xunit.v3 4 (a `MissingMethodException` in `TestIntrospectionHelper`). The
session gives each test a new `App` on one UI thread, so the tests run one at a time.
