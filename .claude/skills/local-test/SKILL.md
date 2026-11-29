---
name: local-test
description: "Set up and verify a local AmberIndex build: prerequisites, restore, build every target, the full test suite on net8.0, net10.0 and the net48 netstandard2.0 host, and the Native AOT publish smoke test. Trigger on setting up the repo, 'get me running', a first clone, verifying an environment, 'how do I test this', or a contributor reporting that something will not build or run."
---

# Local testing setup

> **No code exists yet.** The commands below describe the intended workflow; they become valid once the solution-scaffold phase in `plan/master-plan.md` lands. That phase must replace any placeholder here with the real project paths and the exact AOT smoke command.

## Prerequisites worth pre-empting

- **The .NET 10 SDK** (`dotnet --list-sdks`). `global.json` pins the SDK feature band and opts `dotnet test` into Microsoft.Testing.Platform mode.
- **The .NET 8 runtime** (`dotnet --list-runtimes`), to run the `net8.0` tests.
- **.NET Framework 4.8** for the `net48` test target, the `netstandard2.0` host. It is built into supported Windows versions. On Linux and macOS the target does not run unless Mono is set up; say so rather than reporting the full bar met.
- **No other tools.** The core has no native dependencies and no package beyond `System.Text.Json` (on `netstandard2.0`).
- **Git line endings:** fixtures are protected by `-text` in `.gitattributes`. If round-trip tests fail on a fresh Windows clone, run `git ls-files --eol tests/` and check the fixtures show `-text`; a clone made before the rule existed must delete and re-checkout the fixtures.

## Verify a clone

```bash
dotnet --list-sdks                                  # .NET 10 present
dotnet --list-runtimes                              # .NET 8 runtime present
dotnet restore AmberIndex.slnx
dotnet build AmberIndex.slnx -c Release             # every target, warnings are errors
dotnet test --solution AmberIndex.slnx -c Release   # full suite: net8.0, net10.0 and the net48 netstandard2.0 host
git status                                          # must be clean: tests never rewrite tracked files
```

Then the Native AOT publish smoke test (exact command in `CLAUDE.md` → Build & Test once the smoke project exists). It proves the library is trim- and AOT-safe in a real published binary, which `dotnet test` cannot show.

## The one thing to tell people first

**`dotnet test` green on one target is not the bar.** The bar is the full suite on `net8.0`, `net10.0` and the `net48` `netstandard2.0` host, plus the AOT smoke test for any change that touches trimming or platform reach. If someone says "tests pass", ask which of those they ran.

## When someone reports a failure

- **Build fails on a missing TFM or SDK** → install the .NET 10 SDK; `net8.0` tests that will not start need the .NET 8 runtime.
- **IL2xxx / IL3xxx errors** → trimming or AOT analyzer findings; fix the reflection use, never suppress.
- **Round-trip test fails only on one machine** → line endings: check the fixture with `git ls-files --eol` (above).
- **Fails on one target only** → a `netstandard2.0` (`net48` host) vs `net8.0`/`net10.0` difference; use the `platform-compat` agent.
- **A watcher test times out** → integration test, file-system dependent; check antivirus or a network drive before suspecting the code.

## Related

- The testing bar and conventions: [`project_rules.md`](../../../project_rules.md) → Testing.
- Commands: `/build`, `/test`, `/platform-check`.
