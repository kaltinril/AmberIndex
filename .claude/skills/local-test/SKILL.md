---
name: local-test
description: "Set up and verify a local AmberIndex build: prerequisites, restore, build every target, the full test suite on net10.0 and the net48 netstandard2.0 host, and the Native AOT publish smoke test. Trigger on setting up the repo, 'get me running', a first clone, verifying an environment, 'how do I test this', or a contributor reporting that something will not build or run."
---

# Local testing setup

## Prerequisites worth pre-empting

- **The .NET 10 SDK** (`dotnet --list-sdks`). `global.json` pins the SDK feature band and opts `dotnet test` into Microsoft.Testing.Platform mode.
- **.NET Framework 4.8** for the `net48` test target, the `netstandard2.0` host. It is built into supported Windows versions. On Linux and macOS the test project does not add the `net48` target unless you pass `-p:AmberIndexNetFrameworkHost=true`, and it only runs there if Mono is set up; say so rather than reporting the full bar met.
- **No other tools.** The core has no native dependencies and no package beyond `System.Text.Json` (on `netstandard2.0`).
- **Git line endings:** fixtures are protected by `-text` in `.gitattributes`. If round-trip tests fail on a fresh Windows clone, run `git ls-files --eol tests/` and check the fixtures show `-text`; a clone made before the rule existed must delete and re-checkout the fixtures.

## Verify a clone

```bash
dotnet --list-sdks                                  # .NET 10 present
dotnet restore AmberIndex.slnx
dotnet build AmberIndex.slnx                        # Debug build
dotnet build AmberIndex.slnx -c Release             # every target, warnings are errors
dotnet test --solution AmberIndex.slnx -c Release   # full suite: net10.0, plus the net48 netstandard2.0 host on Windows only
git status                                          # must be clean: tests never rewrite tracked files
```

Narrower runs and packing (same commands as `CLAUDE.md` → Build & Test):

```bash
# Run one test project
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj

# Run only the net48 netstandard2.0 host (Windows)
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -c Release -f net48

# Pack
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release
```

Then the Native AOT publish smoke test. It proves the library is trim- and AOT-safe in a real published binary, which `dotnet test` cannot show. Windows needs the MSVC linker (Visual Studio "Desktop development with C++"); Linux needs clang and zlib1g-dev, and `-r linux-x64` instead of `-r win-x64` (the binary has no `.exe`).

```bash
# Native AOT smoke (Windows needs MSVC; Linux needs clang + zlib1g-dev and -r linux-x64)
dotnet publish tests/AmberIndex.AotSmoke/AmberIndex.AotSmoke.csproj -c Release -r win-x64 -o artifacts/aot-smoke
artifacts/aot-smoke/AmberIndex.AotSmoke.exe   # must print "AOT smoke OK"
```

The publish must finish with zero IL2xxx/IL3xxx warnings (they are errors). Do not pass `-p:PublishAot=true` on the command line: `PublishAot` is set in the smoke project, and a command-line value reaches the core's `netstandard2.0` restore and fails with NETSDK1207.

For the same changes, the browser-wasm publish smoke (CI's `browser-wasm publish smoke` job). It needs no workload and publishes trimmed with the whole core rooted, so any trim warning anywhere in the core fails it; publish success is the bar (the output is not run). The project is not in `AmberIndex.slnx`, so solution builds skip it.

```bash
dotnet publish tests/AmberIndex.WasmSmoke/AmberIndex.WasmSmoke.csproj -c Release -o artifacts/wasm-smoke
```

Optionally, on demand, the long mutation run, which the normal suite only samples. Its only use is after a change to the in-place writer or the incremental patch path (`TokenSet` TryPatch, `TokenDocument` edits); it is not a release step. The value is the cases per property test (20000 takes a few minutes), and `AMBERINDEX_MUTATION_SEED=<number>` draws cases no earlier run drew. A failure names the seed, case and input.

```bash
AMBERINDEX_MUTATION_ITERATIONS=20000 dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -c Release --filter-namespace AmberIndex.Tests.Robustness
```

After a change to the core's package references, the package dependency check (CI runs it after pack on Linux). It fails unless the dependency groups are exactly `net10.0` (empty) and `.NETStandard2.0` (`System.Text.Json` only). It runs on `pwsh` on any OS, or Windows PowerShell 5.1; start from an empty folder, since it wants exactly one package.

```bash
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o artifacts/pack-check
pwsh eng/Test-PackageDependencies.ps1 artifacts/pack-check
```

## The one thing to tell people first

**`dotnet test` green on one target is not the bar.** The bar is the full suite on `net10.0` and the `net48` `netstandard2.0` host, plus the AOT smoke test for any change that touches trimming or platform reach. CI's full run on the PR meets that bar; a local run checks work in progress. If someone says "tests pass", ask which of those they ran.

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
