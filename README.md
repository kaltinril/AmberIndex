<p align="center">
  <img src="AmberIndex.svg" alt="AmberIndex" width="320" />
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/AmberIndex"><img src="https://img.shields.io/nuget/v/AmberIndex.svg?logo=nuget" alt="NuGet" /></a>
  <a href="https://discord.gg/qBGnE8JwgP"><img src="https://img.shields.io/badge/Discord-chat-5865F2?logo=discord&amp;logoColor=white" alt="Discord" /></a>
</p>

# AmberIndex

A .NET library that reads, resolves, writes and hot-reloads [DTCG design token](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) files, so every tool and game runtime that shares a token file agrees on what it means.

> **Status: stable `0.x` packages; the API may change between minor versions until 1.0.** Reading, typed values for every official DTCG type, override layers, the token listing, errors, editing with byte-identical saves, cached handles, hot reload with change events and the file watcher work today (see [Usage](#usage)), as do typed accessors and object/token mapping through source generators (or the optional reflection package) and shared content-file token references (`{Alias:Token.Path}`). Phase status lives in [`plan/master-plan.md`](plan/master-plan.md).

## Why AmberIndex

**One value in a standards-based token file can drive behavior across several systems and projects at once.** AmberIndex is the shared, standards-following source of truth they all read, so every one of them agrees on what that value means.

For example, a single water "submersion" value in a DTCG token file could, all at once:

- set the water-reflection shader parameter in [ShadowDusk](https://github.com/kaltinril/ShadowDusk),
- set the resistance a character moves against in the game, and
- tell the AnimationEditor when to switch to the swimming animation (a `number` threshold, so it stays within the official DTCG types).

Change the value once, and every system that reads it follows. ShadowDusk, KernSmith, Gum, FlatRedBall, FlatRedBall 2 and the AnimationEditor are all meant to read the same files through AmberIndex. Exactly which values each of them will use is not known yet, which is why AmberIndex follows the DTCG standard instead of any one tool's needs.

## What it is

AmberIndex implements the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/). It defines no file format of its own. The one exception is opt-in: colors written as `"#rrggbb"` or `"#rrggbbaa"` strings (`TokenColorForm.Hex`), which are easier to edit by hand; AmberIndex reads them in every mode and `Strict` reports them, but other DTCG tools may not. Without it, a file AmberIndex writes is a plain DTCG file that any other DTCG tool can read.

The core package holds:

- **A reader** that loads a token file from a `Stream` or a string (never only a path, so web builds and `TitleContainer` work).
- **A resolver** for `{a.b}` aliases and alias chains, `$ref` JSON Pointers, `$extends`, `$root` and `$type` inherited from the nearest group. Circular and missing targets are errors, and a token with no resolvable type is an error, never a guess.
- **Override layers**: an ordered stack of files where later files override earlier ones by path (for example a base file, then `Hard.tokens.json`), merged as the DTCG Resolver Module defines, so aliases resolve after the merge.
- **Queries by dot path**, the same path DTCG aliases use, with accessors named after .NET runtime types the way `JsonElement` does it: `GetSingle`, `GetDouble`, `GetInt32`, one per DTCG type (`GetDimension`, `GetDuration`, ...), plus `TryGet...` forms and a raw lookup that returns any token as the JSON it was written as.
- **Cached handles** for per-frame reads that update in place on reload and raise their own change events.
- **Hot reload with change events**: a set-wide `Changed` event listing every changed path with its old and new value. A reload never throws; handles keep their last good value and an `Errors` list says what is wrong.
- **Content-file token references**: `TokenReference` and `TokenReferenceContext` parse and resolve `Property = {Alias:Token.Path}` lines, so every tool binds content to tokens with the same syntax.
- **A writer** that edits only the text it changes. Load then save with no edits returns the exact bytes, and `$extensions`, unknown `$type` values and unknown members survive every edit.

### The API at a glance

Layers, reads, handles, change events, hot reload and the file watcher in one place. For more of the API, see [Usage](#usage).

```csharp
var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.LoadFile("Content/Tuning/base.tokens.json")); // base values
tokens.AddLayer(TokenDocument.LoadFile("Content/Tuning/hard.tokens.json")); // overrides

float speed = tokens.GetSingle("Enemy.Speed");        // one-off read
var spread = tokens.Single("Shubby.Eye.SpreadRight"); // handle; throws if the path doesn't exist
spread.Changed += (old, now) => RebuildStar();

tokens.Changed += e => Log(e.Changes);               // every changed path, old and new value
var errors = tokens.Errors;                          // current problems and warnings; never thrown during a reload

// Hot reload, desktop: a watcher flags the files the layers were loaded from (LoadFile above, or
// TokenLoadOptions.SourcePath for a stream); the game applies them once a frame on its own thread.
using var watcher = new TokenFileWatcher(tokens, "Content/Tuning");
tokens.ApplyPendingChanges();   // in the update loop; a flag check when nothing changed

// Web or custom channel: reload directly from a stream or string; events fire on the caller's thread.
tokens.Reload(layerIndex: 0, newStream);
```

### DTCG coverage

AmberIndex follows the official DTCG types only. It parses the whole file structure and resolves every official type: `number`, the single-value types (`dimension`, `duration`, `fontWeight`, `fontFamily`, `color`, `cubicBezier`) and the composite types. Every other type (the non-standard and vendor types) is kept as raw JSON, so nothing is lost and nothing is rewritten.

| Feature | v1 |
| --- | --- |
| Groups, nesting, `$description` | Yes |
| `$type` inherited from the nearest group | Yes |
| `{a.b}` aliases and alias chains | Yes |
| `$ref` JSON Pointer | Yes |
| `$extends`, `$root` | Yes |
| `$deprecated`, `$extensions` | Read and exposed, never interpreted |
| `number`, `dimension`, `duration`, `fontWeight`, `fontFamily`, `cubicBezier` | Resolved |
| `color` | Resolved in every Color Module space; converted to 8-bit sRGB from every space (CSS Color 4 gamut mapping); written as the 2025.10 object, or opt-in as a `"#rrggbb"`/`"#rrggbbaa"` string (`TokenColorForm.Hex`, outside the spec) |
| Composite types (`strokeStyle`, `border`, `transition`, `shadow`, `gradient`, `typography`) | Resolved, with aliases and `$ref` inside them |
| `boolean`, `string` (not DTCG types; extensions some tools such as [Terrazzo](https://terrazzo.app/docs/reference/tokens/) add) | Raw JSON; planned later as a separate, clearly marked non-standard extension |
| Math expressions (Tokens Studio extension) | No, not in the spec |

Unknown and non-standard types from other tools are read, kept and written back unchanged. JSON `//` and `/* */` comments and trailing commas (which appear in the spec's own examples) are accepted and kept by default. A `Strict` option rejects anything outside the spec. For notes, use `$description`; for tool or team data, use `$extensions`. A plain `"comment": "..."` member is not valid DTCG, so AmberIndex keeps it but warns.

### Not in scope

- Code generation for CSS or other platforms (that is [Style Dictionary](https://styledictionary.com/)'s job).
- Reading DTCG Resolver Module documents (sets and modifiers) in v1. Override layers use AmberIndex's own API, but they merge the way the [Resolver Module](https://www.designtokens.org/TR/2025.10/resolver/) defines: later layers win, and aliases resolve after the merge.

## Who it's for

| Consumer | What it needs from AmberIndex |
| --- | --- |
| FlatRedBall 2 (FRB2) AnimationEditor (Victor's Animation Editor) | Parse, resolve, per-token errors, list tokens for a picker, reload on change. Victor will adopt AmberIndex here himself. |
| [Gum](https://github.com/vchelaru/Gum) tool | The same, plus an embedded editor panel that adds and edits tokens |
| FRB2 game runtimes (desktop, mobile, web) | Load from a stream, read values by path every frame, hot reload |
| [FlatRedBall](https://flatredball.com/) editor | Parse and resolve |
| [ShadowDusk](https://github.com/kaltinril/ShadowDusk) and [KernSmith](https://github.com/kaltinril/Kernsmith) | The author's own projects; which values they read is not decided yet |
| Unity projects | Load and read through the `netstandard2.0` build on Mono and IL2CPP |

A search of NuGet, GitHub and the DTCG tool list found no maintained, spec-compliant C# library; the only full .NET implementation is F# and AGPL-3.0, so it can't be used or copied. AmberIndex fills that gap.

## Platforms

AmberIndex multi-targets `netstandard2.0;net10.0`:

- **.NET 10** (`net10.0`, the current LTS), Native AOT and trimming safe (`IsAotCompatible`). Projects on other modern .NET versions use the `netstandard2.0` build.
- **`netstandard2.0`** for Unity (Mono and IL2CPP) and every other older or limited .NET runtime, so it runs wherever the consumers run. No `Reflection.Emit` and no reflection that IL2CPP stripping could break. Unity support is by design: the manual Unity smoke check has not run yet (see [Unity](docs/articles/unity.md)).
- No dependencies beyond the .NET base library, plus the `System.Text.Json` package on `netstandard2.0` (in-box on .NET 10). Unity does not include `System.Text.Json`, so a Unity project ships that package's DLLs next to AmberIndex's. JSON is read with `Utf8JsonReader`/`JsonDocument`, never reflection-based serialization.
- Tests run on .NET 10 and .NET Framework 4.8 (which exercises the `netstandard2.0` build).
- `TokenFileWatcher` is not available in the browser or on iOS and tvOS (`[UnsupportedOSPlatform]`) and may be unavailable on some Unity platforms; those builds reload through `Reload(...)` instead.

## Installation

```bash
dotnet add package AmberIndex --version 0.5.0
```

The package targets `net10.0` and `netstandard2.0` and depends on nothing beyond the .NET base library, plus the `System.Text.Json` package on `netstandard2.0`.

Tooling that cannot run a source generator can add the optional `AmberIndex.Reflection` package, which writes objects as tokens and maps tokens into objects through reflection, by the same rules and attributes as the generators. It is opt-in and **not for Native AOT, trimmed apps or Unity IL2CPP** (its entry points warn with IL2026 and IL3050); the `AmberIndex.Generators` source generators are the recommended path. See [Native AOT and trimming](docs/articles/aot-and-trimming.md#the-optional-reflection-package).

The `amberindex` command-line tool checks, queries, diffs and edits token files from a terminal or a CI job. From `0.2.0` it ships as the `AmberIndex.Cli` .NET tool (`dotnet tool install -g AmberIndex.Cli --version 0.5.0`) and as Native AOT zips on each GitHub Release, beside the standalone token editor's; see [the command-line tool](docs/articles/cli.md#install) and [the token editor](docs/articles/editor.md#download). The token editor also runs in the browser, with nothing to install: <https://kaltinril.github.io/AmberIndex/editor/>.

## Usage

Load one or more token files into a `TokenSet` and read resolved values by dot path. A file comes from any `Stream`, a `string` or UTF-8 bytes:

```csharp
var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.Load(baseFile)); // layer 0: the base values
tokens.AddLayer(TokenDocument.Load(hardFile)); // layer 1: overrides for hard mode

float speed = tokens.GetSingle("Enemy.Speed");          // the later layer wins
float bossSpeed = tokens.GetSingle("Enemy.Boss.Speed"); // an alias, resolved after the merge
if (!tokens.TryGetSingle("Enemy.Jump", out float jump))
{
    jump = 300; // no token has the path; GetSingle would throw KeyNotFoundException
}

TokenColor accent = tokens.GetColor("color.accent");       // dimension, duration, fontWeight and the rest too
string raw = tokens.GetRaw("color.accent").GetRawText();   // any token as the JSON it was written as
```

Problems in a file are never thrown: they are `TokenError` entries in `TokenDocument.Errors` (what loading one file finds) and `TokenSet.Errors` (everything, including aliases and types resolved across layers). Exceptions are for mistakes in the calling code, such as a `Get` for a path no token has.

Edit a document and save it; only the edited text changes, and an edit that would leave a dangling alias or invalid JSON is refused with the document unchanged:

```csharp
var document = TokenDocument.Load(stream);
TokenEditResult result = document.SetValue("Enemy.Speed", 140); // only the text 120 becomes 140
document.Save(output);
```

The articles in [`docs/articles/`](docs/articles/getting-started.md) cover [getting started](docs/articles/getting-started.md), [layers and overrides](docs/articles/layers.md), [value types](docs/articles/value-types.md), [hot reload and threading](docs/articles/hot-reload.md), [typed accessors](docs/articles/typed-accessors.md), [errors and `Strict`](docs/articles/errors-and-strict.md), [editing and saving](docs/articles/editing.md), [mapping tokens to and from classes](docs/articles/mapping.md), [the token editor](docs/articles/editor.md), [the command-line tool](docs/articles/cli.md), [token references in content files](docs/articles/token-references.md), [one value, many systems](docs/articles/one-value-many-systems.md), [Native AOT and trimming](docs/articles/aot-and-trimming.md), [Unity](docs/articles/unity.md) and [moving from the AnimationEditor parser](docs/articles/animation-editor.md); the C# snippets in them are compiled and run by the test suite, apart from the generated-code example in the typed accessors article.

## Building from source

Prerequisites: the .NET 10 SDK (pinned in `global.json`). The .NET Framework 4.8 tests, which exercise the `netstandard2.0` build, run on Windows, where 4.8 is built in.

```bash
dotnet build AmberIndex.slnx
dotnet test --solution AmberIndex.slnx

# The docs site (docfx is a local tool); output in docs/_site
dotnet tool restore
dotnet docfx docs/docfx.json --warningsAsErrors
```

The standalone token editor (Avalonia, desktop and browser) has its own solution and instructions in [`apps/README.md`](apps/README.md); building it needs the WebAssembly workload (`dotnet workload install wasm-tools`). The Native AOT, browser-wasm and package checks are listed in the [`local-test` skill](.claude/skills/local-test/SKILL.md).

## Repository layout

| Path | What it holds |
| --- | --- |
| [`design-token-library.md`](design-token-library.md) | The design document: purpose, requirements, scope and the API sketch. The source of truth for what AmberIndex does. |
| [`plan/`](plan/master-plan.md) | Phase plans. Start with `master-plan.md`; finished phases move to `plan/done/`. |
| [`LICENSE`](LICENSE) | The MIT licence. |
| [`CHANGELOG.md`](CHANGELOG.md) | Notable changes, [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. |
| `AmberIndex.svg`, `AmberIndex-icon.svg` | Logo and icon. |
| [`CLAUDE.md`](CLAUDE.md), `project_*.md`, `.claude/` | Contributor and agent workflow: rules, facts, decisions, agents and skills. |

## Prior art and acknowledgements

- [Terrazzo](https://github.com/terrazzoapp/terrazzo) (JavaScript, MIT): the reference for spec behavior. Its non-standard `boolean` and `string` types are not followed (yet).
- The [Design Tokens Community Group](https://www.designtokens.org/) for the DTCG Format Module.
- The library's design is by Victor Chelaru ([`design-token-library.md`](design-token-library.md)).

## License

MIT. See [`LICENSE`](LICENSE).

## Contributing

Before changing code:

- Read [`CLAUDE.md`](CLAUDE.md) (the project's purpose and its rules, including test-first development) and [`project_rules.md`](project_rules.md) (naming, code, the testing bar, docs and plan process). Scope comes from [`design-token-library.md`](design-token-library.md); a feature it does not mention is raised with the owner first.
- Build and run the full test suite as in [Building from source](#building-from-source). Run `dotnet test --solution AmberIndex.slnx` before every commit; for the reader, writer, resolver, layers, handles or events it is that full run, never a filtered one. The other checks (Native AOT, browser-wasm, the package checks) are listed in the [`local-test` skill](.claude/skills/local-test/SKILL.md).
- Load then save must stay byte-identical, so never change the bytes or line endings of a file under `tests/AmberIndex.Tests/Fixtures/`.
