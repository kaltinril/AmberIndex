# Mapping rules (shared by Phases 05 and 06)

The rules for mapping a CLR object to DTCG tokens (Phase 05, object to token) and tokens back to an object (Phase 06, token to class). One table, used in both directions. Official DTCG types only (DTCG Format Module 2025.10, sections 8 and 9); the non-standard `boolean` and `string` wait for Phase 18.

> **Status:** written for T05.1.1 and T05.1.2 by recommendation; the owner reviews it (Open questions in phase-05-object-to-token.md). Phase 06 links here.

## Member selection

- A mapped type's public instance properties with a getter and public instance fields, in declaration order (base type members first). Static, indexer and write-only members are never mapped.
- `[TokenIgnore]` leaves a member out.
- A member whose type has no mapping and no converter is a compile-time diagnostic (`AMB0501`), never skipped silently.

## CLR type to DTCG type

| CLR member type | DTCG `$type` | `$value` written |
|---|---|---|
| `double`, `float`, `decimal`, `byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` | `number` | the number (shortest round-trip text; `decimal` through `double`) |
| an enum | `number` | its underlying integer value |
| `TimeSpan` | `duration` | `{"value": <milliseconds>, "unit": "ms"}` |
| `TokenDimension`, `TokenDuration`, `TokenColor`, `TokenFontWeight`, `TokenFontFamily`, `TokenCubicBezier`, `TokenStrokeStyle`, `TokenBorder`, `TokenTransition`, `TokenShadow`, `TokenGradient`, `TokenTypography` | the matching official type | the value type's JSON (as the typed `SetValue` writes it) |
| `bool`, `string`, `char` | none | diagnostic `AMB0502` unless a converter maps it (for example a font name to `fontFamily` with `[TokenType("fontFamily")]` on a `string`, which writes a one-name family) |
| a class or struct with mappable members | a group | its members, as tokens and groups |
| `Dictionary<string, T>`, `IReadOnlyDictionary<string, T>` | a group keyed by entry | each entry as a token or group named by its key |
| `Nullable<T>` | as `T` | a null value writes no token |
| a reference that is null | none | no token or group is written |
| arrays and collections other than dictionaries | none | diagnostic `AMB0501` (Open questions: unsupported in v1) |
| any type with `[TokenConverter(typeof(C))]` on the member | the converter's | what the converter returns |

A converter is `ITokenConverter<TModel, TValue>` (write side `TValue ToToken(TModel value)`; Phase 06 adds the read side), where `TValue` is `double` or one of the value types above, which fixes the `$type`. It is created with `new` in generated code, so it needs a public parameterless constructor (`AMB0503` otherwise); no `Activator`, no reflection.

## Structure

- Nesting becomes groups: `boss.Eye.Spread` for member `Spread` of member `Eye` of the root object.
- Every token gets its own `$type` (Open questions: not hoisted to the group).
- A type that contains itself, directly or through members, is a compile-time diagnostic (`AMB0504`); object graphs are written as trees, so a cycle at run time cannot occur in a mapped graph.
- Depth is bounded by the type graph (no recursion through a cycle); the document's nesting limit (64 levels) still applies, and a deeper mapping is diagnostic `AMB0505`.

## Names

- A token or group name is the member name as declared (PascalCase stays PascalCase: `Enemy.Speed`), or the `[TokenName("...")]` given.
- A context may set a naming policy, `[TokenNaming(TokenNamingPolicy.CamelCase)]` (also `KebabCase`, `SnakeCase`), applied to member names, never to `[TokenName]` names or dictionary keys.
- A name that DTCG rejects (empty, starting with `$`, or holding `{`, `}` or `.`; spec 5.1.1) is diagnostic `AMB0506`; two members with the same name after the policy, `AMB0507`. A dictionary key is checked when written (a bad key is refused at run time, as `AddToken` refuses it).

## Metadata

- `[TokenDescription("...")]` writes `$description`; `[TokenDeprecated]` or `[TokenDeprecated("reason")]` writes `$deprecated` (`true` or the reason). Both apply to tokens and groups.
- `[TokenType("...")]` names the DTCG type for a member whose CLR type maps to more than one (a `string` to `fontFamily`), and is checked against the mapping (`AMB0508` when it does not fit).

## Reading tokens into an object (Phase 06)

- A member reads the token or group named as above, below the base path, or the absolute `[TokenPath("...")]`. Its declared (or `[TokenName]`) name is tried first, then its naming-policy name; with `[TokenCaseInsensitive]` on the context, then the one name equal to either ignoring case (two are an `Ambiguous` error).
- A number converts only when it fits: an integer or enum member takes a whole number in its range (an enum, one of its defined values), `float` and `decimal` a number within their range; never truncated. Anything else is a `ConversionFailed` error naming the path and the member, and the member keeps its value.
- A missing token leaves the member as it is (`Populate`) or at its default (`Create`), unless `[TokenRequired]`; a token in error is reported and the member keeps its value. Read-only members are listed as unmatched; computed properties are not mapped.
- With `File` (and `BasePath`) on `[TokenMappable]`, and that token file an `AdditionalFiles` item, the generator warns at compile time about a member with no token (`AMB0611`), a token of a type the member cannot read (`AMB0612`), and a file that is not an additional file (`AMB0613`), using the same matching rule as a run.
- Members read: settable or init-only properties and auto properties with a public getter, and public fields. `bool`, `string` and `char` have no built-in read until Phase 18, except a `[TokenType("fontFamily")]` string, which reads a one-name family.

## Updating an existing document (Phase 05, F05.6)

- A token whose value differs is edited with the typed or number `SetValue`, so only its value text changes.
- A member with no token is added beside its siblings in the file's own style (`AddToken`, `AddGroup`).
- A token with no member is kept, unless the caller asks to delete such tokens (refused when something references them).
- A token whose value is an alias or `$ref` is left as it is unless the caller asks to overwrite references.
- All edits apply as one atomic change, or none.
