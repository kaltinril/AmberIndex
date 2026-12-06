# AmberIndex.Generators

C# source generators for [AmberIndex](https://www.nuget.org/packages/AmberIndex):

- Typed accessors over AmberIndex handles, from a DTCG design token file: `GameTokens.Enemy.Speed` reads a token, follows
  reloads, and a renamed or deleted token is a compile error instead of a runtime throw.
- Object-to-token (`[TokenSerializable]`) and token-to-class (`[TokenMappable]`) mapping with no reflection, using the
  attributes in `AmberIndex.Mapping`.

```bash
dotnet add package AmberIndex.Generators --version 0.3.0
```

For typed accessors, mark the token file with one piece of metadata:

```xml
<ItemGroup>
  <None Update="game.tokens.json" CopyToOutputDirectory="PreserveNewest" AmberIndexClassName="GameTokens" />
</ItemGroup>
```

```csharp
var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.Load(File.ReadAllText("game.tokens.json")));
GameTokens.Initialize(tokens);
float speed = GameTokens.Enemy.Speed.Value;
```

The guides, with the naming rules, the mapping attributes and every diagnostic, are at https://github.com/kaltinril/AmberIndex.
