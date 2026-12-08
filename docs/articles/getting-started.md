# Getting started

AmberIndex reads a [DTCG](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) token file into a `TokenDocument`, merges one or more documents in a `TokenSet`, and reads resolved values from the set by dot path.

## Install

```bash
dotnet add package AmberIndex --version 0.4.0
```

The package targets `net10.0` and `netstandard2.0`, with no dependency beyond the .NET base library (plus `System.Text.Json` on `netstandard2.0`).

## A token file

This file defines three `number` tokens (the group's `$type` applies to every token in it), one of them an alias, and a `color` token:

[!code-json[](examples/game.tokens.json)]

## Load it

`TokenDocument.Load` reads a `Stream`, a `string` or UTF-8 bytes, so the file can come from disk, `TitleContainer.OpenStream`, an HTTP response or an embedded resource. A `TokenSet` holds the documents you read values from. Here `stream` is any readable stream over the file:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/GettingStartedSnippets.cs#load)]

## Read values

Paths are the dot paths DTCG aliases use. The accessors are named after .NET types, as `JsonElement`'s are: `GetSingle`, `GetDouble` and `GetInt32`. An alias resolves to the value at the end of its chain:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/GettingStartedSnippets.cs#read)]

`GetInt32` never truncates: a value that is not a whole number, or does not fit, throws `FormatException`. `GetSingle` throws the same way for a number beyond `float`.

Each `Get` method has a `TryGet` form that returns `false` instead of throwing:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/GettingStartedSnippets.cs#try-read)]

## Other types

Every official type has a typed read too: `GetDimension`, `GetDuration`, `GetColor`, `GetFontWeight`, `GetFontFamily`, `GetCubicBezier` and the composite types' `GetStrokeStyle`, `GetBorder`, `GetTransition`, `GetShadow`, `GetGradient` and `GetTypography`, each with a `TryGet` form; see [Value types](value-types.md). `GetRaw` reads any token as the JSON it was written as, with its type. It is how you read types outside the DTCG format, such as `boolean`:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/GettingStartedSnippets.cs#raw)]

## List what the file holds

`GetTokens` lists every group and token in document order, each group before what it holds, with its type, description, deprecation, `$extensions` and whether it is in error. A picker or an editor's tree is built from it:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/GettingStartedSnippets.cs#list)]

## What throws and what is reported

Problems in token content never throw. A file that is not valid JSON still loads, with the problem in its `Errors`:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/GettingStartedSnippets.cs#bad-content)]

Exceptions are for mistakes in the calling code: a `null` argument, or a `Get` for a path no token has (`KeyNotFoundException`), or for a token of another type (`InvalidOperationException`). See [Errors and Strict](errors-and-strict.md) for the problems a file can have.

## Next

- [Layers and overrides](layers.md): a base file plus files that override it.
- [Value types](value-types.md): dimensions, durations, colors, fonts and curves.
- [Editing and saving](editing.md): change values and save without reformatting the file.
