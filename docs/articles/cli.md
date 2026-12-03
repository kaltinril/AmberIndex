# Command-line tool

`amberindex` checks, lists, queries and diffs token files from a terminal or a CI job, with the library's own reading and resolving. It prints plain lines by default and one JSON document with `--json`, and its exit code says what it found.

> [!NOTE]
> The tool is built in `tools/AmberIndex.Cli` and runs with `dotnet run --project tools/AmberIndex.Cli -- <arguments>`. It is not published yet: the `AmberIndex.Cli` .NET tool package, the Native AOT binaries and the editing commands (`set`, `rename`, `move`) come in a later release.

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

`list` and `get` read all their files as one layer stack, positional and `--layer` files alike, in the order given: a later file overrides an earlier one, and aliases resolve after the merge, as in a `TokenSet`.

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
| 1 | `check` found an error, `diff` found a difference, or `get` found no value for the path. |
| 2 | Bad usage, or a file could not be read. Nothing is printed to stdout. |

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

A token in error on the second side is compared by its value on the first side, as a reload keeps a token's last good value, so a change can hide behind an error. When either side has errors, `diff` says so on stderr; run `check` on that side.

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

- `kind` is `added`, `removed` or `changed`; `old` is `null` for `added` and `new` is `null` for `removed`.
