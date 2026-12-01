# AmberIndex.Generators

A C# source generator for [AmberIndex](https://www.nuget.org/packages/AmberIndex): it turns a DTCG design token file into
typed accessors over AmberIndex handles, so `GameTokens.Enemy.Speed` reads a token, follows reloads, and a renamed or
deleted token is a compile error instead of a runtime throw.

Add the package, then mark the token file with one piece of metadata:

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

The guide, with the naming rules and every diagnostic, is at https://github.com/kaltinril/AmberIndex.
