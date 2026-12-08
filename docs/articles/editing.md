# Editing and saving

Token files are shared with other tools and people, so AmberIndex never re-serializes a file. Saving a document you did not edit writes back exactly the bytes it was loaded from, and each edit changes only the text it affects: indentation, key order, number formatting, comments, line endings and the BOM stay as they were, and `$extensions`, unknown `$type` values and unknown members survive every edit.

## Saving

`Save` writes to a `Stream`; `ToUtf8Bytes` and `ToString` give the same bytes in memory:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#round-trip)]

A document that could not be read saves back its original bytes too. `TokenDocument.Version` counts the edits that changed the text, so it tells you whether there is anything to save.

## Edits return a result

Every edit returns a <xref:AmberIndex.TokenEditResult>. An edit is atomic: it applies whole, or it is refused with a `TokenError` saying why and the document is unchanged. Edits never throw for token content; they throw only for a `null` argument.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#set-value)]

An edit is refused when it would leave the file worse than before: an alias that names no token, names a group, closes a cycle or contradicts the token's type; a value that does not fit the token's type; a delete that would leave something pointing at nothing; text that is not one strict JSON value; or anything that would stop a token that resolves now from resolving.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#refused)]

## Values, aliases and descriptions

- `SetValue` sets a `number` token from a `double`, `float`, `int` or `long`, written as the shortest text that reads back as the same value (`0.35`, `140`, `1e+21`), the same on every target framework.
- `SetAlias` makes the token's `$value` an alias such as `"{Enemy.Speed}"`.
- `SetValue` also takes a typed value of every official type (`TokenDimension`, `TokenColor`, `TokenShadow` and the rest) and rewrites only the parts that change, keeping member order, formatting and aliases whose resolved part is unchanged.
- Colors are easier to read and edit by hand as hex strings. `SetValue(path, color, TokenColorForm.Hex)` and `TokenDocumentBuilder.Token(path, color, TokenColorForm.Hex)` write an `srgb` color as `"#9c0606"`, or `"#9c060680"` with an alpha below 1, instead of the 2025.10 object. Any color a hex string cannot hold exactly is written as the object. This form is outside the DTCG format: AmberIndex reads it without a warning, but other DTCG tools may not, and a document loaded with `Strict` refuses it. `SetValue(path, color)` keeps the form the token already has, and the letter case of a hex string. A color inside a composite (a border, shadow or gradient stop) is always written as the object when it changes.
- `SetRawValue` writes one strict JSON value: the way to edit a type AmberIndex keeps raw, such as the non-standard `boolean`, or to write a value exactly as you want it. A value on several lines is indented to fit where it lands.
- `SetType` changes, adds or (with `null`) removes the `$type` of a token or group. A type the value does not fit is refused.
- `SetTypeAndValue` writes a token's `$type` and `$value` as one edit, so a token can take a type its current value does not fit (a `number` becoming a `dimension`, with `{ "value": 16, "unit": "px" }` as its value), which `SetType` and `SetRawValue` each refuse alone. Only those two texts change. It is refused as one, with the document unchanged, when the token would be left without a valid type or value or a token that names it would stop resolving.
- `SetDescription` changes, adds or (with `null`) removes the `$description` of a token, a group or the root group.
- `SetDeprecated` marks a token or group deprecated, with or without a reason, or removes its `$deprecated`.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#alias-and-raw)]

## Adding and deleting

`AddToken` writes a new token at the end of its group (or at a position among its members) and creates any missing group on the path; `AddGroup` adds an empty group. New text is laid out like its neighbours: one line or one member per line, the same indentation, colon spacing, line endings and trailing-comma style. A `null` type writes no `$type`, so the token takes its group's type or its alias target's. `Delete` removes a token or a group with everything in it, together with its comma and, when it has them to itself, its lines; comments stay.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#add-delete)]

To see what a delete would break before trying it, list the references: from `GetTokens()` or `TryGetInfo`, `TokenInfo.ReferencedPath` gives the path a whole-value alias or `$ref` pointer names (`"{Enemy.Speed}"` and `"#/Enemy/Speed"` both give `Enemy.Speed`; a pointer into a value gives the token holding that place), and `TokenInfo.GetReferencedPaths()` gives every token a value names, including aliases and `{"$ref"}` objects inside composite values, found the same way `Delete` finds what it would leave pointing at nothing. The paths are as written, so one may name nothing; `TokenSet.Errors` reports that. `WrittenValue` is null for a `$ref` token, whose target `ReferencedPath` gives.

## Duplicating

`TokenDocument.Duplicate(path, newName)` copies a token, or a group with everything in it, as a new member of the same group right after it. The copy is the original's text written again under the new name: `$extensions`, `$extends`, unknown members, comments inside it and number text come along unchanged, and its aliases, pointers and `$extends` keep naming what they named. It is laid out like a member added at that position. A comment above the original, or after it on its line, stays with the original, and a copied `$root` becomes an ordinary token of its group. A copy changes no reference, so it is a document edit, not a set edit.

`Duplicate` is refused, with the document unchanged, when the path names nothing written in this document (an item that exists only through `$extends` has no text to copy), when the group already has a member named `newName` (`DuplicateKey`), when `newName` is not a valid name (`InvalidName`), or when the copy would add an error, such as a copy of an alias that names nothing. Under `Strict`, a copy of comments, unknown members or trailing commas adds errors, so it is refused too.

## Renaming and moving

Renaming or moving changes every reference to the item, so these edits belong to the `TokenSet`: they change every layer that writes the item and rewrite every alias, `$ref` pointer and `$extends` that names it or anything in it, in every layer. Each changed layer gets one new version with only the renamed key and the rewritten references changed; a moved item is written at the end of its new group, laid out like its new neighbours. The set reads the result.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#rename-move)]

A rename or move edits every layer of the set in memory, including layers you do not intend to save; each layer's `Version` says whether it changed.

## A new file

`TokenDocument.Create` starts an empty document, laid out with the indentation and line ending you give it (two spaces and `\n` by default), which the add edits then follow:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/EditingSnippets.cs#create)]
