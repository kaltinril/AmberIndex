# Phase 04: Minimal token editor UI with Gum and gumcli

> **Status**: In Progress

**Goal:** A designer or developer opens a DTCG token file in a small standalone AmberIndex editor that runs as a Native AOT desktop app on Windows, Linux and macOS and as a WebAssembly app in a browser, browses its tokens as a tree, views each token, edits values safely and saves. Advanced features come later in Phase 19 (editor UI expansion).

**Design doc:** Requirements table, Gum tool row ("an embedded editor panel that adds and edits tokens"); Design ("an Avalonia editor panel" as a separate package); Writing token files, build order ("structural edits with the editor panel"). This phase is owner-requested: the design doc plans an Avalonia panel embedded inside the Gum tool (Phase 11), and the owner asked for a standalone Gum-based editor built with `gumcli`. Beyond design doc; owner-approved (Victor may review it through a GitHub issue). Decision D-11 (Phase 01) keeps both: this app first, kept minimal, then the Phase 11 panel, sharing `AmberIndex.Editor.Core`.

**Depends on:** Phase 02 (read, resolve, token listing); Phase 03 value edits (F03.1 to F03.4).

**Can run in parallel with:** Phases 05, 06, 09, 10, 12. Must not start its UI work (F04.3 onwards) before Phase 03's value edits land.

**Feature IDs:** F04.8 and some tasks moved to Phase 19 (see Decisions); IDs are never renumbered, so gaps are expected.

## What gumcli is (investigated)

`gumcli` is Gum's command-line tool, published on NuGet as the .NET global tool `GumCli` (`dotnet tool install -g GumCli`). Source: `C:\git\gum\Tools\Gum.Cli\` (`Gum.Cli.csproj`: `net10.0`, `PackAsTool`, `ToolCommandName` `gumcli`, System.CommandLine; one class per command in `Commands\`). The engine it drives is `C:\git\gum\Tools\Gum.ProjectServices\`, including the platform templates in `Tools\Gum.ProjectServices\Templates\Platforms\` (`MonoGame`, `Kni`, `KniSkia`, `Raylib`, `SilkNet`, `Brutal`, `Stride`, `Xna`). Reference docs: `C:\git\gum\Tools\Gum.Cli\gumcli.md`, `C:\git\gum\docs\cli\` (one page per command), `C:\git\gum\docs\ai\gumcli-for-agents.md`, and the agent skill `C:\git\gum\gum-skills\gumcli\SKILL.md`.

It does not render or host a UI itself. It **scaffolds** and **maintains** a Gum UI project and its host game project:

- `gumcli new <name> --platform <monogame|kni|kniskia|raylib|stride|silknet|brutal>` creates a runnable host project referencing Gum through NuGet, with a Gum project inside it (`-t forms` adds all Forms controls). A `.gumj` path gives the JSON project format, which the command's own help calls AOT-safe.
- `edit` (a JSON list of operations), `describe`, `add-forms`, `import-screen` change the Gum project headlessly; `check` and `check-references` validate it (exit codes 0/1/2, `--json`); `convert-to-json` converts `.gumx` XML to `.gumj`.
- `codegen-init` and `codegen` generate strongly typed C# for the project's screens and components.
- `screenshot`, `svg` and `diff-screenshots` render screens and components headlessly (MonoGame and raylib backends) for visual checks.

Constraints found in the Gum repo that shape this phase:

