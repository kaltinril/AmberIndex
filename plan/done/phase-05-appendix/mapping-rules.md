# Mapping rules (shared by Phases 05, 06 and 20)

The rules for mapping a CLR object to DTCG tokens (Phase 05, object to token) and tokens back to an object (Phase 06, token to class). One table, used in both directions, by both source generators in `src/AmberIndex.Generators` and by the optional reflection route (`src/AmberIndex.Reflection`, Phase 20), which applies the same rules at run time. Official DTCG types only (DTCG Format Module 2025.10, sections 8 and 9); the non-standard `boolean` and `string` wait for Phase 18.

> **Status:** written for T05.1.1 and T05.1.2 by recommendation, then reviewed rule by rule against the DTCG Format Module 2025.10, the design doc and the generators' code and tests, by an agent under the owner's standing directive that agents do all reviews (2026-11-30). The review fixed defects in the code (a `float` written as the digits of the nearest `double`; an overriding property counted twice; `[TokenType]` beside a converter not checked; a `long` or `ulong` beyond 2^53 losing digits, on writing and on `Update`) and corrected this text where it did not match the code; a second, independent QA pass checked the fixes and found the partial-override, covariant-override, `Update` and `ulong` cases, all fixed and tested.

## Member selection

- A mapped type's public instance properties with a public getter and its public instance fields (not `const`), in declaration order, base type members first. Static, indexer and write-only members are never mapped.
- A property and its overrides are one member, read and written through the most derived override, in the place of the declaration that started the chain. It is listed as the most derived override that declares every accessor the property has, whose own attributes then apply (attributes on the base declaration are not inherited); an override of one accessor alone leaves the declaration it overrides, with its accessors and attributes, in place. A covariant override (C# 9) is one member of the override's type. A property hidden with `new` is a second member, so it collides with the hidden one (`AMB0507` or `AMB0608`) unless one is renamed or ignored.
- Writing (Phase 05) takes every such member, computed properties included. Reading (Phase 06) takes only members that hold a value: settable or init-only properties, auto properties (get-only ones are listed as unmatched) and fields; a computed property is never read.
- `[TokenIgnore]` leaves a member out.
- A member whose type has no mapping and no converter is a compile-time diagnostic (`AMB0501`, `AMB0601`), never skipped silently.

## CLR type to DTCG type

| CLR member type | DTCG `$type` | `$value` written |
|---|---|---|
| `double` | `number` | the shortest text that reads back as the same `double` |
| `float` | `number` | the shortest text that reads back as the same `float` (`0.1f` writes `0.1`, as `SetValue(string, float)` does) |
| `byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` | `number` | the plain decimal digits, every digit kept |
| `decimal` | `number` | the nearest `double`'s shortest text (a value with more digits than a `double` holds is rounded) |
| an enum | `number` | its underlying integer value, through `double` |
| `TimeSpan` | `duration` | `{"value": <TotalMilliseconds>, "unit": "ms"}` |
| `TokenDimension`, `TokenDuration`, `TokenColor`, `TokenFontWeight`, `TokenFontFamily`, `TokenCubicBezier`, `TokenStrokeStyle`, `TokenBorder`, `TokenTransition`, `TokenShadow`, `TokenGradient`, `TokenTypography` | the matching official type | the value type's JSON (as the typed `SetValue` writes it) |
| `bool`, `string`, `char` | none | diagnostic `AMB0502` unless a converter maps it; a `string` with `[TokenType("fontFamily")]` writes (and reads) a one-name family |
| a class or struct outside the `System` and `AmberIndex` namespaces that is not a collection or delegate | a group | its members, as tokens and groups (a type with no mapped members writes an empty group) |
| `Dictionary<string, T>`, `IDictionary<string, T>`, `IReadOnlyDictionary<string, T>` | a group keyed by entry | each entry as a token or group named by its key, in the dictionary's order |
| `Nullable<T>` | as `T` | a null value writes no token |
| a reference that is null | none | no token or group is written |
| arrays, other collections, interfaces, `object`, other `System` types (`DateTime`, `Guid`) | none | diagnostic `AMB0501` (collections: unsupported in v1, Open questions) |
| any type with `[TokenConverter(typeof(C))]` on the member | the converter's | what the converter returns |

- Writing accepts any type that implements one of the three dictionary interfaces; reading needs the member to be declared as one of the three types exactly (it creates a `Dictionary<string, T>`).
- A NaN or infinite `double` or `float` throws `ArgumentException` from `ToDocument` and `Update` at run time (JSON cannot hold it), as `TokenDocumentBuilder.Token` does.

A converter is `ITokenConverter<TModel, TValue>` (`TValue ToToken(TModel value)` to write, `TModel FromToken(TValue value)` to read), where `TModel` is the member's type exactly and `TValue` is `double` or one of the value types above, which fixes the `$type`. It is created with `new` in generated code, so it must be a non-abstract class with a public parameterless constructor (`AMB0503`, `AMB0603` otherwise); no `Activator`, no reflection. A `[TokenType]` beside a converter must name the converter's type (`AMB0508`, `AMB0609` otherwise).

## Structure

- Nesting becomes groups: `boss.Eye.Spread` for member `Spread` of member `Eye` of the root object.
- Every token gets its own `$type` (Open questions: not hoisted to the group).
- A type that contains itself, directly, through members or through a dictionary's values, is a compile-time diagnostic (`AMB0504`, `AMB0604`); object graphs are written as trees, so a cycle at run time cannot occur in a mapped graph.
- Depth is bounded by the type graph (no recursion through a cycle): a mapping that nests more than 60 levels (a dictionary counts as one) is diagnostic `AMB0505` (`AMB0605`), which keeps every mapped document under the reader's 64-level nesting limit.

## Names

- A token or group name is the member name as declared (PascalCase stays PascalCase: `Enemy.Speed`), or the `[TokenName("...")]` given.
- A context may set a naming policy, `[TokenNaming(TokenNamingPolicy.CamelCase)]` (also `KebabCase`, `SnakeCase`), applied to member names, never to `[TokenName]` names or dictionary keys. `CamelCase` lowers the first letter only (`UIScale` becomes `uIScale`); `KebabCase` and `SnakeCase` lower every word and keep an acronym as one word (`UIScale` becomes `ui-scale`, `JumpHeight` becomes `jump_height`).
- A name that DTCG rejects (starting with `$`, or holding `{`, `}` or `.`; spec 5.1.1), or an empty one, is diagnostic `AMB0506` (`AMB0606`); two members with the same name after the policy, `AMB0507` (`AMB0608`). A dictionary key is checked when written: a bad key throws `ArgumentException` from `ToDocument` and `Update` at run time, as `TokenDocumentBuilder` refuses it.
- Names are case-sensitive (spec 5.1) on both sides; reading's case-insensitive fallback is opt-in (below).

## Metadata

- `[TokenDescription("...")]` writes `$description`; `[TokenDeprecated]` or `[TokenDeprecated("reason")]` writes `$deprecated` (`true` or the reason). Both apply to tokens and groups, and are written only when the member wrote something (not for a null value).
- `[TokenType("...")]` names the DTCG type for a member whose CLR type maps to more than one (a `string` to `fontFamily`), and is checked against the mapping (`AMB0508`, `AMB0609` when it does not fit, including beside a converter).

## Reading tokens into an object (Phase 06)

- A member reads the token or group named as above, below the base path, or the absolute `[TokenPath("...")]`. Its declared (or `[TokenName]`) name is tried first, then its naming-policy name; with `[TokenCaseInsensitive]` on the context, then the one name equal to either ignoring case (two are an `Ambiguous` error). `[TokenName]` with `[TokenPath]`, or `[TokenIgnore]` with any other mapping attribute, is `AMB0607`.
- A number converts only when it fits: an integer member takes a whole number in its range, an enum one of its defined values (so a combination of `[Flags]` values, which writes as its integer, does not read back), `float` and `decimal` a number within their range; never truncated. A `long` or `ulong` is read from the token's number text (`TokenMappingCollector.ReadInt64`, `ReadUInt64`), every digit kept, so one beyond 2^53 reads back exactly as writing wrote it; an exponent that leaves a whole number (`1.25e2`) reads, and a fraction or a value outside the type's range is refused, never rounded. Anything else is a `ConversionFailed` error naming the path and the member, and the member keeps its value.
- A `RawTokenValue` member reads any token as its raw JSON (reading only; writing one is `AMB0501`).
- A missing token leaves the member as it is (`Populate`) or at its default (`Create`), unless `[TokenRequired]`; a token in error is reported and the member keeps its value. Read-only members are listed as unmatched; computed properties are not mapped.
- `Create` uses a public parameterless constructor, else the public constructor with the most parameters that all match mapped members by name (ignoring case, as record parameters do) and type; a struct needs neither. A class with no such constructor gets `Populate` and `Bind` only, and warning `AMB0610`.
- With `File` (and `BasePath`) on `[TokenMappable]`, and that token file an `AdditionalFiles` item, the generator warns at compile time about a member with no token (`AMB0611`), a token of a type the member cannot read (`AMB0612`), and a file that is not an additional file (`AMB0613`), using the same matching rule as a run.
- `bool`, `string` and `char` have no built-in read until Phase 18, except a `[TokenType("fontFamily")]` string, which reads a one-name family.

## Updating an existing document (Phase 05, F05.6)

- A token whose value differs is edited, so only its value text changes; a token whose value reads the same is not touched. An integer is compared and written by its digits, so one beyond 2^53 keeps every digit.
- A member with no token is added beside its siblings in the file's own style (`AddToken`, `AddGroup`).
- A token with no member is kept, unless the caller asks to delete such tokens (`DeleteMissing`, refused when something references them).
- A token whose value is an alias or `$ref` is left as it is unless the caller asks to overwrite references (`OverwriteReferences`).
- A token whose type in the file differs from the member's refuses the update.
- All edits apply as one atomic change, or none.

## Diagnostics

Errors unless marked; the reflection route throws `InvalidOperationException` naming the same IDs.

| Writing (Phase 05) | Reading (Phase 06) | Meaning |
|---|---|---|
| `AMB0501` | `AMB0601` | The member's type has no mapping |
| `AMB0502` | `AMB0602` | `bool`, `string` or `char` with no converter or `fontFamily` |
| `AMB0503` | `AMB0603` | The converter cannot be used |
| `AMB0504` | `AMB0604` | The type contains itself |
| `AMB0505` | `AMB0605` | The mapping nests more than 60 levels |
| `AMB0506` | `AMB0606` | A token name (or `[TokenPath]`) DTCG does not allow |
| | `AMB0607` | Mapping attributes that conflict |
| `AMB0507` | `AMB0608` | Two members with one token name |
| `AMB0508` | `AMB0609` | `[TokenType]` does not fit the member or its converter |
| | `AMB0610` (warning) | No constructor `Create` can use |
| | `AMB0611` to `AMB0613` (warnings) | The `File` check: a member with no token, a token of the wrong type, a file that is not an additional file |
| | `AMB0614` (warning) | `Create` cannot set a required member: a `required` member that is not mapped, and no `[SetsRequiredMembers]` on the chosen constructor; the type gets `Populate` and `Bind` only |
| | `AMB0615` (warning) | The token file matches more than one additional file: lists every matching path and skips the `File` check |
