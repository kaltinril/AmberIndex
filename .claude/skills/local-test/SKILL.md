---
name: local-test
description: "Set up and verify a local AmberIndex build: prerequisites, restore, build every target, the test suite on net10.0 and the net48 netstandard2.0 host, and every on-demand check (Native AOT and browser-wasm smokes, the editor apps' build, tests, Native AOT and web publishes, the package checks, the long mutation run, the fixture manifest, the docs site, the benchmarks). Trigger on setting up the repo, 'get me running', a first clone, verifying an environment, 'how do I test this', 'which command runs X', or a contributor reporting that something will not build or run."
---

# Local testing setup

## Prerequisites worth pre-empting

- **The .NET 10 SDK** (`dotnet --list-sdks`). `global.json` pins the SDK feature band and opts `dotnet test` into Microsoft.Testing.Platform mode.
- **.NET Framework 4.8** for the `net48` test target, the `netstandard2.0` host. It is built into supported Windows versions. On Linux and macOS the test project does not add the `net48` target unless you pass `-p:AmberIndexNetFrameworkHost=true`, and it only runs there if Mono is set up; say so rather than reporting the full bar met.
- **No other tools for the core.** The core has no native dependencies and no package beyond `System.Text.Json` (on `netstandard2.0`). The editor apps (`apps/`) also need the WebAssembly workload, `dotnet workload install wasm-tools`, to build at all, not only to publish: the solution holds the browser head, whose build links Skia and HarfBuzz into `dotnet.wasm`.
- **Git line endings:** fixtures are protected by `-text` in `.gitattributes`. If round-trip tests fail on a fresh Windows clone, run `git ls-files --eol tests/` and check the fixtures show `-text`; a clone made before the rule existed must delete and re-checkout the fixtures.

## Verify a clone

```bash
dotnet --list-sdks                                  # .NET 10 present
dotnet restore AmberIndex.slnx
dotnet build AmberIndex.slnx                        # Debug build
dotnet build AmberIndex.slnx -c Release             # every target, warnings are errors
dotnet test --solution AmberIndex.slnx -c Release   # the suite: net10.0, plus the net48 netstandard2.0 host on Windows only
git status                                          # must be clean: tests never rewrite tracked files
```

## The one thing to tell people first

**Run `dotnet test --solution AmberIndex.slnx` (about 30 s) before every commit.** For a change to the reader, writer, resolver, layers, handles or events it is that full run, never a filtered subset: the byte-identical round-trip corpus and the change-event tests are the product promise, and a filtered run can stay green while a whole class of token file stops round-tripping. CI's full matrix (every OS, the `net48` host, the smokes, the package checks) runs on the PR into `main`. If someone says "tests pass", ask which command they ran.

## Narrower runs and packing

```bash
# Run one test project
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj

# Run only the net48 netstandard2.0 host (Windows)
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -c Release -f net48

# Pack
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release
```

## Native AOT and browser-wasm smokes

For any change that touches trimming or platform reach. The Native AOT smoke proves the library is trim- and AOT-safe in a real published binary, which `dotnet test` cannot show. Windows needs the MSVC linker (Visual Studio "Desktop development with C++"); Linux needs clang and zlib1g-dev, and `-r linux-x64` instead of `-r win-x64` (the binary has no `.exe`).

```bash
# Native AOT smoke (Windows needs MSVC; Linux needs clang + zlib1g-dev and -r linux-x64)
dotnet publish tests/AmberIndex.AotSmoke/AmberIndex.AotSmoke.csproj -c Release -r win-x64 -o artifacts/aot-smoke
artifacts/aot-smoke/AmberIndex.AotSmoke.exe   # must print "AOT smoke OK"
```

