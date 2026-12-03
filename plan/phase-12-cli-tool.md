# Phase 12: Command-line tool

> **Status**: In Progress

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

- [ ] T12.3.1 Write the failing tests (edit before/after through the CLI): `set`, `rename`, `move` produce the same bytes as the library calls; refused edits exit 1 with the error and leave files unchanged. **Accept:** red.
- [ ] T12.3.2 Implement. **Accept:** tests green.

### F12.4 Distribution

- [ ] T12.4.1 Pack as a .NET tool and publish AOT binaries per RID through Phase 16's release workflow. **Accept:** `dotnet tool install` works from a local feed; AOT binaries run on each OS in CI.

## Done when

- `check`, `list`, `get`, `diff`, `set`, `rename` and `move` work end to end with documented exit codes and JSON schema; tool and binaries ship through the release workflow; `CHANGELOG.md` updated.

## Decisions

- The tool package is `AmberIndex.Cli` and its command is `amberindex`, lowercase only because command names are (T01.5.3; `project_facts.md`, Packages and projects). Owner-approved to start with its own package ID (master plan Q34).
- F12.1 and F12.2, decided by recommendation where the plan and the design doc are silent; the user-facing surface and the JSON schema are documented in `docs/articles/cli.md`, which `CliArticleTests` holds to the tool's output:
  - The project is `net10.0` with `PublishAot` set in the csproj, so every build runs the trim and AOT analyzers. Arguments are parsed by hand (`CommandLine`) and JSON is written with `Utf8JsonWriter`: no argument-binding library, no serializer, no new package.
  - The entry point is `CliApp.Run(args, stdout, stderr, IFileSource)`; `Program.Main` passes UTF-8 writers over the standard streams and the disk. The tests run every command in process on in-memory files, so none reads the disk.
  - The assembly is `AmberIndex.Cli`, not `amberindex`: an `amberindex.dll` beside `AmberIndex.dll` is one file on a case-insensitive file system. Naming the published binary `amberindex` is F12.4's.
  - `check` resolves each positional file on its own and the `--layer` files as one stack (so a CI job can check an override file on its base); `list` and `get` read all their files as one stack in the order given; `diff` takes two files or two stacks (`--from`, `--to`).
  - Exit codes: 0 success; 1 when `check` finds an error-severity problem (warnings print but never fail), `diff` finds a difference (as `diff(1)` does, so CI can gate on drift) or `get` finds no value; 2 for bad usage or an unreadable file, which stops the run before anything reaches stdout. No arguments prints the usage to stderr and exits 2; `--help` prints it to stdout and exits 0.
  - Text output: a problem is `file:line:column: severity Kind path: message` (path `(document)` when null, `(root)` when empty); `check`'s summary goes to stderr in both modes. A value prints as the JSON text where it resolves, compacted to one line with each number and string kept as written. `--json` prints one single-line document with only JSON's required escaping; its schema is additive-only. `--strict` sets `TokenLoadOptions.Strict`.
  - Error kind names come from the tool's own table, never `Enum.ToString` (AOT), and a test holds each name to the enum's.
  - `diff` is the set's snapshot diff: it resolves the first stack, subscribes to `Changed` and calls `SetLayers` with the second, printing the changes in the event's order (`Updated` prints as `changed`). A token in error on either side is compared by its last good value, as on a reload, so `diff` notes each side with errors on stderr.
  - The Native AOT publish of the tool (zero IL2xxx and IL3xxx, then the binary run once on a token file) is a local check in the `local-test` skill until F12.4 adds its CI job on each OS.

## Open questions

- Windows shells do not expand `*.tokens.json`, so the Scope's `amberindex check Content/Tuning/*.tokens.json` works in bash but is an unreadable path in PowerShell and cmd. Should the tool expand wildcards in a file name itself? Recommendation: yes, in F12.3 or F12.4, file-name segment only, sorted ordinally.
- A composite value with an alias inside it (a `border` whose `color` is `"{color.accent}"`) prints the alias text, because the public API offers a value's raw text where it resolves but no fully resolved JSON. Printing the resolved composite needs new library API; owner decision before any is added.
