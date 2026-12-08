# AmberIndex

AmberIndex is a .NET library that reads, resolves, writes and hot-reloads [DTCG design token](https://www.designtokens.org/) files, following the [Design Tokens Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/).

- **Byte-identical saves.** Loading and saving a file with no edits returns the same bytes; an edit changes only the text it affects.
- **Nothing is lost.** Unknown types, `$extensions` and unknown members are kept and written back unchanged.
- **Runs everywhere.** Targets `net10.0` (trim and Native AOT compatible) and `netstandard2.0` (Unity Mono and IL2CPP, not yet checked in a Unity build; .NET Framework and other runtimes). Input is a `Stream` or a string; no reflection-based serialization.
- **One dependency.** `System.Text.Json`, on `netstandard2.0` only.

> The 0.x packages are stable releases; until 1.0, the API may change between minor versions.

## Quick start

```bash
dotnet add package AmberIndex --version 0.4.0
```

```csharp
using AmberIndex;

var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.LoadFile("game.tokens.json"));  // or Load(stream) / Load(string)

float speed = tokens.GetSingle("Enemy.Speed");                // a resolved DTCG number

SingleTokenHandle jump = tokens.Single("Enemy.JumpHeight");   // throws now if the path is mistyped
jump.Changed += (old, now) => Console.WriteLine($"JumpHeight {old} -> {now}");
float height = jump.Value;                                    // per-frame read; follows reloads
```

Content problems are never thrown: they are `TokenError`s in `tokens.Errors`.

Documentation, source and issues: <https://github.com/kaltinril/AmberIndex>

Licensed under the MIT licence.
