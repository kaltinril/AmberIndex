# netstandard2.0 and Unity research (T01.4.4, T01.4.5, T01.7.4)

Research input for Phase 01, written 2026-11-29 by the `platform-compat` session. Nothing here is decided: decisions go to `project_decisions.md` and facts to `project_facts.md` once the owner confirms them. Every factual claim carries a source link; anything that could not be checked is marked **UNVERIFIED**.

Method: package versions, dependency groups, package sizes and DLL sizes come from nuget.org metadata only (the flat-container `index.json` and `.nuspec`, the registration leaves and the catalog leaves, whose `packageEntries` list each file's uncompressed `length`). No package was downloaded and no DLL was opened. Unity facts come from docs.unity3d.com, Unity package changelogs, the UnityNuGet source and forum or issue-tracker threads (marked as such, since those are not official documentation).

Related input: [utf8jsonreader-spike.md](utf8jsonreader-spike.md) (the D-02 reader spike, which tested System.Text.Json 11.0.0 on `net48`, in-box 8.0.34 on `net8.0` and in-box 10.0.15 on `net10.0`).

---

## 1. T01.4.5: the netstandard2.0 dependency weight for Unity

### 1.1 Which System.Text.Json version

| Line | Latest stable on nuget.org | Published | .NET support status | Source |
|---|---|---|---|---|
| 11.x | **11.0.0** (current stable) | 2026-11-10 | STS, supported until 2028-11-14 | [versions](https://api.nuget.org/v3-flatcontainer/system.text.json/index.json), [catalog leaf](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.10.42/system.text.json.11.0.0.json), [release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json) |
| 10.x | 10.0.15 | 2026-11-10 | LTS, supported until 2028-11-14 | [registration](https://api.nuget.org/v3/registration5-gz-semver2/system.text.json/10.0.15.json), [release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json) |
| 9.x | 9.0.23 | 2026-11-10 | **end of life 2026-11-10** | same sources |
| 8.x | 8.0.6 | 2025-07-08 | **end of life 2026-11-10** | [registration](https://api.nuget.org/v3/registration5-gz-semver2/system.text.json/8.0.6.json), [release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json) |

Notes:

- 10.x and 11.x reach end of support on the same day (2028-11-14), because STS releases are now supported for 24 months ([release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json)).
- The in-box `System.Text.Json` on the `net10.0` target is 10.0.15 (the spike's measurement) and the latest .NET 10 runtime is 10.0.15 ([release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json)). Pinning the package at 10.0.x would put the same `System.Text.Json` source line on the `net10.0` target and on the `netstandard2.0` host.
- The 11.0.0 package has `lib` folders only for `net10.0`, `net11.0`, `net462` and `netstandard2.0`; its `net8.0`/`net9.0` dependency groups are gone ([11.0.0 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/11.0.0/system.text.json.nuspec), [catalog leaf](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.10.42/system.text.json.11.0.0.json)). This does not affect AmberIndex, whose `net8.0` and `net10.0` targets use the in-box assembly, provided the `PackageReference` is conditioned on `netstandard2.0` only.
- **Flag for the owner (outside this task):** .NET 8 reached end of life on 2026-11-10 ([release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json)), 19 days ago. The `net8.0` target is decided (D-01); this note only records the date so the owner can decide whether that changes anything.

### 1.2 The netstandard2.0 dependency tree for 11.0.0 (and 10.0.15)

From the `.NETStandard2.0` dependency group of each `.nuspec`, walked transitively. 10.0.15 has the **same package set and the same versions** for the shared packages; only the three `10.0.15`-versioned packages differ ([10.0.15 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/10.0.15/system.text.json.nuspec)).

```
System.Text.Json 11.0.0
├── Microsoft.Bcl.AsyncInterfaces 11.0.0
│   └── System.Threading.Tasks.Extensions 4.6.3
│       └── System.Runtime.CompilerServices.Unsafe 6.1.2
├── System.IO.Pipelines 11.0.0
│   ├── System.Buffers 4.6.1
│   ├── System.Memory 4.6.3
│   │   ├── System.Buffers 4.6.1
│   │   ├── System.Numerics.Vectors 4.6.1
│   │   └── System.Runtime.CompilerServices.Unsafe 6.1.2
│   └── System.Threading.Tasks.Extensions 4.6.3
├── System.Text.Encodings.Web 11.0.0
│   ├── System.Buffers 4.6.1
│   ├── System.Memory 4.6.3
│   └── System.Runtime.CompilerServices.Unsafe 6.1.2
├── System.Buffers 4.6.1
├── System.Memory 4.6.3
├── System.Runtime.CompilerServices.Unsafe 6.1.2
└── System.Threading.Tasks.Extensions 4.6.3
```

Sources: [System.Text.Json 11.0.0](https://api.nuget.org/v3-flatcontainer/system.text.json/11.0.0/system.text.json.nuspec), [Microsoft.Bcl.AsyncInterfaces 11.0.0](https://api.nuget.org/v3-flatcontainer/microsoft.bcl.asyncinterfaces/11.0.0/microsoft.bcl.asyncinterfaces.nuspec), [System.IO.Pipelines 11.0.0](https://api.nuget.org/v3-flatcontainer/system.io.pipelines/11.0.0/system.io.pipelines.nuspec), [System.Text.Encodings.Web 11.0.0](https://api.nuget.org/v3-flatcontainer/system.text.encodings.web/11.0.0/system.text.encodings.web.nuspec), [System.Memory 4.6.3](https://api.nuget.org/v3-flatcontainer/system.memory/4.6.3/system.memory.nuspec), [System.Threading.Tasks.Extensions 4.6.3](https://api.nuget.org/v3-flatcontainer/system.threading.tasks.extensions/4.6.3/system.threading.tasks.extensions.nuspec), [System.Buffers 4.6.1](https://api.nuget.org/v3-flatcontainer/system.buffers/4.6.1/system.buffers.nuspec), [System.Numerics.Vectors 4.6.1](https://api.nuget.org/v3-flatcontainer/system.numerics.vectors/4.6.1/system.numerics.vectors.nuspec), [System.Runtime.CompilerServices.Unsafe 6.1.2](https://api.nuget.org/v3-flatcontainer/system.runtime.compilerservices.unsafe/6.1.2/system.runtime.compilerservices.unsafe.nuspec).

**Nine DLLs** in total. Sizes: `.nupkg` size is the catalog leaf's `packageSize` (all target frameworks, analyzers and docs included); DLL size is the catalog leaf's `packageEntries` uncompressed `length` for `lib/netstandard2.0/<name>.dll`.

| Package | Version (11.0.0 tree) | `.nupkg` size | `lib/netstandard2.0` DLL | Same in 10.0.15 tree? 10.0.15 DLL size |
|---|---|---|---|---|
| System.Text.Json | 11.0.0 | 2,204,970 B | **860,968 B** | 10.0.15: 767,824 B |
| Microsoft.Bcl.AsyncInterfaces | 11.0.0 | 103,995 B | 28,968 B (`netstandard2.1`: 21,288 B) | 10.0.15: 27,944 B (`netstandard2.1`: 20,304 B) |
| System.IO.Pipelines | 11.0.0 | 240,595 B | 93,480 B | 10.0.15: 85,288 B |
| System.Text.Encodings.Web | 11.0.0 | 341,352 B | 89,936 B | 10.0.15: 87,336 B |
| System.Memory | 4.6.3 | 192,935 B | 145,176 B | same |
| System.Numerics.Vectors | 4.6.1 | 136,872 B | 159,496 B | same |
| System.Buffers | 4.6.1 | 67,724 B | 23,832 B | same |
| System.Threading.Tasks.Extensions | 4.6.3 | 74,604 B | 27,936 B | same |
| System.Runtime.CompilerServices.Unsafe | 6.1.2 | 75,106 B | 19,256 B | same |
| **Total, all nine `netstandard2.0` DLLs** | | | **1,449,048 B (about 1.38 MiB)** | **1,344,088 B (about 1.28 MiB)** |

Sources: catalog leaves for [System.Text.Json 11.0.0](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.10.42/system.text.json.11.0.0.json), [Microsoft.Bcl.AsyncInterfaces 11.0.0](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.15.35/microsoft.bcl.asyncinterfaces.11.0.0.json), [System.IO.Pipelines 11.0.0](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.08.09/system.io.pipelines.11.0.0.json), [System.Text.Encodings.Web 11.0.0](https://api.nuget.org/v3/catalog0/data/2026.11.10.13.38.05/system.text.encodings.web.11.0.0.json), [System.Memory 4.6.3](https://api.nuget.org/v3/catalog0/data/2026.04.10.00.14.09/system.memory.4.6.3.json), [System.Numerics.Vectors 4.6.1](https://api.nuget.org/v3/catalog0/data/2026.04.10.00.17.49/system.numerics.vectors.4.6.1.json), [System.Buffers 4.6.1](https://api.nuget.org/v3/catalog0/data/2026.04.10.00.14.09/system.buffers.4.6.1.json), [System.Threading.Tasks.Extensions 4.6.3](https://api.nuget.org/v3/catalog0/data/2026.04.10.00.14.09/system.threading.tasks.extensions.4.6.3.json), [System.Runtime.CompilerServices.Unsafe 6.1.2](https://api.nuget.org/v3/catalog0/data/2026.04.10.00.14.09/system.runtime.compilerservices.unsafe.6.1.2.json); 10.0.15 sizes from the catalog leaves linked by each package's registration leaf (`https://api.nuget.org/v3/registration5-gz-semver2/<id>/10.0.15.json`).

Other package contents a Unity consumer must not copy: the System.Text.Json package also carries its JSON source generator under `analyzers/dotnet/roslyn3.11`, `roslyn4.0` and `roslyn4.4` (about 280 KB each plus 13 resource DLLs per Roslyn version) ([catalog leaf](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.10.42/system.text.json.11.0.0.json)). Only the `lib/netstandard2.0` DLLs belong in a Unity project.

### 1.3 The 8.0.6 tree, for comparison

```
System.Text.Json 8.0.6
├── Microsoft.Bcl.AsyncInterfaces 8.0.0 → System.Threading.Tasks.Extensions 4.5.4 → System.Runtime.CompilerServices.Unsafe 4.5.3
├── System.Text.Encodings.Web 8.0.0 → System.Buffers 4.5.1, System.Memory 4.5.5, System.Runtime.CompilerServices.Unsafe 6.0.0
├── System.Buffers 4.5.1
├── System.Memory 4.5.5 → System.Buffers 4.5.1, System.Numerics.Vectors 4.4.0, System.Runtime.CompilerServices.Unsafe 4.5.3
├── System.Runtime.CompilerServices.Unsafe 6.0.0   (the highest in the graph, so NuGet resolves 6.0.0)
└── System.Threading.Tasks.Extensions 4.5.4
```

Eight DLLs (no `System.IO.Pipelines`, which System.Text.Json added as a dependency in 9.0). `netstandard2.0` DLL sizes: System.Text.Json 608,552 B; Microsoft.Bcl.AsyncInterfaces 26,784 B; System.Text.Encodings.Web 79,120 B; System.Memory 142,752 B; System.Numerics.Vectors 163,712 B; System.Buffers 21,376 B; System.Threading.Tasks.Extensions 25,984 B; System.Runtime.CompilerServices.Unsafe 6.0.0 18,024 B; **total 1,086,304 B (about 1.04 MiB)**. Sources: [8.0.6 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/8.0.6/system.text.json.nuspec), [9.0.23 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/9.0.23/system.text.json.nuspec) (first line with Pipelines among those checked), and the registration and catalog leaves for each package at those versions (`https://api.nuget.org/v3/registration5-gz-semver2/<id>/<version>.json`).

### 1.4 What NuGet gives a .NET Framework consumer (the net48 host)

System.Text.Json 10.0.15 and 11.0.0 ship a separate `lib/net462` build and a `.NETFramework4.6.2` dependency group, which adds `System.ValueTuple 4.6.2` ([11.0.0 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/11.0.0/system.text.json.nuspec)). The `net462` System.Text.Json DLL (874,280 B) is a different binary from the `netstandard2.0` one (860,968 B) ([catalog leaf](https://api.nuget.org/v3/catalog0/data/2026.11.10.14.10.42/system.text.json.11.0.0.json)). NuGet picks `lib/net462` for a `net48` project, which the reader spike observed directly ([utf8jsonreader-spike.md](utf8jsonreader-spike.md), *Plan correction*). Consequence and fix: section 4.1.

### 1.5 What Unity already ships, and which DLLs a Unity consumer must add

**API compatibility level.** Since Unity 2021.2 the two choices are *.NET Standard 2.1* (the default) and *.NET Framework* (".NET Framework 4.8 plus additional APIs from .NET Standard 2.1"); before 2021.2 they were *.NET Standard 2.0* and *.NET 4.x* ([Unity 6 manual, API compatibility levels](https://docs.unity3d.com/Manual/dotnet-profile-support.html), [OpenUPM: registry changes for Unity 2021.2](https://openupm.com/blog/registry-changes-to-conform-to-net-standard-2-1-shipped-with-unity-2021-2-1e9753d49826/)). `netstandard2.0` plug-ins are supported under both levels ([Unity 6 manual, managed plug-in table](https://docs.unity3d.com/Manual/dotnet-profile-support.html)). Unity 2021 LTS, 2022 LTS and Unity 6 are therefore all on the 2.1-era profiles.

**Assemblies that are part of .NET Standard 2.1** (and so are provided by Unity 2021.2+ itself): `System.Buffers`, `System.Memory`, `System.Numerics.Vectors` and `System.Threading.Tasks.Extensions` are in the `netstandard2.1` reference set; `System.Runtime.CompilerServices.Unsafe`, `Microsoft.Bcl.AsyncInterfaces`, `System.IO.Pipelines`, `System.Text.Encodings.Web` and `System.Text.Json` are not ([UnityNuGet `DotNetHelper.cs`, list taken from `NETStandard.Library.Ref`](https://github.com/bdovaz/UnityNuGet/blob/master/src/UnityNuGet/DotNetHelper.cs)). Unity "added all APIs from System.Memory DLL to its .NET Standard 2.1 profile"; a project that still contains a NuGet `System.Memory.dll` "cannot compile with Unity 2021.2", and `System.Runtime.CompilerServices.Unsafe` "used to be included in Unity's .NET Standard 2.1 profile by mistake and has been removed", so it must still be shipped ([OpenUPM blog](https://openupm.com/blog/registry-changes-to-conform-to-net-standard-2-1-shipped-with-unity-2021-2-1e9753d49826/)). UnityNuGet encodes the same rule: its `netstandard2.0` assets carry the define constraint `!UNITY_2021_2_OR_NEWER` and its `netstandard2.1` assets `UNITY_2021_2_OR_NEWER` ([UnityNuGet `appsettings.json`](https://github.com/bdovaz/UnityNuGet/blob/master/src/UnityNuGet.Server/appsettings.json)).

**DLL set per Unity version** (System.Text.Json 11.0.0 sizes; 10.0.15 and 8.0.6 in brackets):

| Unity | DLLs the consumer adds | Total |
|---|---|---|
| 2021.2 and later (2021 LTS, 2022 LTS, Unity 6), either compatibility level | System.Text.Json, System.Text.Encodings.Web, System.IO.Pipelines, Microsoft.Bcl.AsyncInterfaces (**its `netstandard2.1` build**), System.Runtime.CompilerServices.Unsafe (unless another package in the project already ships it, see 1.6) | 1,084,928 B, about 1.03 MiB (10.0.15: 980,008 B; 8.0.6, which has no Pipelines: 724,800 B) |
| 2021.1 and older | all nine `netstandard2.0` DLLs from 1.2 | 1,449,048 B (10.0.15: 1,344,088 B; 8.0.6: 1,086,304 B) |

A Unity forum guide gives the same 2021.2+ list (skip Buffers, Memory, Numerics.Vectors, Threading.Tasks.Extensions; take the `netstandard2.1` build of Microsoft.Bcl.AsyncInterfaces; keep Unsafe and Encodings.Web) ([Unity Discussions, "System.Text.Json .NET Standard 2.0"](https://discussions.unity.com/t/systen-text-json-net-standard-2-0/868255); forum post, read through a search summary because the site blocks automated readers). The Pipelines entry is mine: 11.0.0 and 10.0.15 depend on it (1.2). Whether IL2CPP and the Unity linker accept a missing `System.IO.Pipelines` that AmberIndex never calls is **UNVERIFIED**; ship it until the F16.5 smoke check shows otherwise. Microsoft.Bcl.AsyncInterfaces is not optional when the writer uses `Utf8JsonWriter`, which implements `IAsyncDisposable` ([Utf8JsonWriter class](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonwriter)).

### 1.6 Known clashes

| Clash | What happens | Source |
|---|---|---|
| A NuGet `System.Memory.dll` (also Buffers, Numerics.Vectors, Threading.Tasks.Extensions) in a 2021.2+ project | Compile error: types exist twice ("The type 'StandardFormat' exists in both 'System.Memory, Version=4.0.1.0' ..."). Fix: remove the DLL. | [OpenUPM blog](https://openupm.com/blog/registry-changes-to-conform-to-net-standard-2-1-shipped-with-unity-2021-2-1e9753d49826/); [Unity Discussions thread](https://discussions.unity.com/t/error-the-type-standardformat-exists-in-both-system-memory-version-4-0-1-0-culture-neutral-pu/858996) (forum) |
| A stray `System.Memory.dll` with IL2CPP | IL2CPP build failure "Sequence contains no matching element" when processing `ReadOnlySpan<T>` from a project's own `System.Memory.dll`; span and `ReadOnlyMemory<T>` parameters failing on WebGL/IL2CPP in a project that shipped its own System.Memory | [Unity issue 23922](https://issuetracker.unity.com/issues/23922/windows-il2cpp-build-fails-with-sequence-contains-no-matching-element-when-processing-readonlyspant-from-yarnsystemmemorydll); [Unity Discussions thread 914544](https://discussions.unity.com/t/il2cpp-doesnt-support-readonlymemory-t-or-readonlyspan-byte-method-parameters/914544) (forum; both read through search summaries, details **UNVERIFIED**) |
| `System.Runtime.CompilerServices.Unsafe.dll` shipped by a Unity package and by the consumer | "Multiple precompiled assemblies with the same name" compile error, or `MissingMethodException` when an older copy wins | [com.unity.collections changelog](https://docs.unity3d.com/Packages/com.unity.collections@2.6/changelog/CHANGELOG.html): 2.6.8 (2026-07-10) "Removed the System.IO.Hashing.dll and System.Runtime.CompilerServices.Unsafe.dll precompiled assemblies from the package. This avoids compile errors that could occur if those DLLs were included multiple times", so Collections 2.x up to 2.6.7 shipped its own copy; Collections 0.11.0 had removed an earlier copy. Older reports: [Collections vs MessagePack](https://discussions.unity.com/t/bug-1214643-2019-3-0f5-system-runtime-compilerservices-unsafe-clashes-with-imported-dll/773958), [com.unity.pipeline ships an Unsafe.dll with assembly version 4.0.4.0](https://discussions.unity.com/t/com-unity-pipeline-ships-an-outdated-unsafe-dll-causing-missingmethodexception-after-collections-2-6-8/1735411), [AI Assistant package Unsafe.dll](https://issuetracker.unity3d.com/issues/ai-assistant-breaks-compilation-of-packages-using-system-dot-runtime-dot-compilerservices-dot-unsafe-via-auto-referencing) (forum and issue tracker, read through search summaries) |
| A package that references a newer System.Text.Json than Unity's own BCL-extension copy | CS1705 version error | [Unity issue tracker, CS1705 with BCLExtensions assemblies](https://issuetracker.unity3d.com/issues/cs1705-error-is-thrown-when-bclextensions-assemblies-override-higher-version-nuget-dependencies) (title only; page body not machine-readable, details **UNVERIFIED**) |
| System.Text.Json inside source generators in Unity 2021.3 and 2022.3 | "Unity only supports version 6.0.0-preview of the 'System.Text.Json' namespace" (stated in the analyzers and source-generator page) | [Unity 2022.3 manual, Roslyn analyzers](https://docs.unity3d.com/2022.3/Documentation/Manual/roslyn-analyzers.html) |
| Strong-name exact version matching | Mono resolves strong-named assemblies by exact version by default; `PlayerSettings.assemblyVersionValidation` turned that off and is now deprecated "due to the introduction of binding redirects" | [Unity scripting API, assemblyVersionValidation](https://docs.unity3d.com/ScriptReference/PlayerSettings-assemblyVersionValidation.html) |
| com.unity.nuget.newtonsoft-json | **No clash found.** The package wraps Newtonsoft.Json 13.0.2, whose `netstandard2.0` group has no dependencies | [package docs](https://docs.unity3d.com/Packages/com.unity.nuget.newtonsoft-json@3.2/manual/index.html), [changelog](https://docs.unity3d.com/Packages/com.unity.nuget.newtonsoft-json@3.2/changelog/CHANGELOG.html), [Newtonsoft.Json 13.0.2 nuspec](https://api.nuget.org/v3-flatcontainer/newtonsoft.json/13.0.2/newtonsoft.json.nuspec) |

The assembly version inside System.Runtime.CompilerServices.Unsafe 6.1.2 and the version Collections 2.6.x shipped are **UNVERIFIED** (that would need the DLLs opened, which this research does not do). The F16.5 smoke check should record them from the Unity console.

### 1.7 Does Utf8JsonReader cover the parser's needs on netstandard2.0?

Yes. The members the parser needs are documented for `netstandard-2.0` through the package (the docs moniker `netstandard-2.0-pp`, the same moniker set as `netframework-4.6.2-pp`):

- [`TokenStartIndex`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader.tokenstartindex) ("the index that the last processed JSON token starts at ... For comments, this value points to before the first comment delimiter"), [`ValueSpan`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader.valuespan), [`ValueIsEscaped`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader.valueisescaped), [`BytesConsumed`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader.bytesconsumed), [`JsonReaderOptions.AllowTrailingCommas`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonreaderoptions.allowtrailingcommas) and [`JsonCommentHandling.Allow`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsoncommenthandling) ("treats them as valid tokens. While reading, the caller can access the comment values").
- `JsonDocument` cannot keep comments: `JsonDocumentOptions.CommentHandling` throws for anything above `Skip` ("Comments cannot be stored in a JsonDocument, only the Skip and Disallow comment handling modes are supported") ([JsonDocumentOptions.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System/Text/Json/Document/JsonDocumentOptions.cs), [Strings.resx](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/Resources/Strings.resx)). This supports D-02's `Utf8JsonReader` recommendation independently of the spike.
- The spike verified the offsets on all four hosts, including `net48` on both the `net462` and the `netstandard2.0` System.Text.Json builds ([utf8jsonreader-spike.md](utf8jsonreader-spike.md)).

**It does not reduce the DLL set.** `Utf8JsonReader` is compiled into `System.Text.Json.dll`, which references the whole dependency graph in 1.2; there is no reader-only package ([11.0.0 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/11.0.0/system.text.json.nuspec), [Utf8JsonReader API page, assembly System.Text.Json.dll](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonreader)).

**Members the parser must not use on netstandard2.0** (detail in 2.3): `Utf8JsonReader.GetDouble`/`TryGetDouble`/`GetSingle` (they call `Utf8Parser.TryParse`, which on `netstandard2.0` is System.Memory's pre-.NET Core 3.0 algorithm) and `Utf8JsonWriter.WriteNumberValue(double)` (writes `G17` on non-.NET targets).

### 1.8 Would an older major (8.x) reduce clashes for Unity?

Only marginally, and it is now a bad trade:

- **Gain:** one DLL fewer (no `System.IO.Pipelines`), about 255 KB less on 2021.2+ (724,800 B against 980,008 B for 10.0.15), and lower assembly versions of Unsafe (6.0.0) and Memory (4.5.5), which older Unity packages are more likely to tolerate (sizes from 1.3 and 1.5).
- **No gain on the real clash:** the Unsafe clash in 1.6 comes from *any* second copy of `System.Runtime.CompilerServices.Unsafe.dll`, whatever its version; 8.x still needs that DLL ([8.0.6 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/8.0.6/system.text.json.nuspec)).
- **Cost:** System.Text.Json 8.x is out of support since 2026-11-10 ([release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json)), so future vulnerabilities in it get no fix. 8.0.0 to 8.0.4 carry advisories GHSA-hh2w-p6rv-4g7w and GHSA-8g4q-xg66-9fp4 on nuget.org (8.0.5 and 8.0.6 none) ([registration index](https://api.nuget.org/v3/registration5-gz-semver2/system.text.json/index.json)). Both concern `JsonSerializer`, which AmberIndex never calls ([GitLab advisory CVE-2024-43485](https://advisories.gitlab.com/pkg/nuget/system.text.json/CVE-2024-43485/), [GitLab advisory CVE-2024-30105](https://advisories.gitlab.com/pkg/nuget/system.text.json/CVE-2024-30105/)), but NuGet Audit flags packages, not call paths.
- **The floor matters for NuGet consumers only.** Unity consumers do not use NuGet, so they copy whichever DLL versions they choose; the package's dependency version is the minimum NuGet consumers get. A lower floor lets a Unity project that already has an older System.Text.Json reuse it, but only if Unity's binding redirects (1.6) map the higher version AmberIndex was compiled against, which is **UNVERIFIED**.

### 1.9 Proposed conclusion for `project_facts.md` (pending owner confirmation)

- Pin System.Text.Json **10.0.x** (LTS, end of support 2028-11-14, same date as 11.x; same package set as 11.0.0; smaller System.Text.Json DLL; same source line as the in-box assembly on `net10.0`), referenced on `netstandard2.0` only. 11.0.0 is equally acceptable; 8.x is not (out of support).
- The `netstandard2.0` closure is nine DLLs, about 1.28 MiB for 10.0.15 (about 1.38 MiB for 11.0.0). Unity 2021.2+ consumers ship five of them (System.Text.Json, Encodings.Web, IO.Pipelines, the `netstandard2.1` build of Bcl.AsyncInterfaces, Unsafe), about 0.93 MiB for 10.0.15; Memory, Buffers, Numerics.Vectors and Threading.Tasks.Extensions must *not* be shipped there.
- The known clash is `System.Runtime.CompilerServices.Unsafe.dll` shipped twice (Collections 2.x before 2.6.8, Pipeline, AI Assistant); the Unity install guide (Phase 15) says to keep exactly one copy.
- `Utf8JsonReader` alone covers the parser (token positions, comments, trailing commas) on `netstandard2.0`, and does not shrink the DLL set.

---

## 2. T01.4.4: polyfill strategy for APIs missing on netstandard2.0

### 2.1 Options

| Option | How | Fits when | Risk |
|---|---|---|---|
| A. `#if NET` at the call site | Two code paths in the method | The modern path is a pure optimization with obviously identical results | Paths drift; the `netstandard2.0` path only runs on the `net48` host |
| B. Internal polyfill, same name and namespace, compiled only on `netstandard2.0` | `#if !NET` file under `src/AmberIndex/Polyfills/` declaring the missing type `internal` | Compiler-required attributes and types (nullable attributes, `IsExternalInit`, `CallerArgumentExpressionAttribute`, platform attributes, `Index`/`Range`) | None at runtime; attributes carry no behavior |
| C. Internal polyfill as a C# 14 `extension` block | `extension(double) { public static bool IsFinite(double d) ... }` in an internal static class, `#if !NET` | Missing *static or instance members* on existing BCL types (`ArgumentNullException.ThrowIfNull`, `Math.Clamp`, `Dictionary.TryAdd`, `double.IsFinite`); call sites stay identical on every target | Requires `LangVersion` 14 (the .NET 10 SDK, which the `net10.0` target needs anyway). The .NET runtime uses this exact pattern for its own downlevel builds ([DoublePolyfills.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/Common/src/Polyfills/DoublePolyfills.cs), [System.Text.Json.csproj polyfill list](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System.Text.Json.csproj)) |
| D. One in-repo implementation used on every target | No `#if`; the BCL is not used for that behavior | Behavior that differs between the .NET Framework/Mono BCL and .NET Core 3.0+ (number parsing and formatting, UTF-8 validation) | Code to maintain; must be proven against the modern BCL |
| E. Third-party polyfill package (PolySharp, Polyfill, Microsoft.Bcl.Memory, Microsoft.Bcl.HashCode) | | **Not allowed**: the core takes no dependency beyond System.Text.Json (`project_decisions.md`, Architecture) | |

The .NET runtime libraries follow B for attributes: platform attributes are compiled in as internal classes on non-.NETCoreApp targets ([runtime `Directory.Build.targets`](https://github.com/dotnet/runtime/blob/main/src/libraries/Directory.Build.targets)), `Index`/`Range` likewise when not compatible with `netstandard2.1` (same file), and System.Text.Json compiles internal copies of `IsExternalInit`, `DynamicallyAccessedMembersAttribute`, `RequiresUnreferencedCodeAttribute`, `UnconditionalSuppressMessageAttribute` and `RequiresDynamicCodeAttribute` ([System.Text.Json.csproj](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System.Text.Json.csproj)).

### 2.2 APIs a DTCG reader and text-span writer will likely need

Availability from the Microsoft Learn "Applies to" monikers of each API page (a page listing `netstandard-2.1` but not `netstandard-2.0` means missing on `netstandard2.0`).

| API | First available | Missing on netstandard2.0? | Proposed handling |
|---|---|---|---|
| [`double.TryParse(ReadOnlySpan<char>, ...)`](https://learn.microsoft.com/en-us/dotnet/api/system.double.tryparse) span overloads | .NET Core 2.1, netstandard2.1 | yes | **D** (2.3); never parse via `string` with the current culture |
| [`double.TryFormat(Span<char>, ...)`](https://learn.microsoft.com/en-us/dotnet/api/system.double.tryformat) | .NET Core 2.1, netstandard2.1 | yes | **D** (2.3) |
| [`double.IsFinite`](https://learn.microsoft.com/en-us/dotnet/api/system.double.isfinite) | .NET Core 2.1, netstandard2.1 | yes | C (bit test, as the runtime does) |
| [`BitConverter.SingleToInt32Bits`](https://learn.microsoft.com/en-us/dotnet/api/system.bitconverter.singletoint32bits) | .NET Core 2.0, netstandard2.1 | yes | C (only needed by tests and the float formatter) |
| [`string.Create`](https://learn.microsoft.com/en-us/dotnet/api/system.string.create) | .NET Core 2.1, netstandard2.1 | yes | A (`#if NET` fast path, `StringBuilder`/`char[]` fallback); output is identical by construction |
| [`HashCode`](https://learn.microsoft.com/en-us/dotnet/api/system.hashcode) | .NET Core 2.1, netstandard2.1 | yes | B, a minimal internal `HashCode.Combine`. Values need not match the BCL (the BCL's are randomized per process), and nothing may depend on hash values or hash ordering |
| [`string.GetHashCode(StringComparison)`](https://learn.microsoft.com/en-us/dotnet/api/system.string.gethashcode#system-string-gethashcode(system-stringcomparison)) (and `StringComparer.FromComparison`) | .NET Core 2.0, netstandard2.1 (the `netstandard-2.0` moniker on that page covers only the parameterless overload) | yes | No polyfill: call `StringComparer.Ordinal.GetHashCode(s)` (in netstandard2.0) and pass `StringComparer.Ordinal` to every dictionary and set keyed by token paths or member names |
| [`Enum.GetValues(Type)`](https://learn.microsoft.com/en-us/dotnet/api/system.enum.getvalues), `Enum.ToString()`, `Enum.Parse` | netstandard2.0 has them; the generic `GetValues<TEnum>()` is .NET 5+ | present, but AOT-hostile | `Enum.GetValues(Type)` carries `[RequiresDynamicCode]` (IL3050 under Native AOT) ([Enum.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/Enum.cs)). `Enum.ToString()` is not annotated in current runtime source (same file), so the reported IL3050 for it is **UNVERIFIED**; it still reads enum names through reflection metadata. Either way: **switch-based helpers** (`TokenTypeNames.ToJsonName(TokenType)`, `TryParse(string, out TokenType)`, a static array of values) on every target, which also keeps DTCG spellings (`"fontFamily"`) independent of C# member names |
| Nullable attributes ([`NotNullWhenAttribute`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.codeanalysis.notnullwhenattribute) and friends) | .NET Core 3.0, netstandard2.1; [`MemberNotNull`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.codeanalysis.membernotnullattribute) .NET 5 | yes | B |
| [`IsExternalInit`](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.isexternalinit) (records, `init`) | .NET 5 | yes | B |
| [`RequiredMemberAttribute`](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.requiredmemberattribute), `CompilerFeatureRequiredAttribute`, `SetsRequiredMembersAttribute` (`required`) | .NET 7 | yes | B, only if `required` is used in the public API |
| [`CallerArgumentExpressionAttribute`](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.callerargumentexpressionattribute) | .NET Core 3.0 | yes | B (needed by a `ThrowIfNull` polyfill) |
| [`ArgumentNullException.ThrowIfNull`](https://learn.microsoft.com/en-us/dotnet/api/system.argumentnullexception.throwifnull) | .NET 6 | yes | C |
| [`CollectionsMarshal`](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal) | .NET 5 | yes | A (performance only) or avoid |
| [`Index`](https://learn.microsoft.com/en-us/dotnet/api/system.index) / `Range` | .NET Core 3.0, netstandard2.1 (netstandard2.0 only through the Microsoft.Bcl.Memory package) | yes | B if ranges are wanted; slicing arrays with ranges also needs `RuntimeHelpers.GetSubArray`, so prefer `Span.Slice` |
| [`Dictionary.TryAdd`](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.dictionary-2.tryadd) | .NET Core 2.0, netstandard2.1 | yes | C |
| [`CollectionExtensions.GetValueOrDefault`](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.collectionextensions.getvalueordefault) | .NET Core 2.0, netstandard2.1 | yes | C |
| [`Math.Clamp`](https://learn.microsoft.com/en-us/dotnet/api/system.math.clamp) | .NET Core 2.0, netstandard2.1 | yes | C |
| [`UnsupportedOSPlatformAttribute`](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.versioning.unsupportedosplatformattribute) / `SupportedOSPlatform` | .NET 5 | yes | B (as the runtime does) |
| [`UnconditionalSuppressMessageAttribute`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.codeanalysis.unconditionalsuppressmessageattribute) and the trimming attributes | .NET 5 | yes | B, only if needed; the core should need none, since it uses no reflection |
| [`System.Text.Unicode.Utf8`](https://learn.microsoft.com/en-us/dotnet/api/system.text.unicode.utf8), [`Rune`](https://learn.microsoft.com/en-us/dotnet/api/system.text.rune) | .NET Core 3.0 | yes | **D**: the spike found the reader does not validate UTF-8 inside strings, names and comments, so the library validates it itself ([utf8jsonreader-spike.md](utf8jsonreader-spike.md)); one in-repo validator on every target gives identical error positions |
| Span overloads of `Encoding.GetString` (notably `GetString(ReadOnlySpan<byte>)`, which turns a token's UTF-8 span into a `string`) and `GetBytes`, `Stream.Read(Span<byte>)`, `StringBuilder.Append(ReadOnlySpan<char>)` | netstandard2.1 (the API pages list the `netstandard-2.0` array overloads only: [Encoding.GetString](https://learn.microsoft.com/en-us/dotnet/api/system.text.encoding.getstring), [Stream.Read](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.read)) | yes | C over the array overloads (rent from `ArrayPool<byte>`, which System.Buffers provides); a `Stream` polyfill must loop, because `Read` may return fewer bytes than asked |
| `MemoryExtensions`, `Utf8Parser`/`Utf8Formatter` | .NET Core 2.1, netstandard2.1; on netstandard2.0 from the System.Memory package ([MemoryExtensions](https://learn.microsoft.com/en-us/dotnet/api/system.memoryextensions), [System.Memory source](https://github.com/dotnet/maintenance-packages/tree/main/src/System.Memory/src/System)) | available through the package | Use `MemoryExtensions`; do **not** use `Utf8Parser`/`Utf8Formatter` for floating point (2.3) |
| [`Utf8JsonWriter.WriteRawValue`](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.utf8jsonwriter.writerawvalue) | System.Text.Json 6.0, `netstandard-2.0-pp` | available through the package | Use it to emit numbers AmberIndex formatted itself |

Language features that need runtime support (default interface methods, static abstract interface members) are rejected by the compiler on `netstandard2.0`, so they cannot slip in (**UNVERIFIED** as a documented guarantee; it follows from the compiler checking `RuntimeFeature` members).

Nullable warnings: the `netstandard2.0` reference assemblies carry no nullable annotations, so the same code can raise nullable warnings on `netstandard2.0` only; the runtime's own System.Text.Json build suppresses `nullable` warnings on non-.NETCoreApp targets ([System.Text.Json.csproj, line `NoWarn ... nullable`](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System.Text.Json.csproj)). With warnings as errors, AmberIndex needs the same choice: treat `net10.0` as the nullable authority and add `nullable` to `NoWarn` on `netstandard2.0`.

### 2.3 Floating point: where the targets really differ (matters for reader and writer)

1. **Formatting.** On .NET Core 3.0+, `ToString()`, `ToString("G")` and `ToString("R")` return the shortest round-trippable string; before that, `ToString()` gave 15 significant digits (`Math.PI` was `3.14159265358979`, 7 ULP off when parsed back) ([.NET blog, floating-point parsing and formatting improvements in .NET Core 3.0](https://devblogs.microsoft.com/dotnet/floating-point-parsing-and-formatting-improvements-in-net-core-3-0/)). `(-0.0).ToString()` is `0` on the old formatter and `-0` on .NET Core 3.0+ ([breaking changes, .NET Core 3.0 core libraries](https://learn.microsoft.com/en-us/dotnet/core/compatibility/corefx)). .NET Framework's `"R"` is the old implementation and does not always round-trip ([standard numeric format strings, round-trip specifier](https://learn.microsoft.com/en-us/dotnet/standard/base-types/standard-numeric-format-strings#round-trip-format-specifier-r)). Unity's Mono/IL2CPP class library formatter is **UNVERIFIED** (Mono shares some .NET Core number code per the blog above, but which version Unity's fork carries is unknown).
2. **System.Text.Json's writer is target-specific.** `Utf8JsonWriter.WriteNumberValue(double)` uses `Utf8Formatter.TryFormat` under `#if NET` and `value.ToString("G17", CultureInfo.InvariantCulture)` otherwise, so `0.1` is written `0.1` on `net8.0`/`net10.0` and `0.10000000000000001` on `netstandard2.0` ([Utf8JsonWriter.WriteValues.Double.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System/Text/Json/Writer/Utf8JsonWriter.WriteValues.Double.cs), [JsonConstants.cs `DoubleFormatString = "G17"`](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/Common/JsonConstants.cs)). The `0.1` example is my reading of what `G17` does with that value, consistent with the blog's description of `G17`.
3. **Parsing.** .NET Core 3.0 made `double.Parse` IEEE-compliant; before, "the parsed value doesn't equal the original value" for some inputs (`-3.123456789123456789` failed to round-trip) and "for differences in parsing, there's no mechanism to fall back" ([breaking changes](https://learn.microsoft.com/en-us/dotnet/core/compatibility/corefx), [.NET blog](https://devblogs.microsoft.com/dotnet/floating-point-parsing-and-formatting-improvements-in-net-core-3-0/)). Out-of-range input now returns infinity instead of failing (same breaking-changes page).
4. **System.Text.Json's reader is target-specific too.** `Utf8JsonReader.TryGetDouble` calls `Utf8Parser.TryParse` ([Utf8JsonReader.TryGet.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System/Text/Json/Reader/Utf8JsonReader.TryGet.cs)). On .NET Core that is CoreLib's `Number.NumberToFloat<double>` ([CoreLib Utf8Parser.Float.cs](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/Buffers/Text/Utf8Parser/Utf8Parser.Float.cs)); on `netstandard2.0`/`net462` it is the System.Memory package's `NumberBufferToDouble`, which keeps at most 18 digits (two 9-digit chunks) and scales with 64-bit power-of-ten approximations, the pre-3.0 algorithm ([System.Memory Number.FormatAndParse.cs](https://github.com/dotnet/maintenance-packages/blob/main/src/System.Memory/src/System/Number/Number.FormatAndParse.cs), [Utf8Parser.Float.cs](https://github.com/dotnet/maintenance-packages/blob/main/src/System.Memory/src/System/Buffers/Text/Utf8Parser/Utf8Parser.Float.cs)). That it misrounds specific inputs is my inference from the algorithm, **UNVERIFIED** until the golden corpus in 4.3 runs on `net48`. On Unity 2021.2+, `Utf8Parser` comes from Unity's own class library (1.5), whose implementation is **UNVERIFIED**.
5. **Edge cases reported by the object-model platform review** (a parallel Phase 01 session): on .NET Framework and Mono, `double.Parse("-0")` returns +0, `double.Parse("1e400")` throws, and long mantissas are not guaranteed to round correctly. The throw on overflow is documented (before .NET Core 3.0 the parse methods threw `OverflowException` for out-of-range strings; since 3.0 they return infinity) ([breaking changes](https://learn.microsoft.com/en-us/dotnet/core/compatibility/corefx)); the long-mantissa point matches item 3; the `-0` to +0 behavior is **UNVERIFIED** here and becomes a row in the golden table (4.2), which will prove it on the `net48` host.
6. **Culture.** `double.Parse(string)` and `ToString()` without a provider use the current culture on every target; C# string interpolation does too. Analyzer [CA1305](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1305) flags calls without an `IFormatProvider`.

Consequence: the writer rule "never re-format number text the writer only needs to copy" already protects unedited numbers. The two places where a number is converted are (a) resolving the lexeme to the `double` a handle returns and (b) formatting a new value the consumer sets. Both must be AmberIndex code, not `Utf8JsonReader.GetDouble` or `Utf8JsonWriter.WriteNumberValue(double)`.

### 2.4 Recommendation

1. **Compiler-required attributes and types: option B**, one folder `src/AmberIndex/Polyfills/`, each file wrapped in `#if !NET`, types `internal`, in their real namespaces. Covers the nullable attributes, `IsExternalInit`, `CallerArgumentExpressionAttribute`, `UnsupportedOSPlatformAttribute`/`SupportedOSPlatformAttribute`, and `Index`/`Range` only if used.
2. **Missing members with trivially identical behavior: option C** (C# 14 `extension` blocks under `#if !NET`), so call sites are the same on every target and no `#if` appears in feature code: `ArgumentNullException.ThrowIfNull`, `Math.Clamp`, `Dictionary.TryAdd`, `GetValueOrDefault`, `double.IsFinite`, the span overloads of `Encoding`/`Stream`/`StringBuilder`.
3. **`#if NET` at a call site (option A) only for pure performance paths** (`string.Create`, `CollectionsMarshal`), each covered by a test that runs on all three hosts.
4. **Behavior that differs between BCLs: option D, one internal number parser and formatter used on every target** (which is what the object model specifies), plus one UTF-8 validator. Identical by construction; the `net8.0`/`net10.0` tests use the BCL only as the *oracle* in differential tests, never as a code path. The textual layout of formatted numbers (exponent form, `-0`) is a Phase 03 writer decision for the owner.

   **Port .NET's MIT number code, or write a small purpose-built one?** The runtime's code may be copied under its MIT licence with the copyright notice kept ([dotnet/runtime LICENSE.TXT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)), but it is large and no longer compiles on `netstandard2.0` as is. Line counts and modern-API use measured from `main` on 2026-11-29 ([CoreLib `src/System`](https://github.com/dotnet/runtime/tree/main/src/libraries/System.Private.CoreLib/src/System), [Common `src/System`](https://github.com/dotnet/runtime/tree/main/src/libraries/Common/src/System)):

   | File | Lines | Needed for | Blocks a straight copy to netstandard2.0 |
   |---|---|---|---|
   | `Number.NumberToFloatingPointBits.cs` | 1,401 | parsing (Eisel-Lemire fast path, big-number fallback) | generic math (`where TFloat : unmanaged, IBinaryFloatParseAndFormatInfo<TFloat>`, static abstract interface members, which need runtime support netstandard2.0 lacks), `Math.BigMul(ulong, ulong)`, `BitOperations` |
   | `Number.BigInteger.cs` | 1,367 | parsing and Dragon4 | `UInt128` (.NET 7), `[InlineArray]` (.NET 8), `Unsafe.SkipInit`, `MemoryMarshal`, `BitOperations` |
   | `Number.Grisu3.cs` + `Number.DiyFp.cs` | 1,022 + 135 | shortest formatting, fast path | generic float info |
   | `Number.Dragon4.cs` | 566 | shortest formatting, exact fallback | `BitOperations.Log2`, `Unsafe.AreSame` |
   | `Number.Parsing.cs` (part) + `Number.Parsing.Common.cs` + `Number.NumberBuffer.cs` | about 300 of 1,735, plus about 600 and 150 | lexeme to digit buffer | spans, generic char type |
   | `Number.Formatting.cs` + `Number.Formatting.Common.cs` (part) | about 400 of 2,797 and 1,700 | `R`/shortest layout | generic char type, `ValueListBuilder` |

   A double-only port is therefore about **4,000 to 5,000 lines** to de-genericize and re-plumb (polyfills for `UInt128`, `BigMul`, `LeadingZeroCount`, the inline array), roughly one to two weeks plus a heavy review, and every later runtime fix must be re-ported by hand. A **purpose-built implementation** over `System.Numerics.BigInteger` (part of netstandard2.0: [BigInteger API page](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.biginteger)) is far smaller:

   - *Parser* (about 250 to 350 lines): a strict JSON-number lexer over the UTF-8 span (the reader has already validated the grammar), Clinger's exact fast path (up to 15 significant digits and a power-of-ten exponent up to 22, where one IEEE multiply or divide is exact), and an exact `BigInteger` fallback that compares the decimal value against the halfway point between neighbouring doubles (round half to even). Sign kept, so `-0` gives -0.0; overflow reported as a `TokenError`, never infinity and never an exception; subnormals handled.
   - *Formatter* (about 250 to 350 lines): shortest round-trip digits by an exact `BigInteger` free-format algorithm (Steele and White / Dragon4 without Grisu), choosing the closest of equally short candidates, then the layout Phase 03 picks.
   - Speed: the fast path covers ordinary token values (`16`, `0.5`, `1.25`); the `BigInteger` path runs only for long mantissas or extreme exponents, and formatting runs only on edits. If Phase 14 benchmarks show load cost, an Eisel-Lemire fast path (about 300 lines plus a generated table of 128-bit powers of five) can be added later behind the same tests.
   - Proof: the golden tables in 4.2 on all three hosts, and seeded differential tests against `double.Parse` and `ToString("R")` on `net8.0`/`net10.0` over millions of random bit patterns and random decimal strings, including the hard cases in 4.2.

   **Recommendation: purpose-built, about 500 to 700 lines plus tests, used on every target**, rather than a port. Porting buys speed AmberIndex does not need at the cost of about seven times the code to own. Line estimates for the purpose-built code are my own and **UNVERIFIED** until written.

   - *UTF-8 validation:* one in-repo validator on every target (about 60 to 100 lines, **UNVERIFIED** estimate).
5. **Ban the dangerous members mechanically** in the T01.7.3 banned-API list: `Utf8JsonReader.GetDouble`/`TryGetDouble`/`GetSingle`/`TryGetSingle`, `Utf8JsonWriter.WriteNumberValue(double)`/`(float)`, `JsonElement.GetDouble`/`GetSingle`, `Environment.NewLine`, `TextWriter.WriteLine`, `StringBuilder.AppendLine`, `TextReader.ReadLine`, `Enum.GetValues(Type)`, `double.Parse`/`TryParse` and `double.ToString` (inside the core, outside the number module); and make CA1305, CA1307, CA1309 and CA1310 errors.
6. **`LangVersion`**: set it explicitly (for example `14`) for library code on every target, which `project_decisions.md` already requires.

---

## 3. T01.7.4: Unity constraints for netstandard2.0 consumers

### 3.1 Scripting backends and AOT

- IL2CPP compiles ahead of time and "doesn't support dynamic code generation"; Mono's JIT does ([Unity 6 manual, API compatibility levels, third-party libraries](https://docs.unity3d.com/Manual/dotnet-profile-support.html)). "An AOT platform can't implement any of the methods in the System.Reflection.Emit namespace" ([Unity 6 manual, scripting restrictions](https://docs.unity3d.com/Manual/scripting-restrictions.html)).
- Reflection works on AOT platforms, but "if the compiler can't infer that the code is used via reflection, the code might not exist at runtime" (same page). Serialization through reflection is called out as a problem area (same page).
- Compiled expressions (`System.Linq.Expressions` `Compile()`) need runtime code generation; on AOT they fall back to an interpreter or fail. **UNVERIFIED** for Unity specifically; the project rule bans them anyway.
- **Generics.** IL2CPP shares code for reference-type instantiations; value-type instantiations need code generated at build time. Unity 6 documents a slower fully shared fallback for instantiations found only at runtime (`MakeGenericType`, some generic virtual calls, deeply nested generic value types), with `where T : class`/`struct` constraints or a `UsedOnlyForAOTCodeGeneration` method as remedies ([Unity 6 manual, scripting restrictions](https://docs.unity3d.com/Manual/scripting-restrictions.html)). **Unity 2021.3 documents the stricter behavior**: a generic virtual method called through an interface with a value-type argument throws `ExecutionEngineException: Attempting to call method ... for which no ahead of time (AOT) code was generated` ([Unity 2021.3 manual, scripting restrictions](https://docs.unity3d.com/2021.3/Documentation/Manual/ScriptingRestrictions.html)). AmberIndex rule: no generic virtual or generic interface methods instantiated over value types reachable from public API (for example a `TokenHandle<T>` must not dispatch through a generic virtual `Get<T>()` with `T = float`); prefer concrete non-generic accessors (`GetSingle`, `GetDouble`, `GetInt32`), which the API already uses.
- Exception filters run in a different order on IL2CPP; keep filters free of side effects ([Unity 6 manual, scripting restrictions](https://docs.unity3d.com/Manual/scripting-restrictions.html)).
- Threads: "Managed threads aren't supported on the Web platform" and `System.Timers.Timer` depends on threads (same page). AmberIndex must not start threads or timers in the core; events fire on the thread that calls `ApplyPendingChanges()` or `Reload(...)` (already the design).

### 3.2 Managed code stripping

- The Unity linker statically removes unreachable code from project, package, plug-in and .NET assemblies ([Unity 6 manual, managed code stripping](https://docs.unity3d.com/Manual/managed-code-stripping.html)). Levels: *Disabled* (Mono only, Mono default), *Minimal* (only UnityEngine and .NET class libraries; **the IL2CPP default**), *Low* (marked for deprecation), *Medium*, *High* ([configure managed code stripping](https://docs.unity3d.com/Manual/managed-code-stripping-configure.html)).
- Preservation: `[Preserve]` (any assembly, any namespace, including a self-defined `PreserveAttribute`), a `link.xml` under `Assets`, dependency attributes such as `RequiredMemberAttribute`, and `[AlwaysLinkAssembly]` ([preserving code using annotations](https://docs.unity3d.com/Manual/managed-code-stripping-preserving.html)).
- Whether the Unity linker honors .NET's `DynamicallyAccessedMembersAttribute` is **UNVERIFIED** (not mentioned on the preservation page). AmberIndex should not need either mechanism: with no reflection, everything it uses is statically reachable, so it must work at *High* stripping with no `link.xml`. The F16.5 smoke check should build at High to prove that.

### 3.3 Language version for generator output

- Unity 2021.3, 2022.3 and Unity 6 all compile with Roslyn at **C# 9.0**, and list as unsupported: suppress-localsinit, covariant return types, module initializers, extensible calling conventions for unmanaged function pointers, and **init-only setters** ([Unity 2021.3 C# compiler](https://docs.unity3d.com/2021.3/Documentation/Manual/CSharpCompiler.html), [Unity 2022.3 C# compiler](https://docs.unity3d.com/2022.3/Documentation/Manual/CSharpCompiler.html), [Unity 6.x C# compiler reference](https://docs.unity3d.com/Manual/csharp-compiler.html)). Records need `IsExternalInit`, which "is only available in .NET 5 and later (which Unity doesn't support)"; users can declare it themselves; records should not be used in Unity-serialized types (same pages).
- So generated code (Phase 09) must avoid: `init` accessors, records, file-scoped namespaces and global usings (C# 10), `required` and raw string literals (C# 11), primary constructors on classes and collection expressions (C# 12), module initializers. `#nullable enable` (C# 8) is fine.
- **Roslyn version for the generator assembly:** Unity 2021.3 and 2022.3 require generators built against **Microsoft.CodeAnalysis 3.8** ([Unity 2021.3 analyzers](https://docs.unity3d.com/2021.3/Documentation/Manual/roslyn-analyzers.html), [Unity 2022.3 analyzers](https://docs.unity3d.com/2022.3/Documentation/Manual/roslyn-analyzers.html)); Unity 6 requires **Microsoft.CodeAnalysis.CSharp 4.3** ([Unity 6 create a source generator](https://docs.unity3d.com/6000.0/Documentation/Manual/create-source-generator.html)). UnityNuGet ships analyzers for Roslyn 3.8 with `!UNITY_6000_0_OR_NEWER` and 4.3 with `UNITY_6000_0_OR_NEWER` ([UnityNuGet `appsettings.json`](https://github.com/bdovaz/UnityNuGet/blob/master/src/UnityNuGet.Server/appsettings.json)). Incremental generators (`IIncrementalGenerator`) need Roslyn 4.0 or later ([Roslyn incremental generators design doc](https://github.com/dotnet/roslyn/blob/main/docs/features/incremental-generators.md)), so Unity 2021.3/2022.3 support means an `ISourceGenerator` build against 3.8, or two generator builds. That is a Phase 09 decision for the owner.
- A generator must not reference System.Text.Json, since Unity 2021.3/2022.3 accept only "version 6.0.0-preview" of it in that context ([Unity 2022.3 analyzers](https://docs.unity3d.com/2022.3/Documentation/Manual/roslyn-analyzers.html)).

### 3.4 API compatibility level

- Default since 2021.2: *.NET Standard 2.1*; alternative *.NET Framework* (4.8 plus .NET Standard 2.1 APIs); Unity recommends .NET Standard for new projects ([Unity 6 manual, API compatibility levels](https://docs.unity3d.com/Manual/dotnet-profile-support.html)). A `netstandard2.0` plug-in (AmberIndex's asset) is supported on both (same page).
- AmberIndex should not ship a `netstandard2.1` asset: it would only change which System.Memory a Unity consumer binds to, which Unity already handles (1.5), and the target list is decided.

### 3.5 FileSystemWatcher

- Unity reports `FileSystemWatcher` not implemented on some profiles and `PlatformNotSupportedException` from `EnableRaisingEvents` (fixed in 2021.2/2022.1 per the tracker titles) ([Unity issue, FileSystemWatcher not implemented on .NET 4.x with .NET Standard 2.0](https://issuetracker.unity3d.com/issues/filesystemwatcher-not-implemented-on-net-4-dot-x-with-net-standard-2-dot-0-only), [Unity issue, PlatformNotSupportedException from EnableRaisingEvents](https://issuetracker.unity3d.com/issues/platformnotsupportedexception-gets-thrown-when-changing-io-dot-filesystemwatcher-dot-enableraisingevents-value); titles only, bodies not machine-readable). .NET marks `FileSystemWatcher` unsupported on iOS/tvOS ([dotnet/runtime commit 4809039](https://github.com/dotnet/runtime/commit/48090398ac359a8862a87682b3265cb3e2f80a9d), read through a search summary). Android and WebGL behavior in Unity players is **UNVERIFIED**. This supports the existing decision that nothing in the core depends on `TokenFileWatcher` and `Reload(layerIndex, stream)` is the portable path.

### 3.6 Constraint list to record (proposed wording for `project_decisions.md` and the `platform-compat` agent)

1. No `Reflection.Emit`, no compiled expressions, no `Activator.CreateInstance`/`MakeGenericType` on runtime types, no reflection over strippable members; the core must run at *High* managed stripping with no `link.xml` (banned-API list in T01.7.3).
2. No generic virtual or generic interface methods instantiated over value types in public API paths (Unity 2021.3 IL2CPP throws `ExecutionEngineException`).
3. No threads or timers in the core; events on the caller's thread.
4. No `FileSystemWatcher` outside `TokenFileWatcher`.
5. Unity 2021.2+ consumers ship System.Text.Json, System.Text.Encodings.Web, System.IO.Pipelines, Microsoft.Bcl.AsyncInterfaces (`netstandard2.1` build) and exactly one System.Runtime.CompilerServices.Unsafe; never System.Memory, System.Buffers, System.Numerics.Vectors or System.Threading.Tasks.Extensions.
6. Generator output compiles at C# 9 without init-only setters, records or module initializers; the generator targets Roslyn 3.8 (Unity 2021.3/2022.3) and/or 4.3 (Unity 6) and does not reference System.Text.Json.
7. Library code uses a modern `LangVersion`; the language limit applies only to generator output.

---

## 4. Target-specific test needs

The product promise (load, use, save, byte-identical output) and every number result must be identical on `net8.0`, `net10.0` and `net48`. Tests cannot compare targets inside one process, so the rule is: **every target asserts against the same committed expected data** (golden files and tables), never against values computed at test time by the BCL of the target under test. A divergence then fails on the target that diverges.

### 4.1 The net48 host and the System.Text.Json asset

- **Problem:** on `net48`, NuGet resolves System.Text.Json's `lib/net462` build (and the `net462` builds of its dependencies, plus System.ValueTuple), not the `lib/netstandard2.0` build Unity loads ([utf8jsonreader-spike.md](utf8jsonreader-spike.md); `.NETFramework4.6.2` group in the [11.0.0 nuspec](https://api.nuget.org/v3-flatcontainer/system.text.json/11.0.0/system.text.json.nuspec)). The two are different binaries (1.4). The spike found identical reader results on both, so the risk is low, but the host exists to exercise what Unity runs.
- **Recommendation: force the `netstandard2.0` asset on the `net48` test target only**, for System.Text.Json and the three `11.0.0`/`10.0.x`-versioned packages Unity also gets from the package (Encodings.Web, IO.Pipelines, Bcl.AsyncInterfaces); forcing System.Memory, Buffers, Unsafe, Threading.Tasks.Extensions and Numerics.Vectors is optional, since Unity 2021.2+ replaces most of those with its own class library, which no Windows host can reproduce. Sketch for `tests/AmberIndex.Tests/AmberIndex.Tests.csproj` (versions come from `Directory.Packages.props`):

  ```xml
  <ItemGroup Condition="'$(TargetFramework)' == 'net48'">
    <PackageReference Include="System.Text.Json" ExcludeAssets="compile;runtime" GeneratePathProperty="true" />
    <Reference Include="System.Text.Json">
      <HintPath>$(PkgSystem_Text_Json)\lib\netstandard2.0\System.Text.Json.dll</HintPath>
    </Reference>
    <!-- repeat for System.Text.Encodings.Web, System.IO.Pipelines, Microsoft.Bcl.AsyncInterfaces -->
  </ItemGroup>
  ```

  `GeneratePathProperty` and `ExcludeAssets` are standard NuGet `PackageReference` metadata ([NuGet docs, PackageReference in project files](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files)). That a direct `PackageReference` with `ExcludeAssets` overrides the assets of the same package arriving transitively through the core's `ProjectReference`, and that the SDK still adds the `netstandard.dll` facade for a hand-added `Reference`, are **UNVERIFIED**; the scaffold must confirm both, and the guard test below catches a silent failure.
- **Guard test (net48 only):** assert that `typeof(Utf8JsonReader).Assembly` and `typeof(TokenDocument).Assembly` both carry `TargetFrameworkAttribute.FrameworkName == ".NETStandard,Version=v2.0"`. Without it, a later package or SDK change could put the host back on `net462` with every test still green.

### 4.2 Behaviors that can differ, and the regression test for each

| Area | Why it can differ | Regression tests (all run on net8.0, net10.0 and net48 against committed expectations) |
|---|---|---|
| Number lexeme to `double` | Pre-3.0 parsing on .NET Framework and in System.Memory's `Utf8Parser`; Unity's class library unknown (2.3) | Golden table `numbers-parse`: lexeme and expected IEEE bits in hex. Include `0.1`, `0.3`, `1e23`, `9007199254740993`, `2.2250738585072011e-308`, `2.2250738585072012e-308`, `4.9e-324`, `5e-324`, `2.4703282292062327e-324`, `1.7976931348623157e308`, `1.7976931348623159e308` (overflow: expected `TokenError`, per the design's rules), `-3.123456789123456789` (Microsoft's own failing example), `-0`, `1E400`, 20+ digit mantissas, long zero runs, `1.50`, `1e3`, `1E-7`. Plus a seeded differential test on `net8.0`/`net10.0` comparing the in-repo converter with `double.Parse` over a few million random bit patterns formatted with `"R"` (pure, deterministic, no timers). |
| `double` to text (edits) | `ToString()` 15 digits and buggy `"R"` on .NET Framework; `G17` in `Utf8JsonWriter` on non-.NET; `-0` (2.3) | Golden table `numbers-format`: IEEE bits and expected output text, including `0.1`, `1/3`, `Math.PI`, `-0.0`, `5e-324`, `double.MaxValue`, `1e15`, `1e16`, `1e-5`, `1e-7`, `123456789012345680`. A seeded differential test on `net10.0` comparing the formatter's digits with `"R"`. An edit fixture pair (set a value, save, compare bytes) per row. |
| `GetSingle` / `GetInt32` | Float conversion from a correctly rounded `double` is IEEE on every runtime, but a direct `float.Parse` would differ and double rounding is a semantic choice (T01.3.2) | Table of lexeme, expected `float` bits, expected `GetInt32` result or exception, identical on all hosts. |
| Culture | Implicit current culture in `Parse`, `ToString`, interpolation, `string.Format`, `ToUpper`/`ToLower`, `StartsWith(string)` | Run the round-trip and number tests under `de-DE`, `fr-FR`, `tr-TR`, `ar-SA` and `fa-IR` (a theory, plus an assembly-level `BeforeAfterTestAttribute` that sets a non-invariant culture for the whole suite). Error message text containing numbers asserted under `de-DE`. Note: with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, creating `de-DE` throws on .NET 8+ ([globalization invariant mode](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/globalization)), so the culture tests must not run in invariant mode. |
| String comparison and ordering | NLS on .NET Framework, ICU on .NET 5+ (Windows 10 1903+ and Linux) ([.NET globalization and ICU](https://learn.microsoft.com/en-us/dotnet/core/extensions/globalization-icu)) | Key lookup and any sorted output (error list, path listings) tested with keys that sort differently under culture rules (`"a-b"`/`"ab"`, `"Æ"`, Turkish `I`); expected order is ordinal. |
| Hash ordering | `string.GetHashCode` is randomized per process on .NET Core and stable on .NET Framework ([String.GetHashCode remarks](https://learn.microsoft.com/en-us/dotnet/api/system.string.gethashcode)) | Error-list order and any enumeration of a set asserted against a fixed expected order on all hosts. |
| Line endings | `Environment.NewLine`, `TextWriter.WriteLine`, `StringBuilder.AppendLine` differ by OS; `core.autocrlf` can rewrite fixtures | Fixture corpus with LF, CRLF, CR and mixed files; an insertion edit next to each style asserting the neighbours' line ending is copied; CI on Windows, Linux and macOS; `git ls-files --eol` check that fixtures are `-text`. |
| UTF-8 BOM | The reader rejects a BOM (spike); `StreamReader` strips it by default; `Encoding.UTF8.GetString` keeps it as U+FEFF | Round-trip of a BOM file from a `Stream` and from a `string` (leading U+FEFF), saved to a `Stream` and to a `string`; error positions in a BOM file offset by 3 bytes; identical on all hosts. |
| Invalid UTF-8 and lone surrogates | Decoder replacement rules changed in .NET Core 3.0 ("Replacing ill-formed UTF-8 byte sequences follows Unicode guidelines", [breaking changes](https://learn.microsoft.com/en-us/dotnet/core/compatibility/corefx)) | Malformed sequences inside strings, names and comments produce the same `TokenError` kind and byte position on all hosts; a `string` input with a lone surrogate gives the same result. |
| Span and stream polyfills | Polyfilled `Stream` reads may assume full reads; `ArrayPool` buffers may contain stale data | Load through a test `Stream` that returns 1 byte per `Read`, one that returns random chunk sizes (seeded), and a non-seekable one; result byte-identical to loading from a `string`. |
| `#if NET` fast paths | The `netstandard2.0` branch only runs on the `net48` host | Every method with an `#if NET` branch has a test that runs on all three targets and asserts committed expected output (the review rule in `project_rules.md` should name this). |
| System.Text.Json build | `net462` versus `netstandard2.0` asset (4.1) | The guard test in 4.1. |

### 4.3 Test mechanics

- **Golden data as embedded resources** (for example `tests/AmberIndex.Tests/Fixtures/numbers-parse.txt`, `numbers-format.txt`, plain text, `-text` in `.gitattributes`), generated once on `net10.0` with the BCL as oracle, reviewed, and committed. Tests read them from the assembly, not from disk, which keeps unit tests pure.
- **Differential tests** (in-repo converter or formatter against the BCL) run only on `net8.0`/`net10.0`, where the BCL is the IEEE-correct oracle; they are seeded and finish quickly so they stay in the normal `dotnet test` run.
- **Every fixed divergence gets a row** in the golden table or a fixture pair, so the regression test runs on all three hosts from then on (TDD: the row goes in first and must fail on the host that diverged).
- **The same corpus feeds the F16.5 Unity smoke check**: package the golden tables and round-trip fixtures so the manual Unity check runs them under Mono and IL2CPP (2021.3 or 2022.3, and Unity 6) at *High* stripping, since Unity's class library (`Utf8Parser`, number formatting, culture data) is the one part no CI host reproduces.
- **CI:** `net48` runs on `windows-latest` only; `net8.0` and `net10.0` on all three OSes (already decided). The optional Mono run on Linux would exercise a Mono class library, closer to Unity's than .NET Framework's, which makes it more valuable than the plan currently says.

---

## 5. Recommendations and open questions for the owner

1. **Pin System.Text.Json 10.0.x** on `netstandard2.0` (LTS, supported to 2028-11-14, same as 11.x; same DLL set as 11.0.0; matches the in-box version on `net10.0`). Do not drop to 8.x: out of support since 2026-11-10, and it saves only one DLL. Owner decides between 10.0.x and 11.0.0.
2. **Polyfills:** internal attribute polyfills (B), C# 14 `extension` polyfills for missing members (C), `#if NET` only for performance-only paths (A), and **one in-repo implementation for number parsing, number formatting and UTF-8 validation on every target** (D), purpose-built over `System.Numerics.BigInteger` (about 500 to 700 lines) rather than a 4,000 to 5,000 line port of .NET's generic-math number code. Switch-based helpers instead of `Enum.ToString`/`Enum.GetValues`; `StringComparer.Ordinal` instead of `string.GetHashCode(StringComparison)`. No polyfill package.
3. **Never let System.Text.Json convert numbers**: ban `Utf8JsonReader.GetDouble`/`TryGetDouble`/`GetSingle`, `JsonElement.GetDouble`, `Utf8JsonWriter.WriteNumberValue(double)` in the core (T01.7.3).
4. **Force the `netstandard2.0` System.Text.Json asset on the `net48` test target**, with a guard test; this corrects T01.4.3, which assumed the host used "the real System.Text.Json package DLLs" Unity uses.
5. **Unity install guidance (Phase 15):** the 2021.2+ five-DLL list, never ship System.Memory and friends, keep exactly one Unsafe copy.
6. **Owner questions:** (a) number output layout for edited values (exponent form, `-0`), Phase 03; (b) Roslyn 3.8 `ISourceGenerator` for Unity 2021.3/2022.3 versus Roslyn 4.3 incremental for Unity 6 only, Phase 09; (c) `GetSingle` as `(float)GetDouble()` versus a direct correctly rounded float parse, T01.3.2; (d) whether .NET 8's end of life on 2026-11-10 changes anything about the `net8.0` target.
7. **New obligations to register** if adopted: the golden number tables and the forced-asset guard test become part of `dotnet test`; the F16.5 smoke check gains "run the golden corpus at High stripping and record the Unsafe and System.Text.Json assembly versions Unity loads".
