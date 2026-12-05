# Adoption paths (F08.3, F08.4, F08.5)

How each consumer would adopt AmberIndex. Each path is checked against the AmberIndex API on `develop` and against the consumer's own repository at the commit named. A path is a starting point for that consumer's spike, not a change to it: spikes in consumer repositories are owner-directed (F08.3, F08.4). Victor owns the AnimationEditor. His informational note is `docs/articles/animation-editor.md` (T08.6.3).

## What every path shares

- **Package.** Reference the `AmberIndex` package, which is on nuget.org: `dotnet add package AmberIndex`.
  - A local pack used as a package source remains an option for an unreleased build (`docs/articles/animation-editor.md`, *Trying it*); `samples/PackageSpike`, run by `eng/Test-PackageSpike.ps1`, does exactly that.
  - On `net10.0` the package has no dependencies; on `netstandard2.0` its only dependency is `System.Text.Json`.
- **Load.** `TokenDocument.Load(Stream)` takes any stream: a `TitleContainer.OpenStream` stream, an HTTP response or a file. `TokenDocument.LoadFile(path)` reads a file and remembers its path. Add each file to a `TokenSet` with `AddLayer`; a later layer wins by path, and aliases resolve after the merge.
- **Read.** Typed accessors are optional (`AmberIndex.Generators`, `docs/articles/typed-accessors.md`).
  - For per-frame reads, take a handle once: `Single`, `Double`, `Int32` or `Raw`, or for Phase 10's types `Dimension`, `Color` and the rest. Its `Value` costs no allocation.
  - For one-off reads, use `GetSingle(path)`, `TryGetColor(path, out ...)` and the other accessors.
  - `TokenColor.TryToSrgbBytes` gives the four bytes an XNA `Color` takes.
- **Reload.**
  - **Desktop:** a `TokenFileWatcher(tokens, folder)` flags changed files, and `tokens.ApplyPendingChanges()` in `Update` reads them on the game's thread. The watcher matches files by `TokenDocument.SourcePath`, so it needs layers loaded with `LoadFile`. `apps/samples/KniDesktop` does exactly this.
  - **Web and other players without file watching:** `tokens.Reload(layerIndex, stream)` with the new content.
  - **Either way:** `Changed` fires on the caller's thread for exactly what changed, and `ErrorsChanged` reports problems. A reload never throws for bad content, and handles keep their last good value.
- **References share one syntax.** A content file names a token as `Property = {Alias:Token.Path}`. `TokenReference` parses and formats it, and `TokenReferenceContext` maps each alias to a token file relative to the content file and resolves a reference to a typed value or a `TokenReferenceError` (`docs/articles/token-references.md`). How the content file stores its references and alias list, and finding token files, stay the consumer's.

## FRB2 runtimes (F08.4)

Checked against FlatRedBall2 at `a5a31cd4`.

- **Today.**
  - An `.achx`/`.achj` names its token files as `<TokenFiles><TokenFile Alias="Boss">../Boss.tokens.json</TokenFile></TokenFiles>` (`src/AnimationChain.Common/TokenFileSave.cs`).
  - Frames carry `"Property = {Alias:Group.Token}"` bindings. Per `AnimationFrameSave.TokenReferences`, the field keeps its baked value, tooling rewrites it when the token changes, and runtimes read only the baked value. So no FRB2 runtime reads a token file today.
- **Where AmberIndex fits.** Reading tokens live at run time, instead of the baked values, is FRB2's choice to make; Victor owns that code.
  - The runtime already loads content through a stream seam: `TitleContainer` on DesktopGL and an HTTP fetch on Blazor (`AnimationChainListSave.FromFile`, `ContentLoader.LoadAnimationChainList`). A token file loads through the same seam with `TokenDocument.Load(stream)`, one set per alias or one layer per file.
  - Hot reload on desktop needs `LoadFile` from the content folder plus the watcher; the web uses `Reload`.
  - `src/FlatRedBall2.csproj` targets `net10.0`, so it takes the core's `net10.0` asset, which has no dependencies.
