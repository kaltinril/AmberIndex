# Native AOT and trimming

AmberIndex works in Native AOT apps, trimmed apps, browser (WebAssembly) builds and Unity IL2CPP players without any configuration: no `rd.xml`, no `link.xml`, no `DynamicDependency` attributes and no trimmer roots.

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

Unity uses the `netstandard2.0` build, which follows the same rules: no reflection and no runtime code generation, so IL2CPP at any managed stripping level needs no `link.xml`. See [Using AmberIndex in Unity](unity.md).
