# Errors and Strict

Problems in a token file are reported, never thrown. Loading, resolving and reading report them as <xref:AmberIndex.TokenError> values; exceptions are only for mistakes in the calling code (a `null` argument, a `Get` for a path no token has, a document added to a second set).

Each `TokenError` has a <xref:AmberIndex.TokenErrorKind>, a <xref:AmberIndex.TokenErrorSeverity> (`Error` or `Warning`), the dot `Path` of the token or group it belongs to (`null` for a problem with the whole file, such as malformed JSON), a `Message`, and a 1-based `Line` and `Column` counted in UTF-16 characters, as editors count them.

## Two lists

- `TokenDocument.Errors` holds what loading one file finds: malformed JSON, invalid names, duplicate keys, note members, unknown `$` members, wrongly typed `$description` or `$extensions`, and the like.
- `TokenSet.Errors` is the complete list: every layer's load errors plus what resolving the merged layers finds (missing or unknown types, aliases and pointers that lead nowhere or in a circle, `$extends` problems, values that do not fit their type). Each entry names its `LayerIndex` and `Document`.

Type and reference problems are only in the set's list, because a layer alone may rely on a token or a group `$type` that another layer supplies:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ErrorsSnippets.cs#set-errors)]

A token in error cannot be read (`TryGet` returns `false`, `Get` throws `InvalidOperationException`), and `TokenInfo.IsInError` marks it in the listing. When a later state of a set leaves a token in error that had a good value before, reads keep returning that last good value while the error is listed.

## Lenient by default

JSON comments and trailing commas are not part of JSON, but they appear in the DTCG specification's own examples. They load with no error and are saved back exactly as written:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ErrorsSnippets.cs#lenient)]

Two comment placements cannot be loaded and are reported as `MalformedJson`: a comment between a property name and its colon (`"a" /* note */ : 1`), and a `//` comment that contains a line separator (U+2028) or paragraph separator (U+2029).

## Warnings

A warning marks content that is usable but questionable; it never stops a token from loading or resolving. Each is kept and saved as written:

- A plain note member such as `"comment"` is not valid DTCG (`InvalidMember`). Put a note in `$description`, and tool or team data in `$extensions`:

  [!code-csharp[](../../tests/AmberIndex.Tests/Docs/ErrorsSnippets.cs#note-member)]

- A `$type` the DTCG format does not define, such as `boolean`, `string` or a vendor type (`UnknownType`), and a unit or color space a later version of the format may add (`UnknownUnit`, `UnknownColorSpace`). These tokens keep their raw JSON; their typed reads fail:

  [!code-csharp[](../../tests/AmberIndex.Tests/Docs/ErrorsSnippets.cs#raw-warnings)]

- A `color`, `dimension` or `duration` written in the string form used before the 2025.10 format, such as `"#f00"`, `"16px"` or `"200ms"` (`LegacyValueForm`). A `"#rrggbb"` or `"#rrggbbaa"` color, which AmberIndex can write by choice, is reported only under `Strict`. The value is read and used; the format now writes it as an object. Any other string for these types (`"red"`, `"16em"`) is a `TypeMismatch` warning, and the token keeps its raw JSON.
- A `color`'s `hex` fallback that is not `#` and six hex digits (`InvalidColorHex`; the color is read from its components), unknown `$` members, duplicate member names (the last one is used), case-only name collisions and empty names.

A value that does not fit its official type at all, such as a `dimension` with no unit or a `number` written as a string, is a `TypeMismatch` error: the token has no value.

## Strict

`TokenLoadOptions.Strict` rejects anything outside the DTCG and JSON specifications: every comment and trailing comma is reported as a `StrictJsonViolation` error, and the warnings above for content outside the spec become errors. Case-only name collisions (which the specification calls valid) and empty names stay warnings.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ErrorsSnippets.cs#strict)]

`Strict` changes only what is reported and at what severity. It never changes what is parsed, kept or saved, and a comment or trailing comma reported under `Strict` blocks no token from resolving. It is set per document, when it is loaded. An edit that would add a `Strict` error is refused, so a `Strict` document refuses to make a token a hex string with `TokenColorForm.Hex`.
