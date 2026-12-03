# Native AOT and trimming

AmberIndex works in Native AOT apps, trimmed apps and browser (WebAssembly) builds, and by design in Unity IL2CPP players, without any configuration: no `rd.xml`, no `link.xml`, no `DynamicDependency` attributes and no trimmer roots. The manual Unity smoke check has not run yet, so the Unity claims are not yet confirmed in a Unity build.

## Why it is safe

- **No reflection.** JSON is read with `Utf8JsonReader` and `JsonDocument`, never with reflection-based serialization, and the library uses no `JsonSerializerContext` either. Every code path is statically reachable, so the trimmer keeps exactly what is used.
- **No runtime code generation.** No `Reflection.Emit`, no dynamic methods and no expression compilation, which Native AOT and IL2CPP do not support.
- **Concrete accessors.** Values are read with `GetSingle`, `GetDimension`, `GetColor` and the other typed methods, not with generic methods over value types, which IL2CPP and Native AOT may not have compiled ahead of time.
- **Analyzed in every build.** The `net10.0` assembly is built with `IsAotCompatible`, which runs the trim, AOT and single-file analyzers with warnings as errors, and it is marked trimmable.

## Publishing a Native AOT app

Add the package and set `PublishAot` in your project as usual:

```xml
<PropertyGroup>
  <PublishAot>true</PublishAot>
</PropertyGroup>
```

Then publish for a runtime identifier, for example `dotnet publish -c Release -r win-x64`. AmberIndex adds no trim or AOT warnings (IL2xxx, IL3xxx) to the publish. The repository's CI publishes a Native AOT smoke app that loads, resolves, reads typed values, edits and saves on `win-x64`, `linux-x64` and `osx-arm64`, and fails on any such warning.

## Trimmed and browser builds

A trimmed publish (`PublishTrimmed`, including `TrimMode` `full`) keeps what AmberIndex needs with no extra setup. The CI also publishes a fully trimmed `browser-wasm` app with every trim warning reported, and fails on any warning from AmberIndex.

In the browser there is no file system: load token files from a `Stream` or a `string` you fetched, for example from an `HttpClient` response. AmberIndex never needs a file path.

## Unity IL2CPP

Unity uses the `netstandard2.0` build, which follows the same rules: no reflection and no runtime code generation, so by design IL2CPP at any managed stripping level needs no `link.xml`. The manual Unity smoke check that would confirm this has not run yet. See [Using AmberIndex in Unity](unity.md).

## The optional reflection package

`AmberIndex.Reflection` is a separate, opt-in package for tooling that cannot run a source generator, such as editor-time tools or plugins loaded at run time. Its `TokenReflectionContext` writes an object as tokens (`ToDocument`, `Update`) and reads tokens into an object (`Populate`, `Create`, `Bind`) through reflection, by the same mapping rules and attributes (`AmberIndex.Mapping`) as the generators, with the same documents and the same mapping results. `TokenReflectionContext.FromAttributes(typeof(MyContext))` takes the naming policy and case-insensitive matching from a generated context's attributes. [Mapping tokens to and from classes](mapping.md) covers both routes and when to choose each.

It is **not for Native AOT, trimmed apps or Unity IL2CPP**: reflection reads members that those toolchains can remove. Every entry point is annotated `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, on both target frameworks, so a project built with `IsAotCompatible`, `PublishTrimmed` or `PublishAot` gets IL2026 and IL3050 warnings where it calls them. The core never references the package, so the core alone stays free of these warnings. The source generators in the `AmberIndex.Generators` package are the recommended path: they run no reflection and report a type they cannot map at compile time, where the reflection package throws when the type is first used.

Members are taken in declaration order, read from metadata. A computed or hand-written property (one with no compiler-generated backing field) is placed just before the next auto-implemented property declared after it, so a type that declares a public field between such a property and the next auto-implemented property writes its tokens in a different order from the generator's; declaring the field before the property, or making either one an auto-implemented property, gives the same order.
