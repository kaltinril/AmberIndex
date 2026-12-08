# AmberIndex.Reflection

Optional, opt-in reflection-based object-to-token conversion and token-to-class mapping for
[AmberIndex](https://www.nuget.org/packages/AmberIndex), for tooling that cannot run a source generator (editor-time
tools, scripts, plugins loaded at run time).

> **Not for Native AOT, trimmed apps or Unity IL2CPP.** It reads members through reflection, which those toolchains can
> remove. Every entry point is annotated `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, so a trimming or Native
> AOT project gets IL2026 and IL3050 warnings where it calls them. The source generators in
> [AmberIndex.Generators](https://www.nuget.org/packages/AmberIndex.Generators) are the recommended path: they run no
> reflection and report a type they cannot map at compile time.

It follows the same mapping rules and attributes (`AmberIndex.Mapping`) as the generators and gives the same results:
the same document bytes from `ToDocument`, the same edits from `Update`, and the same `TokenMappingResult` from
`Populate`, `Create` and `Bind`.

```bash
dotnet add package AmberIndex.Reflection --version 0.4.0
```

```csharp
var context = TokenReflectionContext.FromAttributes(typeof(GameTokenContext)); // or new TokenReflectionContext()
TokenDocument document = context.ToDocument(boss);
TokenMappingResult result = context.Populate(boss, tokens, "Boss");
```

Its only package dependency is `AmberIndex`. Documentation, source and issues: <https://github.com/kaltinril/AmberIndex>