- **Native AOT** (`C:\git\gum\docs\code\performance-and-optimization\native-aot-and-trimming.md`): the Gum project must be JSON (`.gumj`), because `.gumx` loads through `XmlSerializer` and crashes under AOT; bindings must use the lambda overloads (string bindings warn `IL2026` and silently stop updating when trimmed); avoid `DisplayMemberPath` (use a `VisualTemplate`); use text-format `.fnt` fonts; no generic components.
- **WebAssembly**: `gumcli new` has no web platform. The KNI template (`Templates\Platforms\Kni\Host.csproj.template`) is DesktopGL only (`net8.0`, `nkast.Kni.Platform.SDL2.GL` 4.3.9001). Gum's working browser samples use a separate KNI BlazorGL head: `C:\git\gum\Samples\KniGumFromFile\KniGumFromFile.BlazorGL\` (`Microsoft.NET.Sdk.BlazorWebAssembly`, `KniPlatform` `BlazorGL`, `nkast.Kni.Platform.Blazor.GL`) with shared code in `KniGumFromFileCommon\`; Gum's web core is `C:\git\gum\GumCore\GumCoreXnaPc\GumCore.Kni.Web\` (package `FlatRedBall.GumCore.Kni.Web`). Runtime font generation in the browser needs KernSmith's managed StbTrueType rasterizer (Gum setup docs), since FreeType is native.
- **Controls**: Gum Forms provides `ListBox`, `TextBox`, `ComboBox`, `CheckBox`, `Expander`, `TabControl`, `Menu`, `ScrollViewer`, `Splitter`, `Grid`, `StackPanel`, `ColorPicker`, `Tooltip` (`C:\git\gum\MonoGameGum\Forms\Controls\`). There is no core `TreeView`; one exists only as a sample component in `C:\git\gum\Samples\GameUiSamples\Components\Controls\TreeView.cs`.

So the plan is: KNI as the single backend (the only Gum backend with both a desktop head gumcli scaffolds and a documented browser head), one shared UI project, a DesktopGL head created by `gumcli new -p kni` and published with Native AOT, and a BlazorGL head added by hand from the Gum sample.

## Scope

Minimal viable editor first; everything advanced is Phase 19 (editor UI expansion, Future).

- An editor-core library with the editing logic and view models and no Gum or KNI dependency, unit tested, reusable by Phase 19 and by the Avalonia panel (Phase 11).
- A Gum UI (KNI) with a desktop head (Native AOT, Windows, Linux, macOS) and a browser head (Blazor WebAssembly), sharing one UI project.
- **Load** a token file, **browse** it as a group tree, **view** a token's details and errors, **edit values**, **save**.

### Out of scope

- Everything in Phase 19 (editor UI expansion): undo and redo, layer stacks and drag and drop, smart search and filters, two-way references ("used by" and alias chains), rich previews (color swatches, curves, gradients), structural and description editing, the alias picker, the color picker, reloading files changed outside the editor, and screenshot-based visual regression.
- The Avalonia panel inside the Gum tool (Phase 11).
- Any new token-file semantics: the editor only calls the library's read and edit API; it never writes token text itself.
- Mobile heads (Android, iOS). KNI supports them, but no consumer asked.
- Designer features outside the spec: theme generation, CSS export, math expressions (non-goals).
- Content-file references (`{Boss:Eye.Spread}` in `.achx`): each tool's own convention (design non-goal).

## Features

### F04.1 Editor core (view models, no UI dependency)

- [x] T04.1.1 Write the failing tests (editor unit tests, a new category recorded in `project_rules.md`): opening a document exposes a group tree; selecting a token exposes its resolved value (or raw JSON), type, description, deprecated flag and errors; a value edit through the view model calls the library and updates the tree; a refused edit exposes the error and leaves state unchanged. **Accept:** red. Done: `OpenFileTests`, `TreeTests`, `SelectionTests`, `ErrorsPaneTests` and `EditValueTests` in `tests/AmberIndex.Editor.Core.Tests/` (seen red against stubs of the new view model members, green after).
- [x] T04.1.2 Create `src/AmberIndex.Editor.Core` (`net10.0`, plus other targets only if Phase 11 needs them) with view models implementing `INotifyPropertyChanged`, no reflection, trimming-safe. **Accept:** tests green; trim analysis clean. Done: `EditorViewModel` (open file, tree, visible rows, selection, details, errors, jump to an error, value edits with `EditError` and `EditMessage`), `TokenNodeViewModel` (one tree node, with `IsExpanded`), `TokenDetails` and `ValueEditKind`; `IsAotCompatible` builds with zero trim or AOT analyzer warnings, and the desktop AOT publish adds none. The tree, details and errors come from a `TokenSet` holding a copy of the open document, read again after every applied edit (see Decisions).

### F04.2 Project scaffold with gumcli

- [x] T04.2.1 Write the failing test first (platforms): a CI step runs `gumcli check apps/AmberIndex.Editor/Content/GumProject/<name>.gumj --json` and fails on a non-zero exit. **Accept:** red before the project exists. Done: `.github/workflows/editor.yml` runs `gumcli check --json` (seen red with exit 2 before the project existed, green after) and builds `apps/AmberIndex.Editor.slnx`.
- [x] T04.2.2 Scaffold with `gumcli new AmberIndex.Editor.Desktop --platform kni` using a `.gumj` project and the Forms template; move shared code and the Gum project into `apps/AmberIndex.Editor` (shared UI) following the `KniGumFromFileCommon` layout. **Accept:** `dotnet run` opens an empty window; `gumcli check` exits 0. Done: shared UI in `apps/AmberIndex.Editor`, desktop head `apps/AmberIndex.Editor.Desktop` (net10.0, KNI 4.3 DesktopGL) opens its window; the released gumcli has no `edit` command, so the empty `MainScreen` was written by hand and validated with `gumcli check` and `gumcli resave`.
- [x] T04.2.3 Run `gumcli codegen-init` and `gumcli codegen` for the Gum project's screens and components; commit the generated code or generate in the build (decide). **Accept:** decision recorded; build is green from a clean clone. Decided: generated code is committed, so a clean clone builds without gumcli; regenerate commands in `apps/README.md`; keep `Gum.KNI` equal to the gumcli version.
- [ ] T04.2.4 Add `apps/AmberIndex.Editor.Web` as a KNI BlazorGL head copied from `Samples\KniGumFromFile\KniGumFromFile.BlazorGL\`, referencing the shared UI project. **Accept:** `dotnet run` serves the editor in a browser showing the same empty screen. **Blocked upstream:** the head builds and serves (HTTP 200) but crashes at startup inside KNI's browser layer on net10.0: KNI 4.2 (nkast.Wasm 8.0.11) needs the `Module` global that .NET 9+ removed; KNI 4.3 (nkast.Wasm 10.0.3) calls `nkCanvasGLContext.BufferSubData1`, which its own `CanvasGLContext.10.0.3.js` does not define. Waits for a fixed nkast.Wasm/KNI release.
- [x] T04.2.5 Pin the KNI and Gum package versions in `Directory.Packages.props`, separate from the core package (the core stays dependency-free). **Accept:** core package dependency list unchanged. Done: pinned in `apps/Directory.Packages.props` (KNI 4.3.9001, Gum.KNI 2026.11.2.1, gumcli 2026.11.2.1 as a local tool); the root props are not imported, so the core dependency list is unchanged.

### F04.3 Loading files

- [x] T04.3.1 Write the failing tests (editor unit tests): opening one file; a malformed file opens with its errors listed instead of failing. **Accept:** red. Done: `tests/AmberIndex.Editor.Core.Tests/OpenFileTests.cs` (seen red against a stub `EditorViewModel`, green after): name, document and errors exposed; `PropertyChanged` raised; a truncated file opens with one `MalformedJson` error; a token-level problem is listed at its path; a second open replaces the first; a cancelled pick changes nothing.
- [ ] T04.3.2 Implement file access behind an `IFileAccess` abstraction: desktop uses the file system and a native open dialog; web uses browser file pick and download through JavaScript interop (no file system in the browser). **Accept:** both heads open and save a file; the abstraction has no platform code in editor core. **Status:** `IFileAccess` (`OpenAsync`, returning the file's name and bytes, `null` on cancel) and `EditorViewModel.OpenAsync` are in the editor core. Until the dialog is decided, the desktop head opens the token file named on its command line (`CommandLineFileAccess`: `AmberIndex.Editor.Desktop <file>`) and the web head offers none (`UnavailableFileAccess`). Open: the desktop implementation needs a native open dialog, and SDL2 (KNI DesktopGL) has none, so it takes either a new package or per-OS interop (owner decision); the web implementation waits for the web head (T04.2.4); saving waits for F04.7.

### F04.4 Browsing and viewing

- [x] T04.4.1 Write the failing tests (editor unit tests): the group tree is built from paths in document order; selecting a node shows its details. **Accept:** red. Done: `TreeTests` (document order from `TokenSet.GetTokens()`, empty groups, `$root`, inherited tokens, tokens in error, expansion) and `SelectionTests` (details of tokens and groups, expanding the groups above a selection), seen red against stubs, green after.
- [ ] T04.4.2 Build the tree view: use or adapt Gum's sample `TreeView` component (`Samples\GameUiSamples\Components\Controls\TreeView.cs`) or compose one from `Expander`/`ListBox`; virtualize long lists. **Accept:** a 5,000-token file scrolls without visible stutter on the desktop head (measured frame time recorded). **Status:** built as a `ListBox` of the view model's visible rows (`EditorViewModel.VisibleNodes`: groups start collapsed, a click on a group toggles it, rows are indented by depth and marked `[error]`, `[deprecated]` and `[inherited]`) in `apps/AmberIndex.Editor/EditorView.cs`. Gum's `ListBox` does not virtualize, so the row count is what the user expands; open until the 5,000-token frame time is measured on the desktop head.
- [ ] T04.4.3 Build the details pane: path, type, value, description, deprecated badge, `$extensions` shown read-only as JSON. **Accept:** manual check in both heads. **Status:** built in the desktop head (`EditorView`, from `TokenDetails`, which also gives the inherited flag and the problems at the node); waits for the manual check, and for the web head (T04.2.4).
- [ ] T04.4.5 Build the errors pane listing every `TokenError` with jump-to-token. It reads `TokenSet.Errors` of a set holding the open file, not `TokenDocument.Errors`, which holds only load and read problems (type and alias problems come from the set, F02.8; `project_decisions.md`). **Accept:** clicking an error selects its token. **Status:** built in the desktop head over `EditorViewModel.Errors` and `JumpTo` (unit tested in `ErrorsPaneTests`: an `InvalidRootToken` at `<group>.$root` selects the group; a pathless or root-group problem selects nothing); waits for the manual click check.

### F04.5 Value display by type

- [x] T04.5.1 Write the failing tests (editor unit tests): a `number` token shows its resolved value; every other type (official types not yet resolved, non-standard and vendor types) shows its raw JSON text. **Accept:** red. Done: in `SelectionTests` (a number's resolved value, `1.50` shown as `1.5`, an alias's target value, `color` and `boolean` raw JSON as written), seen red, green after.
- [ ] T04.5.2 Implement the value display. **Accept:** visible in both heads. **Status:** `TokenDetails.Value` (a number as the shortest round-trip text of its resolved `double`, any other type as raw JSON) shown by the desktop details pane; waits for the manual check and the web head (T04.2.4).

### F04.6 Editing values

- [x] T04.6.1 Write the failing tests (editor unit tests): a number field that rejects non-numbers; a raw JSON text editor, with validation, for every other type; a refused edit shows the library's error and leaves the document unchanged. **Accept:** red. Done: `EditValueTests` (non-numbers rejected without calling the library; `NumberOutOfRange`, `MalformedJson` and `MissingAliasTarget` refusals shown with the document, tree and details unchanged), seen red, green after.
- [ ] T04.6.2 Implement value editing through Phase 03's value edits. **Accept:** edits in the UI produce the same bytes as the equivalent library call (before/after fixture shared with Phase 03). **Status:** `EditorViewModel.EditValue` (`SetValue` for `number` tokens, `SetRawValue` for the rest) gives the after file of sixteen Phase 03 pairs byte for byte (`SharedEditPairTests`, with the pairs embedded from `tests/AmberIndex.Tests/Fixtures/Edits/`), and the desktop details pane has the value box and Apply button. Waits for the manual check that a UI edit saves those bytes, which needs saving (F04.7).

### F04.7 Saving and dirty state

- [ ] T04.7.1 Write the failing tests (editor unit tests): dirty flag after an edit; save writes exactly `TokenDocument.Save` output; closing with unsaved changes prompts. **Accept:** red.
- [ ] T04.7.2 Implement save and, on the web head, download of the changed file. **Accept:** saved files round-trip byte-identical when re-opened with no edits.

### F04.9 AOT, WASM and OS reach

- [ ] T04.9.1 Write the failing check first (platforms): CI publishes the desktop head with `PublishAot=true` for `win-x64`, `linux-x64` and `osx-arm64` and fails on any trim or AOT warning. **Accept:** red until warnings are fixed. **Status:** `editor.yml` publishes all three RIDs and `apps/aot-warning-gate.sh` fails on any IL2xxx/IL3xxx warning except the 13 upstream ones in `apps/aot-known-warnings.txt` (seen red on win-x64 with our two `StandardElements` warnings, green after); open until that list is empty and linux-x64/osx-arm64 are green in CI.
- [ ] T04.9.2 Make the desktop head AOT-clean: `.gumj` only, lambda bindings only, `VisualTemplate` instead of `DisplayMemberPath`, text `.fnt` fonts, no generic components. **Accept:** zero warnings; the AOT binary opens, edits and saves a fixture on each OS (manual run recorded for macOS if CI cannot show a window). **Status:** our code has zero warnings (the XmlSerializer `StandardElements.Generated.cs` is excluded from compilation; the shared project runs the AOT analyzers in every build; the editor view uses no bindings and lists rows by `ToString()`), and the win-x64 AOT binary opens the token file named on its command line; waits on the upstream Gum and KNI warnings (`upstream_outstanding_issues.md`), on saving (F04.7) and on fonts (T04.9.4).
- [ ] T04.9.3 Publish the web head with trimming (and WebAssembly AOT compilation if it builds) and smoke-test it in a headless browser: load a fixture, edit a value, download and compare bytes. **Accept:** smoke job green; documented command for local runs.
- [ ] T04.9.4 Decide fonts: pre-built text `.fnt` from the Gum project (works everywhere) versus runtime fonts through KernSmith's StbTrueType rasterizer in the browser. **Accept:** decision recorded; text renders in both heads.

### F04.10 Release artifacts

- [ ] T04.10.2 Hand Phase 16 the artifact list: AOT desktop zips per RID and the static web build. **Accept:** listed in Phase 16's release feature.

## Done when

- The desktop head runs as a Native AOT binary on Windows, Linux and macOS, and the web head runs in a browser, from the same UI project, both with zero trim or AOT warnings.
- A user can open a token file, browse its tree, view any token and the file's errors, edit values, and save; saved bytes match what the library produces for the same edits.
- `gumcli check` is green on the Gum project in CI; editor-core tests are part of the full `dotnet test`.
- Phase 16 knows what to ship; `CHANGELOG.md` `[Unreleased]` notes the editor.

## Decisions

- Use a Gum project (`.gumj` plus committed `gumcli codegen` output), not a code-only UI, so `gumcli check` and `screenshot` can validate it in CI.
- KNI 4.3 DesktopGL runs on `net10.0` (verified); BlazorGL on `net10.0` is blocked upstream (T04.2.4). No head stays on `net8.0`.
- Pin KNI 4.3.9001, not the 4.2.9001 gumcli scaffolds, because 4.2 can never run in the browser on net10.0 while 4.3 is one upstream fix away and Gum's own source uses 4.3; the stable `Gum.KNI` 2026.11.2.1 was built against 4.2, so untested Gum paths may still mismatch (watch in F04.3 onward).
- Chose to start with a minimal editor (load, browse, view, edit values, save) and move every advanced feature to Phase 19, because the owner wants to start simple and expand later. Moved, with their Phase 19 homes: T04.1.3 undo and redo (F19.1); the layer-stack parts of T04.3.1 and T04.3.3 drag and drop (F19.2); the search and filter parts of T04.4.1 and T04.4.3 (F19.3); the "used by", alias-chain and overridden-by-layer parts of T04.4.1, and T04.4.4 (F19.4); the rich-preview parts of T04.5.1, T04.5.3 and T04.6.4 (F19.5); the alias picker, description, add, rename, move and delete parts of T04.6.1, T04.6.3, and the multi-layer part of T04.7.1 (F19.6); F04.8 external changes (F19.7); T04.10.1 visual regression (F19.8).
- Chose KNI over the other gumcli platforms because it is the only Gum backend with both a gumcli-scaffolded desktop head and a working browser head in the Gum repo (`Samples\KniGumFromFile\KniGumFromFile.BlazorGL`), which keeps one backend for all three operating systems and the web.
- Chose a separate, UI-free editor-core library so the editing logic is unit tested without a window and can be reused by Phase 19 and the Avalonia panel (Phase 11).
- Chose to read the open file into a new `TokenSet` holding a copy (`TokenDocument.Load(document.ToUtf8Bytes())`) on open and after every applied edit, and to rebuild the tree from its listing, keeping the selection and the expanded groups by path, because a document belongs to one set and, when this was built, a set did not see edits to its documents; the view models copy what they show and keep no `TokenInfo`, so each old listing is dropped. Since Phase 07 F07.5 a set does see them: an edit to a document in a set updates it and raises `Changed` and `ErrorsChanged`, so the editor may keep the open document in one set and refresh from those events instead of copying (a Phase 04 follow-up; the copy still gives correct results).
- Chose a flattened list of visible rows (`VisibleNodes`, groups collapsed at first) in a Gum `ListBox` for the tree, not the sample `TreeView` component, because the core `ListBox` is AOT-safe without bindings and the view model owns expansion, so the Phase 11 panel can reuse it.
- The number field passes an integer `long.TryParse` reads (invariant culture, leading sign) to `SetValue(string, long)`, so one beyond double precision is written exactly, and otherwise what `double.TryParse` reads with `NumberStyles.Float` to `SetValue(string, double)`; it refuses anything else itself without calling the library. Text that parses to a number the library refuses (`1e400`, `NaN`) is passed on, so the library's `NumberOutOfRange` is shown; text too small for a `double` (`1e-400`) parses to 0 and is written as 0, as the library reads it. A number is shown as the shortest round-trip text of its resolved `double` (`1.50` as `1.5`), not its source text, because that is the value consumers read.
- Applying the value the details show, unchanged, changes nothing and calls no edit, because that value is the resolved one: for an alias it is the target's value, and writing it would replace the alias with a literal (QA S1). The value box cannot show an alias's own `{a.b}` text until the library can read a token's written value (Open questions).
- A token that exists only through `$extends` offers no value edit (`ValueEditKind.None`) and the details say to edit the token it comes from, because the library refuses value edits at inherited paths (`PathNotFound`); the listing does not name the extended group, so the note cannot either.
- The Gum head installs a game-loop `SynchronizationContext` (`GameLoopSynchronizationContext`, run once per frame) when its thread has none, so `IFileAccess` implementations may complete on any thread and the editor still changes state on the game thread.
- Until the open dialog is decided (Open questions), the desktop head opens the token file named on its command line, with no new package.

## Open questions

- [ ] Where is the web build hosted (GitHub Pages under the docs site from Phase 15)? Recommendation: yes, next to the docs.
- [ ] Should the editor ship as a `dotnet tool` too? Recommendation: no; AOT zips and the web build are enough.
- [ ] Is a Gum `TreeView` worth upstreaming to Gum Forms (benefits Gum users too), or kept local? Needs Victor's view.
- [x] What does the editor browse with (blocks F04.4)? **Decided: widen T02.8.4 to list groups (path, `$description`, `$deprecated`, `$extensions`) as well as tokens, and build F04.4 on it once it lands; no public tree on `TokenDocument`.** The document tree is internal and the API draft lists tokens only through `TokenSet.GetTokens()`/`TokenInfo` (T02.8.4), which lists tokens, not groups, and needs type determination (F02.3). Options: wait for T02.8.4 and build group nodes from token paths (empty groups and group `$description` would not show); widen T02.8.4 to list groups too; or approve a public read-only tree on `TokenDocument` now, which overrides the draft's "no queries on `TokenDocument`". Recommendation: widen T02.8.4 to groups and wait for it, so both editors browse the same merged view the consumers read.
- [ ] Can the library expose a token's written `$value` text (for example `TokenDocument` or `TokenInfo` giving the raw value as written, `{Enemy.Speed}` for an alias)? The editor can read only the resolved value (`TokenSet.GetRaw`, `GetDouble`), so its value box shows an alias's target value and cannot offer the alias text for editing; applying the shown value unchanged is a no-op so the alias survives. Needs the owner's decision, since the API draft keeps queries off `TokenDocument`.
- [ ] How does the desktop head show a native open dialog (T04.3.2)? SDL2, which KNI DesktopGL runs on, has none. Options: a dialog package (needs approval; must be Native AOT safe on Windows, Linux and macOS) or our own interop per OS (`comdlg32` on Windows, the XDG desktop portal or `zenity` on Linux, `NSOpenPanel` on macOS). Recommendation: own interop, keeping the editor free of new packages, if the owner accepts the per-OS code.
