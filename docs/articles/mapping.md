# Mapping tokens to and from classes

Your own classes can be written as tokens and filled from tokens. AmberIndex can:

- **Write an object as tokens.** `ToDocument` writes a new token file. `Update` writes into an existing file and changes only the values that differ.
- **Read tokens into an object.** `Populate` fills an object you already have. `Create` makes a new one. `Bind` keeps an object up to date as the tokens change.

Two packages do this by the same rules and give the same results:

- **`AmberIndex.Generators`** generates the code while your project compiles. No reflection runs, so it works under Native AOT, trimming and Unity IL2CPP. This is the recommended way.
- **`AmberIndex.Reflection`** does the same work through reflection at run time, for tools that cannot run a source generator. See [Generators or reflection](#generators-or-reflection).

The attributes both packages read are in the `AmberIndex.Mapping` namespace of the core `AmberIndex` package.

## Set it up

Add the generator package. It brings the `AmberIndex` package with it.

```xml
<ItemGroup>
  <PackageReference Include="AmberIndex.Generators" Version="0.1.0-preview.2" />
</ItemGroup>
```

Then write a context: a `partial` class that names the types to map. `[TokenSerializable]` asks for the writing methods and `[TokenMappable]` for the reading ones. One context can carry both, and several of each.

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#model)]

The context gets these methods for each type it names:

| Attribute | Generated methods |
|---|---|
| `[TokenSerializable(typeof(T))]` | `TokenDocument ToDocument(T value)` and `TokenUpdateResult Update(TokenDocument document, T value, TokenUpdateOptions? options = null)` |
| `[TokenMappable(typeof(T))]` | `TokenMappingResult Populate(T target, TokenSet set, string basePath)` (`ref T target` for a struct), `TokenMappingResult Create(TokenSet set, string basePath, out T value)` and, for a class, `TokenBinding Bind(T target, TokenSet set, string basePath)` |

`File` and `BasePath` on `[TokenMappable]` are optional. They are explained under [Check a token file at compile time](#check-a-token-file-at-compile-time).

## Write an object as tokens

`ToDocument` writes the object's members as a new document:

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#write)]

This is the text it writes:

[!code-json[](examples/boss.tokens.json)]

Each member becomes a token, and a member that holds an object becomes a group. Every token gets its own `$type`. `DistanceWalked` is left out because of `[TokenIgnore]`, and `SpreadRight` is written as `Spread` because of `[TokenName]`. Save the document as described in [Editing and saving](editing.md).

### Update an existing file

A token file that people and other tools also edit should not be written again from scratch. `Update` writes the object into an existing document instead and changes only what differs. Take this file, formatted by hand:

[!code-json[](examples/boss-tuned.tokens.json)]

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#update)]

Only the two numbers change. The file keeps its layout, its order and the `Phase` token. In detail:

- A token whose value differs gets its value edited, and only its value text changes.
- A member with no token is added beside its siblings, in the file's own style.
- A token with no member is kept. Set `DeleteMissing` in `TokenUpdateOptions` to delete it. A delete is refused while something references the token.
- A token whose value is an alias or a `$ref` keeps its reference. Set `OverwriteReferences` to write the object's value over it.
- Every edit applies as one change, or none applies.

When nothing can be applied, `result.Applied` is false, `result.Error` holds the `TokenError` of the first refused edit, and the document is unchanged. A token whose type differs from the member's is refused this way. When the document is a layer of a `TokenSet`, an applied update updates the set at once and raises its events.

## Read tokens into an object

Here the boss's tokens are in a `Boss` group of a larger file:

[!code-json[](examples/bosses.tokens.json)]

`Populate` reads each member from the token of the same name below the base path, here `Boss`. Use an empty base path for the root group.

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#populate)]

`Create` does the same with a new object. The type needs a public parameterless constructor, or a public constructor whose parameters all match mapped members; a struct is created with its parameterless constructor (its default value when it declares none) and never a parameterized one. The generator reports `AMB0610` when a class has neither, and the context gets no `Create` for it. A C# `required` member must be set by `Create`, so one that is not mapped (`[TokenIgnore]`) also leaves the type without `Create`, with `AMB0614`, unless the constructor is marked `[SetsRequiredMembers]`.

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#create)]

A member reads the value its token resolves to, after aliases and [layers](layers.md), so an override layer changes what it reads.

### The mapping result

Problems in the tokens never throw. They are reported in the `TokenMappingResult`:

| Member | What it holds |
|---|---|
| `Succeeded` | Whether there were no problems. A member with no token is not a problem. |
| `AppliedMembers` | The members read, as `Type.Member`. Nested members follow their group's member: `BossEnemyAnimation.Eye`, then `Eye.SpreadRight`. |
| `UnmatchedMembers` | The members that kept their value because their group has no token for them, or because they cannot take one (read-only). |
| `UnmatchedTokens` | The paths of the tokens below the base path that no member reads. |
| `Errors` | The problems, each a `TokenMappingError` with a `Kind`, the token `Path`, the `Member` and a `Message`. |

A member with a problem keeps its value. The kinds of problem are:

- **`ConversionFailed`.** The token's value does not fit the member: another type, a fraction for an integer member, a number out of range, a value that is not one of an enum's defined values, or a converter that threw. A number is never truncated or rounded to fit.
- **`TokenInError`.** The token itself is in error, for example a broken alias. [Errors and Strict](errors-and-strict.md) explains these.
- **`MissingRequired`.** A member marked `[TokenRequired]`, or a C# `required` member, has no token (`Create` leaves it at its default). Otherwise a missing token only leaves the member as it is.
- **`Ambiguous`.** With `[TokenCaseInsensitive]` on the context, two token names match one member when case is ignored.

`ThrowIfFailed` throws an `InvalidOperationException` that lists the problems, for code that would rather stop. The generated methods throw `ArgumentNullException` for a null argument.

### Keep an object up to date

`Bind` populates the object, then reads it again after each change to the set: a `Reload`, an edit to one of its documents, a layer added or removed, or `ApplyPendingChanges` with a `TokenFileWatcher`. Only the members whose tokens changed are read again. Dispose the binding to stop.

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#bind)]

`binding.Initial` holds the result of the first populate and `binding.Last` the result of the latest change. A binding reads on the thread that changed the set, as the set's events do (see [Hot reload and threading](hot-reload.md)). A game that reloads on its update thread gets its objects updated there.

### Check a token file at compile time

Give `[TokenMappable]` the token file and the group the type is read from, and make the file an `AdditionalFiles` item:

```xml
<ItemGroup>
  <AdditionalFiles Include="tokens/bosses.tokens.json" />
</ItemGroup>
```

`File` is the end of the item's path, such as `bosses.tokens.json` or `tokens/bosses.tokens.json`. `BasePath` is the group, empty or left out for the root group. The generator then matches the members against the file by the same rules as a run, and warns:

| ID | When |
|---|---|
| AMB0611 | A member has no token in the file. |
| AMB0612 | A token's type does not fit its member. |
| AMB0613 | No `AdditionalFiles` item matches `File`. |
| AMB0615 | More than one `AdditionalFiles` item ends with `File`; give it more of the path. |

The check changes nothing at run time. `Populate` still reads whatever set and base path you give it.

## The mapping rules

The same rules apply in both directions.

### Members

A type's public instance properties and public fields are mapped, in declaration order, with base type members first. Static members and indexers are not. Writing needs a public getter. Reading needs a setter (`set` or `init`) or a field, or, for `Create`, a constructor parameter that matches the member. A computed property is written but not read, and a get-only auto property that `Populate` cannot set is listed in `UnmatchedMembers`.

### Types

| Member type | DTCG `$type` |
|---|---|
| `double`, `float`, `decimal`, `byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` | `number` |
| an enum | `number`, its underlying value |
| `TimeSpan` | `duration`, written in milliseconds |
| `TokenDimension`, `TokenDuration`, `TokenColor`, `TokenFontWeight`, `TokenFontFamily`, `TokenCubicBezier`, `TokenStrokeStyle`, `TokenBorder`, `TokenTransition`, `TokenShadow`, `TokenGradient`, `TokenTypography` | the matching type (see [Value types](value-types.md)) |
| a class or struct with mappable members | a group |
| `Dictionary<string, T>`, `IDictionary<string, T>`, `IReadOnlyDictionary<string, T>` | a group with one token or group per entry, named by its key |
| `T?` | as `T`. A null value writes no token. |

A null object writes no token or group. `bool`, `string` and `char` have no official DTCG type, so they need a converter. The one exception is a `string` marked `[TokenType("fontFamily")]`, which is written and read as a one-name font family. Arrays and other collections are not mapped.

A type the rules cannot map is a compile error, never skipped without a word. The writing errors are `AMB0501` to `AMB0508` and the reading errors `AMB0601` to `AMB0609`: a member type with no mapping, `bool`, `string` or `char` without a converter, a converter that cannot be used, a type that contains itself, nesting deeper than the document limit of 64 levels, a name that is not valid in DTCG, two members with one name, and a `[TokenType]` that does not fit. `AMB0607` reports reading attributes that conflict.

### Converters

For any other member type, put `[TokenConverter(typeof(MyConverter))]` on the member. The converter implements `ITokenConverter<TModel, TValue>`, where `TModel` is the member's type and `TValue` is `double` or one of the value types above, which gives the token's `$type`. `ToToken` is called when writing and `FromToken` when reading. Generated code creates the converter with `new`, so it needs a public parameterless constructor.

### Names

A token or group takes the member's name as declared: `JumpHeight` stays `JumpHeight`. To change that:

- `[TokenName("...")]` on a member sets its name.
- `[TokenNaming(TokenNamingPolicy.CamelCase)]` on the context renames every member: `CamelCase` gives `jumpHeight`, `KebabCase` gives `jump-height` and `SnakeCase` gives `jump_height`. A `[TokenName]` name and a dictionary key are never renamed.

When reading, a member tries its declared or `[TokenName]` name first, then its naming-policy name. Names are case-sensitive in DTCG, so `[TokenCaseInsensitive]` on the context is needed to also match a name that differs only by case.

A dictionary key is checked when the object is written, because the generator cannot see it. A key DTCG forbids, such as one holding `{`, throws `ArgumentException` from `ToDocument` or `Update`, and so does a `NaN` or infinite number.

### Other attributes

| Attribute | On | What it does |
|---|---|---|
| `[TokenIgnore]` | a member | Leaves the member out in both directions. |
| `[TokenDescription("...")]` | a member | Writes a `$description` on its token or group. |
| `[TokenDeprecated]`, `[TokenDeprecated("reason")]` | a member | Writes `$deprecated` as `true` or the reason. |
| `[TokenType("...")]` | a member | Names the DTCG type when the member's type alone does not say. The generator checks that it fits. |
| `[TokenPath("Shared.Gravity")]` | a member | Reads the member from that absolute path instead of below the base path. |
| `[TokenRequired]` | a member | Makes a missing token a `MissingRequired` problem. A C# `required` member is required in the same way; `Create` gives it its default value when the token is missing. |

## Generators or reflection

`AmberIndex.Reflection` gives tools that cannot run a source generator the same mapping. It follows the same rules and attributes and gives the same document bytes from `ToDocument`, the same edits from `Update`, and the same `TokenMappingResult` from `Populate`, `Create` and `Bind`.

```xml
<ItemGroup>
  <PackageReference Include="AmberIndex.Reflection" Version="0.1.0-preview.2" />
</ItemGroup>
```

A [`TokenReflectionContext`](xref:AmberIndex.Reflection.TokenReflectionContext) has the same methods as a generated context, generic over the type. `FromAttributes` takes the naming policy and case setting from a context class's attributes. `new TokenReflectionContext()` uses the defaults, and the other constructor takes them as arguments.

[!code-csharp[](../../tests/AmberIndex.Reflection.Tests/Docs/MappingSnippets.cs#reflection)]

Choose by where the code runs:

| | `AmberIndex.Generators` | `AmberIndex.Reflection` |
|---|---|---|
| Native AOT, trimming, Unity IL2CPP | Yes | No |
| A type the rules cannot map | A compile error | An `InvalidOperationException`, naming the generator's diagnostic, the first time the type is used |
| Needs | The generator running in the build | Nothing beyond the package |
| Types | Known when the project compiles | Any type, including types from plugins and scripts loaded at run time |

Use the generators in games and apps. Use reflection in editor-time tools, scripts, and plugins loaded at run time, where the types are not known when the tool compiles or a generator cannot run.

Every reflection entry point is marked `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, so a trimmed or Native AOT project gets IL2026 and IL3050 warnings where it calls one. Problems in token content are reported in the `TokenMappingResult` and never throw, as with generated code. A context caches what it learns about each type and can be used from several threads.

One difference remains. Reflection cannot see where a property without a backing field (a computed or hand-written property) was declared, so it writes that property just before the next auto-implemented property. A type that declares a public field between the two gets its tokens in a different order from the generator's. Declaring the field first, or making either property auto-implemented, gives the same order.
