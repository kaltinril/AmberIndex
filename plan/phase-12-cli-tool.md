# Phase 12: Command-line tool

> **Status**: Future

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

- [ ] T12.1.1 Write the failing tests (CLI end to end): `check` on a clean file exits 0; on a file with errors exits 1 and prints each error's path, kind, line and column; on an unreadable path exits 2; `--json` prints a stable schema to stdout and chrome to stderr; `list --type number` and `get Enemy.Speed --layer base.tokens.json --layer Hard.tokens.json` print expected output. **Accept:** red.
- [ ] T12.1.2 Implement in `tools/AmberIndex.Cli` with no reflection-based argument binding (AOT). **Accept:** tests green.

### F12.2 Diff

- [ ] T12.2.1 Write the failing tests (CLI end to end): `diff a.tokens.json b.tokens.json` prints added, removed and changed paths with old and new resolved values; no output and exit 0 when only formatting differs. **Accept:** red.
- [ ] T12.2.2 Implement on Phase 07's snapshot diff. **Accept:** tests green.

### F12.3 Edits

- [ ] T12.3.1 Write the failing tests (edit before/after through the CLI): `set`, `rename`, `move` produce the same bytes as the library calls; refused edits exit 1 with the error and leave files unchanged. **Accept:** red.
- [ ] T12.3.2 Implement. **Accept:** tests green.

### F12.4 Distribution

- [ ] T12.4.1 Pack as a .NET tool and publish AOT binaries per RID through Phase 16's release workflow. **Accept:** `dotnet tool install` works from a local feed; AOT binaries run on each OS in CI.

## Done when

- `check`, `list`, `get`, `diff`, `set`, `rename` and `move` work end to end with documented exit codes and JSON schema; tool and binaries ship through the release workflow; `CHANGELOG.md` updated.

## Decisions

- The tool package is `AmberIndex.Cli` and its command is `amberindex`, lowercase only because command names are (T01.5.3; `project_facts.md`, Packages and projects).

## Open questions

- None yet.
