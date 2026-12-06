# Moving from the AnimationEditor parser

An informational note for the FlatRedBall2 AnimationEditor, whose own DTCG parser (`AnimationEditor.Core/Tokens/DesignTokenFile.cs` and the resolver beside it) AmberIndex is designed to replace. The AnimationEditor's owner decides whether and when to switch; nothing here changes the AnimationEditor.

## What AmberIndex takes over

DTCG parsing, `$type` inherited from groups, alias, `$ref` and `$extends` resolution, and token errors. The AnimationEditor's needs map to these calls:

| The AnimationEditor needs | In AmberIndex |
|---|---|
| Parse a token file | `TokenDocument.Load` from a `Stream`, `string` or UTF-8 bytes ([Getting started](getting-started.md)) |
| Resolve values | A `TokenSet` with the file as a layer; `GetSingle`, `GetDouble`, `GetInt32` and the typed reads for the other single-value types ([Value types](value-types.md)) |
| Per-token errors | `TokenSet.Errors`, each with its path, kind, severity, message, line and column; content problems never throw. The list holds warnings too (a non-standard `boolean`, a plain `"comment"` member), so filter by `Severity == TokenErrorSeverity.Error` for what blocks a token ([Errors and Strict](errors-and-strict.md)) |
| A token list for a picker | `TokenSet.GetTokens()` or `GetTokens(type)`, in document order, each with its type, description, deprecation and an in-error flag |
| Override files | More layers on the same `TokenSet` ([Layers and overrides](layers.md)) |
| Writing values back | `TokenDocument.SetValue`, `SetAlias`, `SetRawValue` and the structural edits, saving byte for byte ([Editing and saving](editing.md)) |
| Reload on change | `TokenSet.Reload`, or a `TokenFileWatcher` with `ApplyPendingChanges` on the editor's thread; handles update in place and `Changed` lists what changed ([Hot reload and threading](hot-reload.md)). The watcher maps files to layers by `TokenDocument.SourcePath`, so load the watched files with `TokenDocument.LoadFile`, or pass `TokenLoadOptions.SourcePath` when loading from a stream; a watcher over a set with no such layer in its directory throws `InvalidOperationException` |

A picker and an errors panel, for example:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/AnimationEditorNoteSnippets.cs#picker)]

`GetTokens(type)` lists the tokens whose type can be determined; a token whose type cannot (for example an alias that leads nowhere, with no `$type` of its own) is left out, and its problem is in `Errors`.

## What stays in the AnimationEditor

These are the editor's own:

- how `.achx` stores its token references and its `TokenFiles` alias list;
- finding token files;
- re-baking, locks and paste mapping.

The references themselves (`RelativeX = {Boss:Shubby.Eye.SpreadRight}`), alias generation (`Boss2` on a clash) and resolving a reference to a value are shared with other tools: `TokenReference` and `TokenReferenceContext` replace the editor's `TokenReference`, `TokenLibrary` and the resolving half of `TokenResolver` ([Token references in content files](token-references.md)).

## Behavior to check when switching

- AmberIndex follows the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) only. A token with no resolvable type is an error, never guessed from its value, and `boolean` and `string` are kept as raw JSON with a warning.
- Paths are case-sensitive.
- JSON comments and trailing commas load by default; a plain `"comment"` member loads with a warning.

## Trying it

Consumers reference AmberIndex as a NuGet package. Add it from nuget.org:

```bash
dotnet add package AmberIndex --version 0.3.0
```

To try an unreleased build from source, pack it into a local folder, add that folder as a package source, and reference the version the pack printed:

```bash
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o C:/packages/amberindex
dotnet nuget add source C:/packages/amberindex --name amberindex-local
```
