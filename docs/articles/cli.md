# Command-line tool

`amberindex` checks, lists, queries, diffs and edits token files from a terminal or a CI job, with the library's own reading, resolving and editing. It prints plain lines by default and one JSON document with `--json`, and its exit code says what it found.

## Install

The tool ships two ways, both from `0.2.0` on. To run a build that is not released yet, run it from a clone of the repository with `dotnet run --project tools/AmberIndex.Cli -- <arguments>`.

**As a .NET tool**, the `AmberIndex.Cli` package on nuget.org. It needs the .NET 10 runtime and runs on any system that has it:

```bash
dotnet tool install -g AmberIndex.Cli --version 0.5.0
amberindex --help
```

To pin the version a repository or CI job uses, install it as a local tool instead (`dotnet new tool-manifest`, then `dotnet tool install AmberIndex.Cli --version 0.5.0`) and run it as `dotnet amberindex`.

**As a Native AOT program** that needs no .NET at all: each [GitHub Release](https://github.com/kaltinril/AmberIndex/releases) has `amberindex-<version>-win-x64.zip`, `-linux-x64.zip` and `-osx-arm64.zip` (macOS on Apple silicon). Each holds one folder with the program, `amberindex` (`amberindex.exe` on Windows), and the licence; put the folder on your `PATH`. The release's `SHA256SUMS.txt` lists each zip's SHA-256.

Every zip and the tool package are built by the repository's release workflow on GitHub Actions, never on a developer's machine, and each carries a GitHub build provenance attestation that ties it to that workflow run. To check a download:

```bash
gh attestation verify amberindex-<version>-linux-x64.zip --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main
```

The `--signer-workflow` and `--source-ref` options make the check pass only for an attestation made by the release workflow as it is on `main`, not by a copy of it on another branch.

> [!WARNING]
> The programs are not code-signed yet. Windows SmartScreen may warn before running `amberindex.exe`, and macOS Gatekeeper blocks a downloaded `amberindex` until you allow it (System Settings > Privacy & Security > Open Anyway, or `xattr -d com.apple.quarantine amberindex`). The .NET tool package is not affected.

## Example files

The examples use the two files from [Layers and overrides](layers.md):

[!code-json[](examples/game.tokens.json)]

[!code-json[](examples/hard.tokens.json)]

## Commands

| Command | What it prints |
|---|---|
| `check <file>... [--layer <file>]...` | Every error and warning. Each positional file is resolved on its own; the `--layer` files are resolved together as one stack, so an override file may rely on its base. |
| `list <file>... [--type <type>]` | Each token's path and type (`-` when none can be determined), one per line separated by a tab; groups are not listed. |
| `get <path> <file>...` | The token's resolved value, as compact JSON. |
| `diff <a> <b>` | The tokens whose resolved values differ between two files. |
| `diff --from <file>... --to <file>...` | The same between two layer stacks. |
| `set <path> <value> <file>...` | Sets a token's value, written as JSON, in the file that writes the token last; prints the file's name. |
| `rename <path> <name> <file>...` | Renames a token or group in every file that writes it and rewrites every reference to it; prints each changed file's name. |
| `move <path> <group> <file>...` | Moves a token or group into another group (`""` for the root group) in every file that writes it and rewrites every reference to it; prints each changed file's name. |

`list`, `get`, `set`, `rename` and `move` read all their files as one layer stack, positional and `--layer` files alike, in the order given: a later file overrides an earlier one, and aliases resolve after the merge, as in a `TokenSet`.

A file name may hold the wildcards `*` (any run of characters) and `?` (one character), so `amberindex check Content/Tuning/*.tokens.json` works in PowerShell and cmd, which do not expand them. The tool expands a wildcard only in the file name, not in a folder, and only when no file has the name as written. The matches are the files of that folder, sorted by ordinal comparison, matched case-sensitively on every operating system; a pattern that matches nothing exits 2. As in a Unix shell, a file whose name starts with `.` (such as the `._game.tokens.json` files macOS leaves on some drives) matches only a pattern that starts with `.` too. Each operand of `diff <a> <b>` must match one file; a pattern that matches more exits 2, because two stacks are compared with `--from` and `--to`.

In plain-text output, every control character that comes from a token file, a file name or an argument prints as a `\uXXXX` escape: the C0 controls (tab, carriage return and line feed included), DEL, the C1 controls (U+0080 to U+009F) and the bidirectional controls (U+202A to U+202E and U+2066 to U+2069). So a token name cannot move the cursor, change the terminal's title, reorder the text shown or start a line of its own, such as a GitHub Actions `::error` command in a CI log. The only control characters in plain-text output are the tool's own line ends and the tab between a path and a type in `list`. In `--json` output, which is meant for programs, the JSON writer escapes the C0 controls, DEL and the C1 controls, and writes the bidirectional controls as they are.

| Option | Meaning |
|---|---|
| `--layer <file>` | Adds a file to the stack; repeatable. |
| `--from <file>`, `--to <file>` | `diff`: adds a file to the first or second stack; repeatable. |
| `--type <type>` | `list`: only tokens of this type, such as `number` or `color`. |
| `--json` | Prints one JSON document to stdout; summaries and messages go to stderr. |
| `--strict` | Reads the files with `TokenLoadOptions.Strict`, rejecting anything outside the DTCG format (see [Errors and Strict](errors-and-strict.md)). |
| `-h`, `--help` | Prints the usage. |
| `--` | Ends the options: every later argument is a path. |

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Success: `check` found no errors (warnings do not count), `diff` found no differences. |
| 1 | `check` found an error, `diff` found a difference, `get` found no value for the path, or an edit was refused. |
| 2 | Bad usage, a wildcard matched no file, or a file could not be read or written. Nothing is printed to stdout. |

## check

A clean file prints nothing to stdout and a summary to stderr:

```console
$ amberindex check game.tokens.json
1 file checked: 0 errors, 0 warnings
```

Each problem is one line: `file:line:column: severity Kind path: message`. The line and column are 1-based; the path is `(document)` for a problem with the whole file, such as malformed JSON, and `(root)` for the root group. The override file alone has no `$type` for its tokens:

```console
$ amberindex check hard.tokens.json
hard.tokens.json:3:5: error MissingType Enemy.Speed: No type can be determined for this token: it has no $type, its value names no token whose type it takes, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.
hard.tokens.json:4:5: error MissingType Enemy.Armor: No type can be determined for this token: it has no $type, its value names no token whose type it takes, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.
1 file checked: 2 errors, 0 warnings
```

On its base, as a game loads it, it is clean:

```console
$ amberindex check --layer game.tokens.json --layer hard.tokens.json
2 files checked: 0 errors, 0 warnings
```

## list and get

```console
$ amberindex list game.tokens.json hard.tokens.json --type number
Enemy.Speed	number
Enemy.Spread	number
Enemy.Boss.Speed	number
Enemy.Armor	number

$ amberindex get Enemy.Boss.Speed --layer game.tokens.json --layer hard.tokens.json
180

$ amberindex get color.accent game.tokens.json
{"colorSpace":"srgb","components":[1,0.5,0]}
```

A value prints as the JSON the file writes where it resolves, on one line, with each number and string kept as written (`0.50` stays `0.50`). A composite value that holds an alias inside it, such as a `border` whose `color` is `"{color.accent}"`, prints that alias text. A path no token has, a group, or a token in error with no value exits 1 with the reason (and the token's errors) on stderr.

## diff

`diff` compares resolved values, the way a `TokenSet` raises its `Changed` event on a reload: formatting, key order, line endings and descriptions never count, and a change to an alias target reports every token that resolves through it. Two files that differ only in formatting print nothing and exit 0.

```console
$ amberindex diff --from game.tokens.json --to game.tokens.json --to hard.tokens.json
changed Enemy.Speed: 120 -> 180
changed Enemy.Boss.Speed: 120 -> 180
added Enemy.Armor: 5
```

A token the second side breaks counts as a difference: `diff` prints `error <path>: <Kind>: <message>` for it, after the changes, and exits 1. A token in the same kind of error on both sides is not a difference. A token in error on the first side has no value there, so the second side fixing it prints `added <path>: <value>`, and the second side removing it prints nothing; run `check` on the first side to see those tokens. When either side has errors, `diff` also says so on stderr; run `check` on that side for every problem with its line and column.

## set, rename and move

Each edit is the library's own: `set` is `TokenDocument.SetRawValue`, `rename` and `move` are `TokenSet.Rename` and `TokenSet.Move`, on the files as one stack. An edit changes only the text it affects, and the tool writes each file it changed, in place, and prints its name. Each example starts from the two files above.

```console
$ amberindex set Enemy.Speed 150 game.tokens.json
game.tokens.json
```

Only the number changes: the line becomes `"Speed": { "$value": 150, "$description": "Walk speed in pixels per second" },`. The value is one JSON value, so a string or an alias keeps its quotes (`'"{Enemy.Spread}"'` in bash), and a composite is a JSON object. Through a stack, `set` edits the file whose value wins now, the one `get --json` names. A value that is already the token's writes nothing and prints nothing.

`rename` and `move` reach every file of the stack that writes the item or names it, and rewrite every alias, `$ref` pointer and `$extends` that names it or anything in it:

```console
$ amberindex rename Enemy.Speed Pace game.tokens.json hard.tokens.json
game.tokens.json
hard.tokens.json
```

Both files now write `Pace`, and `Enemy.Boss.Speed` becomes `"{Enemy.Pace}"`.

An edit the library refuses (an unknown path, a name already taken, a value of the wrong type, an alias that would dangle) exits 1 with the library's error on stderr and writes no file:

```console
$ amberindex rename Enemy.Speed Spread game.tokens.json
amberindex: cannot rename Enemy.Speed: DuplicateKey: 'Enemy.Spread' already exists.
```

Each file is written in place, the way the token editor saves: it keeps its attributes, permissions and links, and a hidden backup beside it holds the previous bytes until the write is complete. When an edit changes several files and one cannot be written, the files already written, and the failed one if the write stopped part way, get their previous bytes back, and the tool exits 2. A file that cannot be restored is named on stderr; the message of its failed write names the backup that holds its previous bytes.

## JSON output

With `--json`, stdout holds exactly one JSON document on one line, and the fields below are stable: later versions may add fields, never rename or remove them. A missing value is `null`. Values (`value`) are the token's JSON as `get` prints it.

`check`:

```json
{"files":["hard.tokens.json"],"errors":[{"file":"hard.tokens.json","path":"Enemy.Speed","kind":"MissingType","severity":"error","line":3,"column":5,"message":"No type can be determined ..."}]}
```

- `files`: every file checked, in order.
- `errors`: every problem, warnings included: `file`, `path` (`null` for the whole document, `""` for the root group), `kind` (a `TokenErrorKind` name), `severity` (`error` or `warning`), `line`, `column`, `message`.

`list`: `{"tokens":[{"path":"Enemy.Speed","type":"number","file":"hard.tokens.json"}]}`, where `file` is the layer that writes the token last and `type` is `null` when none can be determined.

`get`: `{"path":"Enemy.Boss.Speed","type":"number","value":180,"file":"game.tokens.json"}`, where `file` is the layer that writes the token last.

`diff`:

```json
{"changes":[{"path":"Enemy.Speed","kind":"changed","old":{"type":"number","value":120},"new":{"type":"number","value":180}},{"path":"Enemy.Armor","kind":"added","old":null,"new":{"type":"number","value":5}}]}
```

- `kind` is `added`, `removed`, `changed` or `error`; `old` is `null` for `added` and `new` is `null` for `removed`.
- An `error` entry is a token the second side breaks: `old` is its value on the first side (`null` when it had none), `new` is `null`, and `error` holds the `kind` (a `TokenErrorKind` name) and `message` of its first error. Only `error` entries have the `error` field.

`set`, `rename` and `move`: `{"written":["game.tokens.json"],"error":null}`, where `written` lists each file the edit changed, in stack order. A refused edit writes nothing:

```json
{"written":[],"error":{"kind":"DuplicateKey","path":"Enemy.Speed","message":"'Enemy.Spread' already exists."}}
```
