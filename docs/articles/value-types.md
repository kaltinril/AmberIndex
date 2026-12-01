# Value types

AmberIndex reads the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/)'s official types. Each single-value type has a typed read on `TokenSet` that returns a small value type, exactly as the file holds it. Every token can also be read as the JSON it was written as, with `GetRaw`.

| `$type` | Read with | Returns |
|---|---|---|
| `number` | `GetSingle`, `GetDouble`, `GetInt32` | `float`, `double`, `int` |
| `dimension` | `GetDimension` | <xref:AmberIndex.TokenDimension> |
| `duration` | `GetDuration` | <xref:AmberIndex.TokenDuration> |
| `color` | `GetColor` | <xref:AmberIndex.TokenColor> |
| `fontFamily` | `GetFontFamily` | <xref:AmberIndex.TokenFontFamily> |
| `fontWeight` | `GetFontWeight` | <xref:AmberIndex.TokenFontWeight> |
| `cubicBezier` | `GetCubicBezier` | <xref:AmberIndex.TokenCubicBezier> |
| `strokeStyle`, `border`, `transition`, `shadow`, `gradient`, `typography` | `GetRaw` | <xref:AmberIndex.RawTokenValue> |
| `boolean`, `string` and other types outside the DTCG format | `GetRaw` | <xref:AmberIndex.RawTokenValue> |

Every typed read has a `TryGet` form that returns `false` instead of throwing. A `Get` throws `KeyNotFoundException` when no token has the path and `InvalidOperationException` when the token has another type or no value. Aliases and `$ref` pointers, also inside a value, resolve first, so a read returns the value at the end of the chain.

The examples on this page read this file:

[!code-json[](examples/values.tokens.json)]

## Dimensions

A dimension is a number and a unit, `px` or `rem`. `ToPixels` converts with the size of 1 `rem` on your platform:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ValueTypesSnippets.cs#dimension)]

## Durations and curves

A duration is a number of `ms` or `s`; `ToTimeSpan` rounds to the nearest tick, the same on every target framework. A `cubicBezier` is the four control-point coordinates of an easing curve:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ValueTypesSnippets.cs#duration)]

## Colors

A color is read as written: its color space (any of the [DTCG Color Module](https://www.designtokens.org/TR/2025.10/color/)'s), three components in that space's order (`null` for `none`), an alpha (1 when the file has none) and the optional `hex` fallback. `TryToSrgbBytes` converts an `srgb` color to 8-bit channels; other color spaces have no conversion yet and return `false`.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ValueTypesSnippets.cs#color)]

## Fonts

A font family is one name or a list of fallbacks, read as a list either way. A font weight is a number from 1 to 1000 or one of the spec's names (`thin` to `extra-black`), read as its number with the name kept:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ValueTypesSnippets.cs#font)]

## Composite and non-standard types

The composite types are read with `GetRaw`, which returns the value as written. Types outside the DTCG format, such as `boolean` and `string` (which some tools add), are kept as raw JSON too, with an `UnknownType` warning, and are saved back unchanged:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ValueTypesSnippets.cs#raw)]

## Reading by kind

`TokenInfo.Kind` (from `GetTokens` or `TryGetInfo`) says which read a token takes: `Raw` for a group, a composite or a type outside the format, or the typed read's kind:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ValueTypesSnippets.cs#kind)]

A value that does not fit its type, or a unit or color space the format does not list, is reported in `TokenSet.Errors`; see [Errors and Strict](errors-and-strict.md).
