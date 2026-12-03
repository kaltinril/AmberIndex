# Phase 12: Command-line tool

> **Status**: Complete

**Goal:** A developer or CI job checks, queries, diffs and safely edits token files from the command line (`amberindex check Content/Tuning/*.tokens.json --json`), with machine-readable output and meaningful exit codes.

**Design doc:** Not in the design doc; proposed. Beyond design doc; owner-approved as a Future phase, and Victor may review it through a GitHub issue. It exposes existing library features only: per-token errors (Requirements, AnimationEditor row), dot-path queries (Requirement 2), layer diffs (Requirement 7), value and structural edits (Writing token files).

**Depends on:** Phase 02 (check, get, list); Phase 03 (set, rename, move); Phase 07's snapshot diff (diff command).

**Can run in parallel with:** Phases 04 to 11.

**Why an extra phase:** consumers keep token files in their repos (FRB2 content, Gum projects, the AnimationEditor's files), so a CI lint step that fails on broken aliases or missing types catches errors before a game loads them; AI agents working in those repos get the same scriptable loop `gumcli` gives Gum projects. The owner approved the CLI as a Future phase; schedule it when the core is ready.

## Scope

- Commands: `check` (all `TokenError`s, `--json`, exit 0/1/2 like `gumcli`), `list` (paths, types, filters), `get` (resolved value of a path through a layer stack), `diff` (changed paths between two files or two layer stacks), `set`, `rename`, `move` (through the library's atomic edits).
- Distribution as a .NET tool and as Native AOT single-file binaries.

### Out of scope

- Formatting or pretty-printing commands (the library never re-serializes a file).
- Conversion to CSS or other formats (design non-goal).

## Features

### F12.1 Check, list and get

- [x] T12.1.1 Write the failing tests (CLI end to end): `check` on a clean file exits 0; on a file with errors exits 1 and prints each error's path, kind, line and column; on an unreadable path exits 2; `--json` prints a stable schema to stdout and chrome to stderr; `list --type number` and `get Enemy.Speed --layer base.tokens.json --layer Hard.tokens.json` print expected output. **Accept:** red.
- [x] T12.1.2 Implement in `tools/AmberIndex.Cli` with no reflection-based argument binding (AOT). **Accept:** tests green.

### F12.2 Diff

- [x] T12.2.1 Write the failing tests (CLI end to end): `diff a.tokens.json b.tokens.json` prints added, removed and changed paths with old and new resolved values; no output and exit 0 when only formatting differs. **Accept:** red.
- [x] T12.2.2 Implement on Phase 07's snapshot diff. **Accept:** tests green.

### F12.3 Edits

- [x] T12.3.1 Write the failing tests (edit before/after through the CLI): `set`, `rename`, `move` produce the same bytes as the library calls; refused edits exit 1 with the error and leave files unchanged. **Accept:** red.
- [x] T12.3.2 Implement. **Accept:** tests green.

### F12.4 Distribution

- [x] T12.4.1 Pack as a .NET tool and publish AOT binaries per RID through Phase 16's release workflow. **Accept:** `dotnet tool install` works from a local feed; AOT binaries run on each OS in CI. Done: `AmberIndex.Cli` packs as a framework-dependent .NET tool (command `amberindex`); `eng/Test-ToolPackage.ps1` installs it from a local feed with `--tool-path` and runs it, in `ci.yml`'s `CLI tool package (<os>)` jobs on each OS and in `release.yml` before the push. `.github/workflows/binaries.yml` publishes the tool and the editor with Native AOT for win-x64, linux-x64 and osx-arm64, runs the `amberindex` binary on the article's example files and zips each; `ci.yml` calls it on every PR into `main` and `release.yml` calls it before it publishes, then attests the zips and the tool package and attaches the zips and `SHA256SUMS.txt` to the GitHub Release (T16.3.1).

## Done when

- `check`, `list`, `get`, `diff`, `set`, `rename` and `move` work end to end with documented exit codes and JSON schema; tool and binaries ship through the release workflow; `CHANGELOG.md` updated.

## Decisions

- The tool package is `AmberIndex.Cli` and its command is `amberindex`, lowercase only because command names are (T01.5.3; `project_facts.md`, Packages and projects). Owner-approved to start with its own package ID (master plan Q34).
- F12.1 and F12.2, decided by recommendation where the plan and the design doc are silent; the user-facing surface and the JSON schema are documented in `docs/articles/cli.md`, which `CliArticleTests` holds to the tool's output:
  - The project is `net10.0` with `PublishAot` set in the csproj, so every build runs the trim and AOT analyzers. Arguments are parsed by hand (`CommandLine`) and JSON is written with `Utf8JsonWriter`: no argument-binding library, no serializer, no new package.
  - The entry point is `CliApp.Run(args, stdout, stderr, IFileSource)`; `Program.Main` passes UTF-8 writers over the standard streams and the disk. `IFileSource` reads, writes and lists files, so the tests run every command in process on in-memory files and none touches the disk.
  - The assembly is `AmberIndex.Cli`, not `amberindex`: an `amberindex.dll` beside `AmberIndex.dll` is one file on a case-insensitive file system. Naming the published binary `amberindex` is F12.4's.
  - `check` resolves each positional file on its own and the `--layer` files as one stack (so a CI job can check an override file on its base); `list` and `get` read all their files as one stack in the order given; `diff` takes two files or two stacks (`--from`, `--to`).
  - Exit codes: 0 success; 1 when `check` finds an error-severity problem (warnings print but never fail), `diff` finds a difference (as `diff(1)` does, so CI can gate on drift), `get` finds no value or the library refuses an edit; 2 for bad usage, a wildcard that matches no file, or a file that cannot be read or written, which stops the run before anything reaches stdout. No arguments prints the usage to stderr and exits 2; `--help` prints it to stdout and exits 0.
  - Text output: a problem is `file:line:column: severity Kind path: message` (path `(document)` when null, `(root)` when empty); `check`'s summary goes to stderr in both modes. A value prints as the JSON text where it resolves, compacted to one line with each number and string kept as written. `--json` prints one single-line document with only JSON's required escaping; its schema is additive-only. `--strict` sets `TokenLoadOptions.Strict`.
  - Error kind names come from the tool's own table, never `Enum.ToString` (AOT), and a test holds each name to the enum's.
  - `diff` is the set's snapshot diff: it resolves the first stack, subscribes to `Changed` and calls `SetLayers` with the second, printing the changes in the event's order (`Updated` prints as `changed`). The event compares a token in error by its last good value, so after the changes `diff` reports each path in an error-severity error of the second side's `Errors`, kind `error` with its first error's kind and message and its last good value as `old`, unless the first side has an error of the same kind at that path. Each side with errors is also noted on stderr.
- F12.3 and the batch A follow-ups, decided by recommendation where the plan and the design doc are silent:
  - `set <path> <value> <file>...`, `rename <path> <name> <file>...` and `move <path> <group> <file>...` read their files as one stack, as `get` does (a single file is a stack of one). `set` is `TokenDocument.SetRawValue` (the value is JSON text, so every type is reachable) on the layer whose value wins now (`TokenInfo.LayerIndex`, the file `get --json` names), or the top layer, which refuses, when no token has the path. `rename` and `move` are the library's set-level `TokenSet.Rename` and `TokenSet.Move`, so they reach every layer that writes the item or names it and rewrite aliases, `$ref` and `$extends` exactly as the library does; `move` takes the library's new parent group path, `""` for the root.
  - An applied edit writes each file whose `Version` changed, in stack order, and prints its name (`--json`: `{"written":[...],"error":null}`). A refused edit writes nothing and exits 1 with `amberindex: cannot <command> <path>: <Kind>: <message>` on stderr (`--json`: the error's `kind`, `path` and `message` on stdout).
  - A file is written through `IFileSource.Write`; on the disk that is the editor's `InPlaceFileWriter`, compiled into the tool by `<Compile Include Link>` from `src/AmberIndex.Editor.Core`, so the tool and the editor save one way (in place, attributes and links kept, a backup until the write completes). When one of several files cannot be written, the files already written get their previous bytes back and the run exits 2, so an edit never lands in some layers only.
  - An argument that starts with `-` and a digit is an operand, so `set Enemy.Speed -5 file` needs no `--`.
  - The tool expands `*` and `?` in a file argument's file name (never a folder) when the argument names no existing file, through `IFileSource.Exists` and `GetFileNames`: `FileSystemName.MatchesSimpleExpression`, case-sensitive on every OS so a pattern selects the same files everywhere, matches sorted ordinally; a pattern nothing matches exits 2. Every file argument expands: each match of a positional `check` file is checked on its own, and a pattern in a stack adds its matches in order.
  - The Native AOT publish of the tool (zero IL2xxx and IL3xxx, then the binary run on a token file) is also a local check in the `local-test` skill, because the binaries workflow runs only on PRs into `main`.
- F12.4, decided by recommendation where the plan and the design doc are silent:
  - The tool package is one framework-dependent .NET tool (`PackAsTool`, a `DotnetTool` package with `tools/net10.0/any`), not .NET 10's RID-specific or Native AOT tool packages. It installs with plain `dotnet tool install -g AmberIndex.Cli` on every OS and architecture with the .NET 10 runtime, from any SDK that can install tools; the RID-specific form needs the .NET 10 SDK to install, a pack of each RID on its own OS collected into the release job, and a pointer package that must reach nuget.org after every RID package (a pointer published first breaks every install), plus a nuget.org package ID per RID. The Native AOT builds ship as the release zips instead. With no `ToolPackageRuntimeIdentifiers`, the csproj's `PublishAot` leaves the pack framework-dependent.
  - The tool package carries no `.snupkg`: its `.pdb` files are inside it.
  - The release zips are `amberindex-<version>-<rid>.zip` and `AmberIndex.Editor-<version>-<rid>.zip`, each one top-level folder of that name with `LICENSE`. The tool's binary is renamed `amberindex` (`amberindex.exe`) in the zip, where no `AmberIndex.dll` sits beside it; the editor zip is its publish folder. Debug symbols (`.pdb`, `.dbg`, `.dSYM`) stay out, since nothing needs them to run and the native ones are large. Windows zips through .NET's `ZipFile` (forward-slash entry names), Linux and macOS through `zip`, which keeps the execute bit.
  - One reusable workflow, `binaries.yml`, builds every zip, and both `ci.yml` (every PR into `main` and push to `main`) and `release.yml` call it, so the release attaches files built by the path every PR into `main` has run; `editor.yml`'s AOT publish job moved into it. The release job `needs` it, so a failed binary stops the release before anything is published.
  - Attestation (`actions/attest`, build provenance; `actions/attest-build-provenance` v4 is a wrapper over it whose README sends new workflows there) runs in the release job only, over the six zips and the tool package, so pull request builds create no attestations; only that job holds `attestations: write`. A re-run that finds the GitHub Release already there replaces its files (`--clobber`), so every attached file matches that run's checksums and attestations.

## Open questions

- **Owner question, new library API:** a composite value with an alias inside it (a `border` whose `color` is `"{color.accent}"`) prints the alias text in `get` and `diff`, because the public API offers a value's raw text where it resolves but no fully resolved JSON. Printing the resolved composite needs new public API in the core (such as a resolved-JSON accessor on `TokenSet`). Should it be added, and in which phase? Until then the tool prints the alias text, as documented.
