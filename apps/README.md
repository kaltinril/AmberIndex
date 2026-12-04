# AmberIndex editor apps

The standalone token editor, built with [Avalonia](https://avaloniaui.net/) 12 (Phase 04, ported from Gum and KNI). It
has its own solution, `AmberIndex.Editor.slnx`, and its own `Directory.Packages.props`, so the core library's build,
tests and dependency list never see Avalonia or KNI.

| Project | What it is |
|---|---|
| `AmberIndex.Editor` | Shared UI: `App` (the Fluent theme, the amber palette, the line icons and the editor's styles), `MainView`, a host-agnostic UserControl over `MainViewModel`, and `MainWindow`, the desktop window around it. All editing logic is the editor core's (`src/AmberIndex.Editor.Core`); the view owns no file I/O: its host passes an `IFileAccess`. The token tree is a virtualized list of the core's `VisibleNodes` (indented rows; a click on a group, its chevron, Right or Enter expands it, and Left collapses it or goes to the group above; collapsing the group that holds the selection selects the group), not Avalonia's `TreeView`, which realizes every row of an expanded group: a 2,500-token group took 3.8 s to expand as a `TreeView` and takes one screen of rows as a list |
| `AmberIndex.Editor.Desktop` | The desktop head (Windows, Linux, macOS): the window, the system's open and save dialogs through Avalonia's storage provider, the token file named on the command line, and the off-screen `--snapshot` mode |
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
# The desktop head opens the token file named on its command line, if any. New starts an empty file; Open... and
# Save as... show the system's dialogs; Save writes back in place, keeping a hidden backup beside the file while it
# writes (a new file asks where). New, Open, Close and closing the window ask first about unsaved changes, and
# "Keep editing" cancels the close.
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -- path/to/game.tokens.json
# The browser head (Debug, interpreted) on http://localhost:5235/; open that address in a browser.
dotnet run --project apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj
# The KNI sample, watching its own source folder: save Content/tuning.tokens.json and the box changes.
dotnet run --project apps/samples/KniDesktop/AmberIndex.Samples.KniDesktop.csproj -- apps/samples/KniDesktop/Content
```

The header's sun or moon button switches between light and dark; until it is used, the editor follows the system.

## Off-screen snapshots

`--snapshot <out.png>` never shows a window, needs no display and takes no input: it runs on Avalonia's headless
platform drawn with Skia, applies the steps below in this order through the view model's own commands (the ones the
buttons run), writes a 1280 by 800 PNG of the window, prints the frame time of that state, and exits: 0 on success, 1
with no PNG when the named file did not open (the reason is printed) or the PNG cannot be written to the `--snapshot`
path. With neither a file nor `--new` it shows the empty start.

| Option | Step |
|---|---|
| `[file]` | open the token file, as Open does |
| `--new` | start a new file instead, as New does |
| `--theme light` or `--theme dark` | draw that theme (default: light, the headless system's) |
| `--select <path>` | select a token or group |
| `--jump-error <index>` | pick a problem in the problems list, which selects its token |
| `--edit <text>` | type into the value box and Apply |
| `--add-group <name>` | Add group |
| `--add-token <name>` with `--type`, `--value`, `--description` | Add token |
| `--rename <name>` | Rename the selection |
| `--delete` | Delete the selection |
| `--save-as <path>` | Save as, to that path instead of the dialog |
| `--save` | Save |

```bash
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- path/to/game.tokens.json --snapshot editor.png --select Enemy.Speed --edit 140 --save
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- --snapshot new.png --theme dark --new --add-group Enemy --add-token Speed --type number --value 120 --save-as path/to/new.tokens.json
```

CI: `.github/workflows/editor.yml` builds the solution (with the wasm-tools workload) and runs its tests;
`.github/workflows/docs.yml` publishes the browser head into the docs site under `editor/`; `.github/workflows/binaries.yml`, which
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
downloads it byte for byte; in Firefox a cancelled open leaves Open working. Safari is untested. There is no automated
browser smoke in CI yet (T04.9.3).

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

The UI tests call Avalonia.Headless's `HeadlessUnitTestSession` directly from xunit.v3 `[Fact]`s (`Support/Headless.cs`)
instead of using `Avalonia.Headless.XUnit`: every 12.x release of that package is built against xunit.v3 3.2 and fails
test discovery under the repository's xunit.v3 4 (a `MissingMethodException` in `TestIntrospectionHelper`). The
session gives each test a new `App` on one UI thread, so the tests run one at a time.
