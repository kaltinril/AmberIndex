# Moving from the AnimationEditor parser

An informational note for the FlatRedBall2 AnimationEditor, whose own DTCG parser (`AnimationEditor.Core/Tokens/DesignTokenFile.cs` and the resolver beside it) AmberIndex is designed to replace. The AnimationEditor's owner decides whether and when to switch; nothing here changes the AnimationEditor.

## What AmberIndex takes over

DTCG parsing, `$type` inherited from groups, alias, `$ref` and `$extends` resolution, and token errors. The AnimationEditor's needs map to these calls:

| The AnimationEditor needs | In AmberIndex |
|---|---|
| Parse a token file | `TokenDocument.Load` from a `Stream`, `string` or UTF-8 bytes ([Getting started](getting-started.md)) |
| Resolve values | A `TokenSet` with the file as a layer; `GetSingle`, `GetDouble`, `GetInt32` and the typed reads for the other single-value types ([Value types](value-types.md)) |
| Per-token errors | `TokenSet.Errors`, each with its path, kind, message, line and column; content problems never throw ([Errors and Strict](errors-and-strict.md)) |
| A token list for a picker | `TokenSet.GetTokens()` or `GetTokens(type)`, in document order, each with its type, description, deprecation and an in-error flag |
| Override files | More layers on the same `TokenSet` ([Layers and overrides](layers.md)) |
| Writing values back | `TokenDocument.SetValue`, `SetAlias`, `SetRawValue` and the structural edits, saving byte for byte ([Editing and saving](editing.md)) |
| Reload on change | `TokenSet.Reload`, or a `TokenFileWatcher` with `ApplyPendingChanges` on the editor's thread; handles update in place and `Changed` lists what changed ([Hot reload and threading](hot-reload.md)) |

A picker and an errors panel, for example:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/AnimationEditorNoteSnippets.cs#picker)]

`GetTokens(type)` lists the tokens whose type can be determined; a token whose type cannot (for example an alias that leads nowhere, with no `$type` of its own) is left out, and its problem is in `Errors`.

## What stays in the AnimationEditor

These are the editor's conventions for its own content files, not part of DTCG, so AmberIndex never handles them:

- `.achx` token references such as `{Boss:Shubby.Eye.SpreadRight}`, and the file aliases they use;
- finding token files;
- re-baking, locks and paste mapping.

A `.achx` reference resolves in two steps: the AnimationEditor maps the file alias (`Boss`) to a token file, and AmberIndex reads the path (`Shubby.Eye.SpreadRight`) from that file's `TokenSet`.

## Behavior to check when switching

- AmberIndex follows the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) only. A token with no resolvable type is an error, never guessed from its value, and `boolean` and `string` are kept as raw JSON with a warning.
- Paths are case-sensitive.
- JSON comments and trailing commas load by default; a plain `"comment"` member loads with a warning.

## Trying it

Consumers reference AmberIndex as a NuGet package. To try a build from source, pack it into a local folder and add that folder as a package source:

```bash
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o C:/packages/amberindex
dotnet nuget add source C:/packages/amberindex --name amberindex-local
dotnet add package AmberIndex --version <the Version in AmberIndex's Directory.Build.props>
```
