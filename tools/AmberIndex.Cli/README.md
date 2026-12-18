# AmberIndex.Cli

`amberindex` checks, lists, queries, diffs and edits [DTCG design token](https://www.designtokens.org/) files from a
terminal or a CI job, through the [AmberIndex](https://www.nuget.org/packages/AmberIndex) library: the same reading,
resolving and editing a game or tool that loads the files gets, with plain text or `--json` output and exit codes a CI
step can gate on.

```bash
dotnet tool install -g AmberIndex.Cli --version 0.5.0
amberindex check Content/Tuning/*.tokens.json
amberindex get Enemy.Speed base.tokens.json hard.tokens.json
amberindex set Enemy.Speed 150 base.tokens.json
```

| Command | What it does |
|---|---|
| `check` | Prints every error and warning with its file, line, column, kind and path; exits 1 on an error |
| `list` | Prints each token's path and type, optionally only one type |
| `get` | Prints a token's resolved value through a layer stack |
| `diff` | Prints the tokens whose resolved values differ between two files or two layer stacks |
| `set`, `rename`, `move` | Edit token files through the library's atomic edits, changing only the edited text and rewriting every reference |

The package needs the .NET 10 runtime. Native AOT builds that need no .NET at all (Windows x64, Linux x64, macOS on
Apple silicon) are attached to each [GitHub Release](https://github.com/kaltinril/AmberIndex/releases).

Documentation: <https://kaltinril.github.io/AmberIndex/articles/cli.html>. Source and issues:
<https://github.com/kaltinril/AmberIndex>