- **Still open.**
  - T08.4.1, the runtime spike in FlatRedBall2, is owner-directed.
  - Its desktop and web build needs FRB2's own KNI packages. This repository has no KNI web pins.

## FlatRedBall editor (F08.4)

Checked against FlatRedBall at `8cb6260cb`.

- **Today:** the repository holds no `*.tokens.json` file, and no C# or Markdown file mentions DTCG, design tokens or `tokens.json`.
- **Consequence:** T08.4.2 ("loads the editor's token files") has no files to load. Which token files the editor would read, perhaps a game project's, is a question for the owner.
- **Where AmberIndex fits.**
  - An editor reads and shows a file with `TokenSet.GetTokens()` (document order, with type, description, deprecation and an in-error flag) and `Errors`.
  - It writes values back through `TokenDocument` edits, which change only the edited text and refuse an edit that would break the file.
  - `AmberIndex.Editor.Core` is the editor view model, if a panel is wanted.

## Gum runtime and tool (F08.3)

Checked against Gum at `2fb4361f2`.

- **Runtime today.** The repository holds no token file and no DTCG reading. A natural target for `color` tokens is the V3 forms styling: `Styling.ActiveStyle.Colors` (`MonoGameGum/Forms/DefaultVisuals/V3/Styling.cs`) has settable `Color` properties such as `Primary` and `Success`.
  - A `color` token converts with `TokenColor.TryToSrgbBytes` to `new Color(r, g, b, a)`.
  - Whether controls created before a change pick it up is Gum's behavior, not checked here. Setting the colors before creating controls avoids that question.
  - T08.3.1, the spike in a Gum runtime project on MonoGame desktop and KNI web, is owner-directed.
- **What the Gum tool needs beyond the core (T08.3.2, for Victor):**
  - An editor panel: Phase 11, on `AmberIndex.Editor.Core`.
  - A way for Gum projects to reference tokens: the shared `{Alias:Token.Path}` syntax through `TokenReferenceContext`, as the AnimationEditor uses; where a Gum project stores its references and aliases is Gum's.
  - Finding the token files a project can bind to, as the AnimationEditor's `TokenFileFinder` does for `*.tokens.json`: tool code.
  - Writing a value back: `TokenDocument` edits, which keep every other byte of the file.

## ShadowDusk (F08.5)

Checked against ShadowDusk at `77017c61`.

- **What it is:** an HLSL shader compiler library for MonoGame, KNI and FNA. `CompileAsync(fx)` returns `.mgfx` bytes for an `Effect`.
- **No parameters of its own:** ShadowDusk sets no shader parameter at run time, so the library itself has nothing to read tokens for.
- **Where tokens would be read:** in the game that loads a compiled effect, for example `effect.Parameters["ReflectionStrength"].SetValue(submersion.Value)` from a handle, per frame or in its `Changed` handler. This is the owner's water example.
- **Fit:** no need beyond the design doc. This answers the open question "Does ShadowDusk actually need tokens now": not ShadowDusk the library; the games that use its effects are the consumers.

## KernSmith (F08.5)

Checked against KernSmith at `1cb6330`.

- **What it is:** a bitmap font generator library and the `KernSmith.Ui` app. Gum and FRB2 also use it (`KernSmith.KniGum`).
- **UI theme:** `KernSmith.Ui`'s palette is static `Color` fields (`apps/KernSmith.Ui/Styling/Theme.cs`). Each would be a `color` token read at startup.
- **Generation presets** are KernSmith's own settings (and `.bmfc` files, its own format).
  - A token-driven preset maps sizes to `number` or `dimension` and colors to `color`.
  - Its gradient fill (vertical or angled, with a midpoint) is not a DTCG `gradient` (a list of color stops) one-to-one. It would stay raw JSON under a vendor type or be two `color` tokens and numbers.
- **Fit:** no need beyond the design doc.
