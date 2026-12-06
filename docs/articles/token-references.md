# Token references in content files

A content file, such as an animation or a UI layout, can bind a property to a token in a token file it names by alias:

```text
RelativeX = {Boss:Shubby.Eye.SpreadRight}
```

`RelativeX` is the property, `Boss` the alias of a token file, and `Shubby.Eye.SpreadRight` the token's dot path in that file, the same path a DTCG alias uses. A bare `{Boss:Shubby.Eye.SpreadRight}` is a reference with no property. Tools share this syntax through AmberIndex, so a reference written in one tool reads the same in another. How a content file stores its references and its alias list is the tool's own format.

## Resolving a reference

`TokenReference.TryParse` reads either form, and `ToString` writes it back. A `TokenReferenceContext` holds the aliases, each a token file relative to the content file's folder, reads each file once, on first use, and resolves a reference to a typed value:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/TokenReferencesSnippets.cs#resolve)]

There is a `TryResolve` method for every type `TokenSet` reads (`TryResolveDouble`, `TryResolveSingle`, `TryResolveInt32`, `TryResolveColor`, `TryResolveDimension` and the rest, and `TryResolveRaw` for any type). The constructor without an opener reads from disk; pass an opener for a content stream or a web fetch.

## When a reference does not resolve

A reference that does not resolve gives a `TokenReferenceError`, never an exception; exceptions are only for mistakes in the calling code, such as a `null` argument, an alias `AddFile` is given that another file already has, or a `TokenReference` constructed from an empty part (`TryParse` returns false instead). The error's `Kind` says why:

| Kind | Meaning |
|---|---|
| `UnknownAlias` | No file has the alias. |
| `MissingFile` | The file does not exist. |
| `UnreadableFile` | The file cannot be read, or is not a token file (for example malformed JSON); `TokenError` holds the file's error when the content is the cause. |
| `MissingToken` | No token has the path; a group's path included. |
| `TokenInError` | The token is in error and never had a good value; `TokenError` holds its error. |
| `WrongType` | The token is another type (`ActualType` names it), or a `number` out of range or not whole for `TryResolveInt32` or `TryResolveSingle`. |

## Aliases, files and reloads

- `AddFile(alias, path)` takes a path relative to the base folder (`..` included) or a full local path on any drive. It refuses network and device paths (`\\server\share`, `//server/share`, `\\.\`, `\\?\`) and characters no Windows file name holds (`"*<>?|`, control characters, a `:` past the drive) with an `ArgumentException` on every system, so a content file that loads on one system loads on all. Errors name the file as the content file wrote it; `FilePath` holds its full path. The same file named with other casing loads once on Windows and macOS.
- `SuggestAlias(path)` returns the alias a file already has, or one made from its file name: `Boss.tokens.json` is `Boss`, and `Boss2` when `Boss` is taken. It adds nothing; `AddFile(alias, path)` does.
- `RemoveFile(alias)` drops an alias; its file is forgotten once no alias names it.
- `TryGetTokenSet(alias, out tokens)` gives the file's `TokenSet`, for a picker (`GetTokens`) or for handles.
- `Reload(alias)` reads a changed file again into the same `TokenSet`, so `Changed` lists exactly what changed and a token the new content breaks keeps its last good value. Each file loads with its full path as its `SourcePath`.

Each file is its own one-layer set: the aliased files are unrelated. To stack override files for one set, use [layers](layers.md).
