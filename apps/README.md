# AmberIndex editor apps

A minimal standalone token editor built with [Gum](https://github.com/vchelaru/Gum) on KNI (Phase 04). It has its
own solution, `AmberIndex.Editor.slnx`, and its own `Directory.Packages.props`, so the core library's build, tests
and dependency list never see KNI or Gum.

| Project | What it is |
|---|---|
| `AmberIndex.Editor` | Shared UI: the Gum project (`Content/GumProject/GumProject.gumj`), its generated code, `EditorGame`, and `EditorView`, which lays out the editor core's view models (`src/AmberIndex.Editor.Core`) in code: tree, details with the value editor, errors |
| `AmberIndex.Editor.Desktop` | KNI DesktopGL head (Windows, Linux, macOS), scaffolded with `gumcli new -p kni` |
| `AmberIndex.Editor.Web` | KNI BlazorGL head (browser), adapted from Gum's `Samples/KniGumFromFile/KniGumFromFile.BlazorGL` |
| `samples/KniDesktop` | The KNI desktop sample (Phase 15): a box whose size, speed and colors come from `Content/tuning.tokens.json`, hot-reloaded on save through `TokenFileWatcher` and `ApplyPendingChanges` in `Update`; in this solution to share the KNI pins |

## Commands

Run from the repository root. `gumcli` is a local tool pinned in `.config/dotnet-tools.json`.

```bash
dotnet tool restore
dotnet build apps/AmberIndex.Editor.slnx
# The desktop head opens the token file named on its command line, if any; New starts an empty file; Open... and Save as...
# show the system's open and save dialogs (zenity or kdialog on Linux); Save writes back in place (a new file asks where);
# and New, Open or Close ask first about unsaved changes.
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -- path/to/game.tokens.json
dotnet run --project apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj
dotnet gumcli check apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj --json
# Off-screen snapshot: never shows a window or takes input. Opens the file (or with --new starts one; with neither it shows
# the empty start), applies the steps
# in this order through the editor's own handlers (--select, the errors pane's jump --jump-error, typing into the value box
# and Apply --edit, the add form's Add group --add-group and Add token --add-token with --type, --value and --description,
# Rename --rename and Delete --delete on the selection, Save as to the path given with --save-as instead of the dialog,
# --save), writes a PNG of the editor and prints the frame time with that state on screen.
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- path/to/game.tokens.json   --snapshot editor.png --select Enemy.Speed --edit 140 --save
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release --   --snapshot new.png --new --save-as path/to/new.tokens.json
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release --   --snapshot add.png --new --add-group Enemy --add-token Speed --type number --value 120
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- path/to/game.tokens.json   --snapshot rename.png --select Enemy.Speed --rename Pace
dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- path/to/game.tokens.json   --snapshot delete.png --select Enemy.Speed --delete
# The KNI sample, watching its own source folder: save Content/tuning.tokens.json and the box changes.
dotnet run --project apps/samples/KniDesktop/AmberIndex.Samples.KniDesktop.csproj -- apps/samples/KniDesktop/Content
```

CI: `.github/workflows/editor.yml` runs `gumcli check` and builds the solution; `.github/workflows/binaries.yml`, which
`ci.yml` calls on every pull request into `main`, publishes the desktop head with Native AOT on win-x64, linux-x64 and
osx-arm64, failing on any new trim or AOT warning (see below), and zips each publish.

## Native AOT (desktop head)

The desktop csproj sets `PublishAot`, so a publish needs only the runtime identifier. The shared project sets
`IsAotCompatible`, so the trim and AOT analyzers fail a plain `dotnet build` on a reflection-based Gum API in our
code (a string binding, `DisplayMemberPath`). Follow Gum's AOT rules: `.gumj` only, lambda bindings, a
`VisualTemplate` instead of `DisplayMemberPath`, text `.fnt` fonts, no generic components.

```bash
# Windows in Git Bash: the native linker is found through vswhere.
export PATH="$PATH:/c/Program Files (x86)/Microsoft Visual Studio/Installer"
dotnet publish apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -r win-x64 \
  -o artifacts/editor-aot | tee publish.log
bash apps/aot-warning-gate.sh publish.log
```

Use `-r linux-x64` or `-r osx-arm64` on those systems. Publish from a clean `obj/` when checking warnings: a native
compile that MSBuild finds up to date prints none.

## Downloads

The editor downloads are the zips `binaries.yml` makes, `AmberIndex.Editor-<version>-<rid>.zip` for win-x64,
linux-x64 and osx-arm64: the publish folder (its `Content/` and native libraries, without debug symbols) plus
`LICENSE`. They are built only on GitHub Actions, never on a developer's machine, so every download has a build record
that is not the owner's machine; `release.yml` attaches them to the GitHub Release with `SHA256SUMS.txt` and a build
provenance attestation for each, checked with
`gh attestation verify <zip> --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main`
(the last two options reject an attestation from a branch copy of the workflow). A local publish is for checking
warnings and trying the binary, never for shipping. They are not code-signed yet, so Windows SmartScreen and
macOS Gatekeeper warn about them; `docs/articles/editor.md` tells users how to run them anyway.

## The AOT warning gate

`aot-warning-gate.sh` fails on any IL2xxx or IL3xxx warning not listed in `aot-known-warnings.txt`. That list
holds only warnings inside Gum, KNI and their dependencies that do not affect the editor (each entry says why) and
that no documented mechanism can suppress one by one; each is recorded in `upstream_outstanding_issues.md` and
still printed in the log and the job summary. Never add our own code to it: fix the warning instead. While
publishing, the desktop head logs warnings as warnings (the repository otherwise makes them errors) so the gate
sees all of them.

## Look and fonts

The editor uses Gum's Dark Pro theme (`Gum.Themes.DarkPro.Kni`): `EditorGame` calls `DarkProTheme.Apply()` after
`GumService.Initialize`, so every control `EditorView` creates is the theme's, and `EditorVisuals.cs` adds the
editor's own rows, pills, swatches and the accent Save button from the theme's palette (`DarkProStyling`). Gum, the
theme and gumcli are on a preview (see `Directory.Packages.props`); keep the three equal.

Text uses the theme's runtime fonts (DM Mono, and DejaVu Sans Mono for icon glyphs), made by KernSmith with FreeType.
`EditorGame` registers the FreeType rasterizer itself, because Native AOT trims KernSmith's discovery and text would
fall back to the default font. A glyph outside the Gum project's `FontRanges` (in `GumProject.gumj`) draws as '?' with
a "[Gum] ... Add <code> to FontRanges" message: add its code point there.

The Gum project's own components still use its `Styles` palette and the bitmap fonts in
`Content/GumProject/FontCache` (for the Gum tool and `gumcli`). Change a `Styles` colour in the Gum tool, which also
updates the values stored next to each reference; a value edited by hand leaves those stale and `gumcli check` reports
GUM0002. After a change that needs a new bitmap font size or style, run:

```bash
dotnet gumcli fonts apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj
```

## Generated code is committed

The `*.Generated.cs` files under `AmberIndex.Editor/Screens/` and `AmberIndex.Editor/Components/` (and
`StandardElements.Generated.cs`) are produced by `gumcli codegen` and **committed**, so a clean clone builds with
plain `dotnet build` and no gumcli. After changing the Gum project, regenerate and commit the result:

```bash
dotnet gumcli codegen apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj --prune
dotnet gumcli check apps/AmberIndex.Editor/Content/GumProject/GumProject.gumj
```

Keep the `Gum.KNI` version in `Directory.Packages.props` equal to the gumcli version, since codegen output follows
the Gum version. The non-generated `*.cs` partials next to them are ours to edit.

`StandardElements.Generated.cs` is committed but **not compiled** (`<Compile Remove>` in
`AmberIndex.Editor.csproj`). gumcli always writes it and has no option to skip it; its module initializer reads
fallback Standard Elements with `XmlSerializer` (IL2026, IL3050 under Native AOT) for code-only games that never
load a project. The editor loads `GumProject.gumj`, whose Standard Elements Gum consults first, so the fallback is
never used. Regenerating rewrites the file unchanged and the exclusion stays; do not hand-edit it.