On this machine the native link step fails with `'vswhere.exe' is not recognized` (MSB3073) unless `C:\Program Files (x86)\Microsoft Visual Studio\Installer\` is on PATH: prepend it for the publish command (Git Bash: `PATH="/c/Program Files (x86)/Microsoft Visual Studio/Installer:$PATH" dotnet publish ...`).

The publish must finish with zero IL2xxx/IL3xxx warnings (they are errors). Do not pass `-p:PublishAot=true` on the command line: `PublishAot` is set in the smoke project, and a command-line value reaches the core's `netstandard2.0` restore and fails with NETSDK1207.

For any change under `tools/AmberIndex.Cli/`, the command-line tool's Native AOT publish, and the tool package check below. `dotnet test` covers the commands but not the published binary; CI's `Binaries / CLI Native AOT (<rid>)` jobs (`.github/workflows/binaries.yml`) publish and run it on all three systems, but only on PRs into `main`. `PublishAot` is set in the csproj (same NETSDK1207 reason), and the same `vswhere.exe` PATH fix applies. The release zip names the binary `amberindex`; locally it stays `AmberIndex.Cli`.

```bash
dotnet publish tools/AmberIndex.Cli/AmberIndex.Cli.csproj -c Release -r win-x64 -o artifacts/cli-aot   # zero IL2xxx/IL3xxx (warnings are errors)
artifacts/cli-aot/AmberIndex.Cli.exe check docs/articles/examples/game.tokens.json                     # exit 0, "1 file checked: 0 errors, 0 warnings"
artifacts/cli-aot/AmberIndex.Cli.exe get Enemy.Boss.Speed docs/articles/examples/game.tokens.json docs/articles/examples/hard.tokens.json   # prints 180
cp docs/articles/examples/game.tokens.json artifacts/cli-aot/edit.tokens.json                          # an edit writes its file: run it on a copy
artifacts/cli-aot/AmberIndex.Cli.exe set Enemy.Speed 150 artifacts/cli-aot/edit.tokens.json           # prints the file's name
artifacts/cli-aot/AmberIndex.Cli.exe check artifacts/cli-aot/edit.tokens.json                         # exit 0
```

The browser-wasm publish smoke (CI's `browser-wasm publish smoke` job) needs no workload and publishes trimmed with the whole core rooted, so any trim warning anywhere in the core fails it; publish success with zero IL2xxx/IL3xxx warnings is the bar (the output is not run). The project is not in `AmberIndex.slnx`, so solution builds skip it.

```bash
dotnet publish tests/AmberIndex.WasmSmoke/AmberIndex.WasmSmoke.csproj -c Release -o artifacts/wasm-smoke
```

## Package checks

After a change to the core's package references, the package dependency check (CI runs it after pack on Linux). It fails unless the dependency groups are exactly `net10.0` (empty) and `.NETStandard2.0` (`System.Text.Json` only). It runs on `pwsh` on any OS, or Windows PowerShell 5.1; start from an empty folder, since it wants exactly one package.

```bash
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o artifacts/pack-check
pwsh eng/Test-PackageDependencies.ps1 artifacts/pack-check
```

After a change to the generator package or its build files, the generator package check: it packs AmberIndex and AmberIndex.Generators into a temporary feed (no folder argument), checks the generator package's layout and runs a consumer restored from it; it must print `Generator package smoke OK`. `-Configuration Debug` is optional.

```bash
pwsh eng/Test-GeneratorPackage.ps1
```

After a change under `tools/AmberIndex.Cli/` (CI's `CLI tool package (<os>)` jobs run it on PRs into `main`), the tool package check: it packs the `AmberIndex.Cli` .NET tool into a temporary feed, installs it from there alone with `dotnet tool install --tool-path`, and runs `amberindex --help` and `amberindex check` on the CLI article's example; it must print `Tool package smoke OK`. `-PackageFolder <folder>` installs an already packed `AmberIndex.Cli.<version>.nupkg` from that folder instead (the release workflow's use).

```bash
pwsh eng/Test-ToolPackage.ps1
```

The package spike packs the core into a temporary feed and runs `samples/PackageSpike` against it; it must print `Package spike OK`.

```bash
pwsh eng/Test-PackageSpike.ps1
```

## Fixtures

A new fixture fails the corpus-drift guard, naming the fixture, until its SHA-256 is recorded in `tests/AmberIndex.Tests/Fixtures/fixtures.sha256`; commit the manifest with the fixture. The script refuses to record a CHANGED or removed fixture unless you add `-AcceptChanges`; check `git diff` first, since that is the drift the guard exists to catch.

```bash
pwsh eng/Update-FixtureManifest.ps1
```

## Docs site

docfx is a local tool; output goes to `docs/_site`. Any warning, including a broken link, fails it (CI runs the same in `.github/workflows/docs.yml`).

```bash
dotnet tool restore && dotnet docfx docs/docfx.json --warningsAsErrors
```

## Editor checks

For any change under `apps/` or `src/AmberIndex.Editor.Core/`. CI's `editor.yml` (job `Editor build and test`), `docs.yml` (which publishes the browser head into the Pages site under `editor/`) and the `Binaries / Editor Native AOT (<rid>)` jobs run only on PRs into `main`, so a feature branch into `develop` runs these locally. The editor core tests run in the normal solution test run; everything else is the apps solution, with its own commands in `apps/README.md`.

```bash
dotnet workload install wasm-tools                                                      # once; the apps solution does not build without it
dotnet build apps/AmberIndex.Editor.slnx -c Release                                     # warnings are errors, as in CI
dotnet test --solution apps/AmberIndex.Editor.slnx -c Release                           # headless UI tests (Avalonia.Headless, no display)
```

The snapshot tests check every frame in memory and write nothing unless asked. On Linux (CI's `editor.yml` runs `ubuntu-latest`; WSL Ubuntu 24.04 works locally) they also compare every frame with its committed baseline in `apps/AmberIndex.Editor.Tests/Baselines/` and fail when more than 40 pixels differ by more than 24 in a channel; Windows and macOS skip the comparison (their font stacks draw glyphs differently). A frame with no baseline fails on Linux, so a new snapshot test commits its baseline in the same PR. To look at the frames, set one of these to a folder (PowerShell: `$env:NAME = "..."` first); the tests then also write PNGs there, the only time the UI tests touch the disk. Look at them after any visible change to the shared UI.

| Variable | Test class | Writes |
|---|---|---|
| `AMBERINDEX_UI_SNAPSHOTS` | `UiSnapshotTests` | `ui2-*.png`: the main view's states in both themes (welcome, the inspector for a color, shadow, alias, group, error and unofficial type, the filtered tree, the add dialog, the context menu, the palette, the narrowest window) |
| `AMBERINDEX_EDITOR_SNAPSHOT_DIR` | `ValueEditorRenderTests` | `editors-<sample>-<theme>.png`: every typed value editor |
| `AMBERINDEX_SHELL_SNAPSHOTS` | `ShellSnapshotTests` | `shell-*.png`: the palette, toasts and recent files list |

```bash
AMBERINDEX_UI_SNAPSHOTS=artifacts/ui dotnet test --project apps/AmberIndex.Editor.Tests -- --filter-class "*UiSnapshotTests"
AMBERINDEX_EDITOR_SNAPSHOT_DIR=artifacts/editors dotnet test --project apps/AmberIndex.Editor.Tests -- --filter-class "*ValueEditorRenderTests"
AMBERINDEX_SHELL_SNAPSHOTS=artifacts/shell dotnet test --project apps/AmberIndex.Editor.Tests -- --filter-class "*ShellSnapshotTests"
```

After an intended visual change, update the baselines on Linux: `AMBERINDEX_UPDATE_BASELINES=<folder>` writes every compared frame there instead of comparing; look at them and copy them into `apps/AmberIndex.Editor.Tests/Baselines/`. `AMBERINDEX_BASELINE_DIFFS=<folder>` writes, for each failing frame, `<name>.actual.png` and `<name>.diff.png`; CI uploads the same as the artifact `editor-baseline-diffs`, whose `.actual.png` files (renamed to `<name>.png`) can serve as the new baselines.

```bash
AMBERINDEX_UPDATE_BASELINES=/tmp/baselines dotnet test --project apps/AmberIndex.Editor.Tests     # Linux or WSL
```

Desktop head, Native AOT, from a clean `obj/` (a native compile MSBuild finds up to date prints no warnings), then the snapshot of the published binary, as `binaries.yml` runs it. The publish needs the same `vswhere.exe` PATH fix as the Native AOT smoke above; use `-r linux-x64` or `-r osx-arm64` on those systems.

```bash
dotnet publish apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -r win-x64 -o artifacts/editor-aot | tee publish.log
bash apps/aot-warning-gate.sh publish.log                                               # fails on any IL2xxx/IL3xxx; aot-known-warnings.txt is empty
artifacts/editor-aot/AmberIndex.Editor.Desktop.exe --snapshot artifacts/editor-light.png docs/articles/examples/game.tokens.json
artifacts/editor-aot/AmberIndex.Editor.Desktop.exe --snapshot artifacts/editor-dark.png --theme dark docs/articles/examples/game.tokens.json --select Enemy.Speed
```

`--snapshot <out.png> [file...]` runs headless (Skia, no display), writes a 1280 by 800 PNG, prints the frame time and exits 1 when a named file does not open; several files open as a layer stack, the first as the base. Its steps run in this order: `--new`, `--theme light|dark` (default light), `--select <path>`, `--jump-error <index>`, `--edit <text>`, `--add-group <name>`, `--add-token <name>` with `--type`, `--value` and `--description`, `--rename <name>` (a rename that rewrites references elsewhere answers Apply on the preview card, so the rename is applied and the frame shows the result), `--delete`, `--save-as <path>`, `--save`. Look at both PNGs: they are the only check that the UI renders. From source, `dotnet run --project apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -- <file> --snapshot editor.png` does the same.

Browser head, for a change to the shared UI (`apps/AmberIndex.Editor`), the browser head or the editor core: the Release publish is trimmed and compiled to WebAssembly (about four minutes; `-p:RunAOTCompilation=false` gives the interpreted build in about one), and any warning fails it, as in `docs.yml`. Serve it from a subfolder, as Pages does (every path in `index.html` must stay relative, with no `<base href="/">`), and open it in a browser: open a token file, edit, save (Chromium writes back; Firefox downloads).

```bash
dotnet publish apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj -c Release -o artifacts/editor-web
mkdir -p artifacts/site/editor && cp -R artifacts/editor-web/wwwroot/. artifacts/site/editor/
python -m http.server 8080 --directory artifacts/site                                   # then open http://localhost:8080/editor/
node eng/editor-web-smoke.mjs artifacts/editor-web/wwwroot --screenshots artifacts/editor-web-smoke   # the browser smoke, about 5 s
```

The browser smoke (Node only, no packages; headless Chrome or Edge, found in the usual places or named with `--browser <path>` or `EDITOR_SMOKE_BROWSER`) is due for any change to the browser head or the shared UI: it serves the site under `/editor/`, opens a token file through the file input, edits one number, saves by download and compares the bytes, then opens a two-file stack through Chromium's File System Access pickers (answered with handles in the origin's private file system), edits a token in each layer, saves once and checks both files, and prints `Editor web smoke OK`. `docs.yml` runs it after the publish ("Browser smoke of the editor", screenshots in the artifact `editor-web-smoke` on failure). The system's own picker dialogs stay a by-hand check: a headless browser cannot answer them. For a quick look in Debug, `dotnet run --project apps/AmberIndex.Editor.Web/AmberIndex.Editor.Web.csproj` serves it at http://localhost:5235/.

## On demand

The long mutation run, which the normal suite only samples. Its only use is after a change to the in-place writer or the incremental patch path (`TokenSet` TryPatch, `TokenDocument` edits); it is not a release step. The value is the cases per property test, spread over the fixed seeds (20000 takes a few minutes), and `AMBERINDEX_MUTATION_SEED=<number>` draws cases no earlier run drew. A failure names the seed, case and input. It covers two namespaces: `Robustness` (the mutation tests) and `Numbers` (`NumberParserEquivalenceTests`); a repeated `--filter-namespace` runs both. Below a few hundred cases the coverage guards (each route judged at least once per seed) fail by design. PowerShell: set `$env:AMBERINDEX_MUTATION_ITERATIONS` first.

```bash
AMBERINDEX_MUTATION_ITERATIONS=20000 dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -c Release --filter-namespace AmberIndex.Tests.Robustness --filter-namespace AmberIndex.Tests.Numbers
```

The benchmarks (Release; `-f net48` measures the `netstandard2.0` asset) and the allocation regression check, run after a change to a hot path; commands, scenarios and recorded results are in `benchmarks/README.md`. The allocation check is also a `/release` step; the other benchmarks are not.

```bash
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*'
```

## When someone reports a failure

- **Build fails on a missing TFM or SDK** → install the .NET 10 SDK.
- **IL2xxx / IL3xxx errors** → trimming or AOT analyzer findings; fix the reflection use, never suppress.
- **AOT publish under Git Bash fails with "'vswhere.exe' is not recognized"** → Git Bash drops the `ProgramFiles(x86)` variable, so Native AOT's linker lookup cannot find `vswhere.exe`. Run the publish from PowerShell or cmd, or first `export PATH="$PATH:/c/Program Files (x86)/Microsoft Visual Studio/Installer"`.
- **Round-trip test fails only on one machine** → line endings: check the fixture with `git ls-files --eol` (above).
- **Fails on one target only** → a `netstandard2.0` (`net48` host) vs `net10.0` difference; use the `platform-compat` agent.
- **A watcher test times out** → integration test, file-system dependent; check antivirus or a network drive before suspecting the code.

## Related

- The testing bar and conventions: [`project_rules.md`](../../../project_rules.md) → Testing.
- Commands: `/build`, `/test`, `/platform-check`.
