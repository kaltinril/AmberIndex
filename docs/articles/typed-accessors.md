# Typed accessors

The `AmberIndex.Generators` package turns a token file into C# properties while your project compiles. You write
`GameTokens.Enemy.Speed.Value` instead of `tokens.Single("Enemy.Speed").Value`. A token that is renamed or deleted
then breaks the build instead of throwing when the game starts.

## Set it up

Add the package. It brings the `AmberIndex` package with it.

```xml
<ItemGroup>
  <PackageReference Include="AmberIndex.Generators" Version="0.1.0-preview.1" />
</ItemGroup>
```

Then give the token file `AmberIndexClassName` metadata. That metadata names the generated class. A `None` or `Content` item works, so the item that copies the file to the output folder also generates its accessors:

```xml
<ItemGroup>
  <None Update="game.tokens.json" CopyToOutputDirectory="PreserveNewest" AmberIndexClassName="GameTokens" />
</ItemGroup>
```

The class goes in your project's root namespace. To choose another one, add `AmberIndexNamespace="My.Game.Tokens"`. An `AdditionalFiles` item with the same metadata works too. A file without `AmberIndexClassName` is never read.

## Read tokens

The generated class holds no values. It holds handles, so bind it to a `TokenSet` once at startup:

```csharp
var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "game.tokens.json"))));
GameTokens.Initialize(tokens);

float speed = GameTokens.Enemy.Speed.Value;
GameTokens.Enemy.Speed.Changed += (old, now) => Console.WriteLine($"Speed {old} -> {now}");
```

Each group becomes a nested class and each token a property. A property returns the set's own handle for that path,
the same one `tokens.Single("Enemy.Speed")` returns. So everything in [Hot reload and threading](hot-reload.md) applies:

- A reload updates `Value` in place and raises `Changed`.
- A token that breaks keeps its last good value.
- Reading allocates nothing.

A handle is created the first time you read its property, so `Initialize` costs nothing per token. If the set has no
token at that path, the first read throws `KeyNotFoundException`.

The set may hold the file as one of several [layers](layers.md). The properties read the merged values, so an override
layer changes what they return. Calling `Initialize` again binds every property to the new set.

## Property types

The handle type comes from what the token's value resolves to when the project compiles, by the same rules the library
uses at run time:

| The value resolves to | The property is |
|---|---|
| a `number` | `SingleTokenHandle` (a `TokenHandle<float>`) |
| an official type the library reads (`dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, `strokeStyle`, `border`, `transition`, `shadow`, `gradient`, `typography`) | `TypedTokenHandle<TokenDimension>`, `TypedTokenHandle<TokenColor>` and so on |
| anything the library keeps raw: a non-standard type such as `boolean`, a vendor type, or a value it does not read (a dimension in `em`) | `RawTokenHandle` |

A token in error when the project compiles gets no property. If your code reads it, the compile error appears beside
the diagnostic that explains the problem.

## Names

Group and token names become C# identifiers like this:

- Every character C# allows in an identifier is kept. Any other character becomes an underscore: `max-hp` is `max_hp`, and `my speed` is `my_speed`.
- Invisible formatting characters, such as a zero-width joiner, also become underscores.
- A name that cannot start an identifier gets an underscore in front: `2x` is `_2x`.
- A C# keyword is escaped: `class` is `@class`.
- A `$root` token is `Root`.
- Names that differ only by case stay separate identifiers, because C# is case-sensitive.

Two kinds of name cannot get a property. Each one is reported as a warning, and neither name gets a property, whatever their order in the file:

- **AMB1001.** Two names in the same group become the same identifier, for example `max-hp` and `max_hp`, or `$root` beside `Root`. Both are left out. If either is a group, nothing inside it gets a property.
- **AMB1002.** A name becomes an identifier the generated class already uses: the class's own name, `Initialize` at the top level, or anything that starts with two underscores (such as `--gap`). That name is left out.

Rename the token, or leave it as it is if your code never reads it.

## Diagnostics

Every problem the library finds in the token file appears as a compiler diagnostic. It points at the file, line and column, and uses the library's own message, the same text that `TokenSet.Errors` reports at run time (see [Errors and Strict](errors-and-strict.md)).

The ID is `AMB` plus the [`TokenErrorKind`](xref:AmberIndex.TokenErrorKind) number plus one, written as four digits, and the title is the kind's name. For example:

| ID | Kind |
|---|---|
| AMB0001 | `MalformedJson` |
| AMB0008 | `InvalidName` |
| AMB0009 | `CaseOnlyNameCollision` |
| AMB0017 | `MissingType` |
| AMB0018 | `UnknownType` |
| AMB0024 | `CircularAlias` |
| AMB0036 | `UnknownUnit` |

How the library's findings appear in your build:

- **Errors** are build errors.
- **Warnings** are reported as Info. A build that treats warnings as errors still passes when a design tool writes a non-standard `boolean` or a dimension in `em`.
- **AMB1001 and AMB1002** come from the generator itself, as described under [Names](#names).
- **AMB1003** is a warning from the generator itself: the accessors for the file would be more than 33,554,432 characters of source, so none are generated (the class and `Initialize` still are). No real token file comes near this; split the file if one does.
