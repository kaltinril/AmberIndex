# Using AmberIndex in Unity

> The IL2CPP and stripping statements describe how AmberIndex is built; the manual Unity smoke check (`samples/Unity/README.md`, F16.5) exists but has not yet run, so it has not confirmed them. The package versions in the tables are those of the `System.Text.Json` version AmberIndex is built against.

This guide shows you how to add AmberIndex to a Unity project, load a DTCG token file from a `TextAsset`, read values, and reload tokens while the game runs, including on WebGL.

Unity does not use NuGet, so you copy AmberIndex's DLLs into the project by hand. Unity loads AmberIndex's `netstandard2.0` build. That build depends on the `System.Text.Json` package, which Unity does not include, so you also copy part of that package's dependency tree. Copy the parts Unity already provides and the project stops compiling. This guide shows which is which.

## Before you start

You need:

- **Unity 2021.2 or later** (Unity 2021 LTS, 2022 LTS or Unity 6). Older versions are covered under [Unity 2021.1 and older](#unity-20211-and-older).
- **A zip tool.** A `.nupkg` file is a zip archive.
- **A DTCG token file** (`.tokens.json`), or the small example in [Step 5](#step-5-add-a-token-file-and-load-it).

## Supported Unity versions

| Unity version | API compatibility level | Status |
|---|---|---|
| 2021.2 and later (2021 LTS, 2022 LTS, Unity 6) | **.NET Standard 2.1** (the default) or **.NET Framework** | Supported. Follow the steps below. |
| 2021.1 and older | .NET Standard 2.0 or .NET 4.x | Needs extra DLLs. Not part of the smoke check, so untested. |

AmberIndex is a `netstandard2.0` plug-in, and Unity supports `netstandard2.0` plug-ins under both API compatibility levels ([Unity manual: .NET profile support](https://docs.unity3d.com/Manual/dotnet-profile-support.html)). You do not need to change the API compatibility level.

The smoke check (F16.5) is a manual Unity build. It covers Unity 2021.3 or 2022.3 and Unity 6, on the Mono and IL2CPP scripting backends, at the **High** managed stripping level.

## Step 1: Check your Unity version and API compatibility level

1. Check your Unity version in the Unity Hub or under **Help > About Unity**.
2. Open **Edit > Project Settings > Player > Other Settings**.
3. Under **Configuration**, note the **Api Compatibility Level**. Either value works on 2021.2 and later. The DLL list depends only on your Unity version.

<!-- Screenshot: Player Settings > Other Settings > Configuration, with Api Compatibility Level highlighted. -->

## Step 2: Download the packages

Download each package below from nuget.org. Use the **Download package** link on its page to get the `.nupkg` file.

**Use the versions AmberIndex depends on.** To find them, open the AmberIndex package page on nuget.org and expand **Dependencies > .NETStandard 2.0**, which lists the `System.Text.Json` version. The other versions come from that `System.Text.Json` version's own dependencies. The tables on this page are for **System.Text.Json 10.0.16**, the version AmberIndex is built against. AmberIndex 0.4.0 and earlier name 10.0.15, which has two high-severity denial-of-service advisories (CVE-2026-128145 and CVE-2026-136570); copy the 10.0.16 DLLs from this table instead, the patched release of the same version line.

Each download is the full package: every target framework, documentation and analyzers. You copy only one DLL from each.

## Step 3: Copy the DLLs into your project

1. In your project, create a folder for the plug-ins, for example `Assets/Plugins/AmberIndex/`.
2. Open each `.nupkg` with your zip tool.
3. Copy **only** the DLL from the `lib` subfolder named in the table. Never copy anything from a package's `analyzers` folder. The `System.Text.Json` package carries a JSON source generator there, and it does not belong in a Unity project.
4. Keep Unity's default import settings for each DLL.

### Unity 2021.2 and later

| Package | Version (System.Text.Json 10.0.16) | Copy this file |
|---|---|---|
| AmberIndex | the release you want | `lib/netstandard2.0/AmberIndex.dll` |
| System.Text.Json | 10.0.16 | `lib/netstandard2.0/System.Text.Json.dll` |
| System.Text.Encodings.Web | 10.0.16 | `lib/netstandard2.0/System.Text.Encodings.Web.dll` |
| System.IO.Pipelines | 10.0.16 | `lib/netstandard2.0/System.IO.Pipelines.dll` |
| Microsoft.Bcl.AsyncInterfaces | 10.0.16 | `lib/netstandard2.1/Microsoft.Bcl.AsyncInterfaces.dll` (**the `netstandard2.1` build**) |
| System.Runtime.CompilerServices.Unsafe | 6.1.2 | `lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll` (**only if your project doesn't already have one**, see [Step 4](#step-4-keep-exactly-one-systemruntimecompilerservicesunsafe)) |

The five dependency DLLs add about 0.94 MiB with System.Text.Json 10.0.16, plus `AmberIndex.dll` itself.

Notes:

- **Microsoft.Bcl.AsyncInterfaces is required.** `System.Text.Json`'s writer needs it.
- **System.IO.Pipelines:** copy it. AmberIndex never calls it, but whether IL2CPP and the Unity linker accept the project without it is unverified; the smoke check (F16.5) will show.

### Do not copy these on Unity 2021.2 and later

`System.Text.Json` depends on four more packages that are already part of Unity's .NET Standard 2.1 profile:

- `System.Memory`
- `System.Buffers`
- `System.Numerics.Vectors`
- `System.Threading.Tasks.Extensions`

**A second copy breaks compilation.** Unity "added all APIs from System.Memory DLL to its .NET Standard 2.1 profile", and a project that still contains a NuGet `System.Memory.dll` "cannot compile with Unity 2021.2" ([OpenUPM: registry changes for Unity 2021.2](https://openupm.com/blog/registry-changes-to-conform-to-net-standard-2-1-shipped-with-unity-2021-2-1e9753d49826/)). If you get a "type exists in both" error, see [Troubleshooting](#a-type-exists-in-both-systemmemory-and-another-assembly).

`System.Runtime.CompilerServices.Unsafe` is the exception. Unity removed it from the profile, so you still need exactly one copy (same source).

### Unity 2021.1 and older

Older Unity versions use the .NET Standard 2.0 and .NET 4.x profiles, which lack those four assemblies. Copy everything from the 2021.2 table, with two changes:

- Take `Microsoft.Bcl.AsyncInterfaces` from `lib/netstandard2.0/` instead of `lib/netstandard2.1/`.
- Also copy these, each from `lib/netstandard2.0/`:

| Package | Version (System.Text.Json 10.0.16) |
|---|---|
| System.Memory | 4.6.3 |
| System.Buffers | 4.6.1 |
| System.Numerics.Vectors | 4.6.1 |
| System.Threading.Tasks.Extensions | 4.6.3 |

All nine dependency DLLs together add about 1.28 MiB. This setup is not part of the smoke check.

<!-- Screenshot: Project window showing Assets/Plugins/AmberIndex/ with AmberIndex.dll and the System.Text.Json dependency DLLs for Unity 2021.2+. -->

## Step 4: Keep exactly one System.Runtime.CompilerServices.Unsafe

Some Unity packages ship their own `System.Runtime.CompilerServices.Unsafe.dll`. Two copies in one project cause a **"Multiple precompiled assemblies with the same name"** compile error. If an older copy wins, you can instead get a `MissingMethodException` at run time.

Known sources of a second copy:

- **Unity Collections** (`com.unity.collections`) 2.x before **2.6.8**. Version 2.6.8 removed the DLL: "This avoids compile errors that could occur if those DLLs were included multiple times" ([Collections changelog](https://docs.unity3d.com/Packages/com.unity.collections@2.6/changelog/CHANGELOG.html)).
- Some other Unity and third-party packages. Community reports name the Pipeline and AI Assistant packages, and MessagePack.

**To check your project:**

1. In the Project window, search for `System.Runtime.CompilerServices.Unsafe` and set the search scope to **All**, so the search includes packages as well as `Assets`.
2. If you prefer a file browser, search the `Assets/` and `Library/PackageCache/` folders for `System.Runtime.CompilerServices.Unsafe.dll`.

**To resolve a clash:**

- **No other copy:** copy the one from the table in Step 3.
- **Another package ships a copy:**
  - If a newer version of that package removed it (for example Collections 2.6.8 or later), update the package and copy yours.
  - If you can't update the package, don't copy yours, and use the package's copy.
  - Whether AmberIndex works with an older `Unsafe` copy that another package brings is **not verified**. If you get a `MissingMethodException` with that setup, update or remove the package that ships the old copy.
- **Two copies in `Assets`:** delete one, keeping the newer.

## Step 5: Add a token file and load it

1. Create `Assets/Tokens/Base.tokens.json`. Unity imports any `.json` file as a `TextAsset`. Example content, using the official DTCG `number` type:

[!code-json[](examples/Base.tokens.json)]

2. Create a script `EnemyTuning.cs`:

   ```csharp
   using AmberIndex;
   using UnityEngine;

   public sealed class EnemyTuning : MonoBehaviour
   {
       [SerializeField] private TextAsset baseTokens;   // drag Base.tokens.json here

       private SingleTokenHandle speed;

       private void Awake()
       {
           var tokens = new TokenSet();
           tokens.AddLayer(TokenDocument.Load(baseTokens.text));

           // Content problems never throw; they are listed here.
           foreach (TokenError error in tokens.Errors)
           {
               Debug.LogWarning(error.ToString());
           }

           float jumpHeight = tokens.GetSingle("Enemy.JumpHeight");
           speed = tokens.Single("Enemy.Speed");      // cached handle for per-frame reads
           Debug.Log("Jump height: " + jumpHeight);
       }

       private void Update()
       {
           transform.Translate(Vector3.right * speed.Value * Time.deltaTime);
       }
   }
   ```

3. Add the component to a GameObject, drag `Base.tokens.json` onto the **Base Tokens** field, and press Play.

<!-- Screenshot: Inspector for the EnemyTuning component with Base.tokens.json assigned to Base Tokens. -->

**What throws and what reports:**

- `TokenDocument.Load` never throws because of what the file contains. Bad JSON, a broken alias or a token with no type becomes a `TokenError` in `tokens.Errors`, each with its `Kind`, `Path`, `Message`, `Line` and `Column`.
- `GetSingle` throws if the path doesn't exist (`KeyNotFoundException`), isn't a `number` (`InvalidOperationException`) or is outside `float`'s range (`FormatException`). `TryGetSingle` returns `false` instead.
- `tokens.Single(path)` throws for a missing path, so a typo fails at startup. After that, `speed.Value` never throws and allocates nothing: it returns the current value, or the last good one while the token is in error.
- The other official types have typed reads too (`GetDimension`, `GetColor` and the rest; see [Value types](value-types.md)). `TokenColor.TryToSrgbBytes` gives the 8-bit channels a `Color32` takes.

**Other ways to load:**

- `TokenDocument.Load(new MemoryStream(baseTokens.bytes))` loads from the asset's raw bytes. Add `using System.IO;` for `MemoryStream`.
- Prefer the `string` and `Stream` overloads in Unity. A forum report against span parameters under IL2CPP is unverified, and every span member in AmberIndex has a non-span equivalent.
- To override values, add more layers: `tokens.AddLayer(TokenDocument.Load(hardTokens.text));`. Later layers win by path (see [Layers and overrides](layers.md)).

## Step 6: Build with IL2CPP

IL2CPP compiles ahead of time and does not support runtime code generation ([Unity manual: scripting restrictions](https://docs.unity3d.com/Manual/scripting-restrictions.html)). Its linker removes code it cannot see being used ([Unity manual: managed code stripping](https://docs.unity3d.com/Manual/managed-code-stripping.html)).

AmberIndex is built for this:

- **No reflection, no `Reflection.Emit`, no runtime code generation.** All the code it uses is statically reachable.
- **No `link.xml` needed.** You don't need to preserve anything for AmberIndex.
- **Managed Stripping Level High is supported** (**Edit > Project Settings > Player > Other Settings > Optimization > Managed Stripping Level**). The smoke check (F16.5) builds at High to confirm this.
- **Concrete accessors** (`GetSingle`, `GetDimension`, `GetColor` and the rest) instead of generic virtual methods over value types. Unity 2021.3's IL2CPP throws `ExecutionEngineException` for those.

The defaults are **Disabled** stripping on Mono and **Minimal** on IL2CPP ([configure managed code stripping](https://docs.unity3d.com/Manual/managed-code-stripping-configure.html)).

If an IL2CPP player behaves differently from the Editor, see [Missing types or methods after stripping](#missing-types-or-methods-after-stripping).

## Step 7 (optional): Reload tokens while the game runs

In Unity, hot reload goes through `TokenSet.Reload(layerIndex, stream)`, not the file watcher: `FileSystemWatcher`, which `TokenFileWatcher` uses, is missing or unreliable on some Unity players (WebGL, mobile, consoles), and the watcher in the Unity Editor is not part of the smoke check. `Reload` works the same on every platform. You decide when to reload, for example after downloading new values, from a debug menu, or after reading a file yourself:

```csharp
using System.Collections;
using System.IO;
using AmberIndex;
using UnityEngine;
using UnityEngine.Networking;

public sealed class TokenReloader : MonoBehaviour
{
    private TokenSet tokens;   // the set you built in Step 5

    private void Start()
    {
        // ... build tokens as in Step 5, then:
        tokens.Changed += e =>
        {
            foreach (TokenChange change in e.Changes)
            {
                Debug.Log("Token changed: " + change.Path);
            }
        };
        tokens.ErrorsChanged += e => Debug.LogWarning("Token errors: " + e.Errors.Count);
    }

    public IEnumerator ReloadFrom(string url)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning(request.error);
                yield break;
            }

            using (var stream = new MemoryStream(request.downloadHandler.data))
            {
                tokens.Reload(0, stream);   // replaces layer 0; events fire here, on this thread
            }
        }
    }
}
```

How `Reload` behaves (see [Hot reload and threading](hot-reload.md)):

- **It runs on the thread that calls it.** `Changed`, each handle's `Changed` and `ErrorsChanged` fire synchronously inside the call. Call it from a coroutine or `Update` and your handlers run on Unity's main thread, where they can touch GameObjects.
- **It never throws because of content.** Bad JSON, a deleted token or a circular alias goes into `tokens.Errors` and raises `ErrorsChanged`. Handles keep their last good value.
- **It throws for programmer errors only:** `ArgumentOutOfRangeException` for a layer index that doesn't exist, or a `null` argument. A download that fails while it is read is reported as `ReadFailed`.
- **A reload that changes no resolved value raises no `Changed` event.**
- A `string` overload exists too: `tokens.Reload(0, request.downloadHandler.text)`.

## WebGL and other players without a file system

WebGL needs no extra setup beyond the steps above. Keep these rules in mind:

- **No threads.** "Managed threads aren't supported on the Web platform" ([Unity manual: scripting restrictions](https://docs.unity3d.com/Manual/scripting-restrictions.html)). AmberIndex starts no threads, timers or tasks, so it works there unchanged.
- **Load from a `TextAsset` or a `UnityWebRequest` download.** Use a `TextAsset` for files built into the player (Step 5). Use a `UnityWebRequest` download for files fetched at run time (Step 7). AmberIndex takes a `Stream` or a `string`, never only a path, so it needs no file system.
- **No `FileSystemWatcher`.** Don't create a `TokenFileWatcher`. Reload with `Reload(layerIndex, stream)` as in Step 7.
- **You call `Reload` yourself.** Nothing polls for changes in the background.

The same applies to mobile and console players.

## Common pitfalls

- **Copying `System.Memory`, `System.Buffers`, `System.Numerics.Vectors` or `System.Threading.Tasks.Extensions` on Unity 2021.2+.** Unity already provides them, and a second copy breaks compilation.
- **Taking the `netstandard2.0` build of `Microsoft.Bcl.AsyncInterfaces` on Unity 2021.2+.** Take the `netstandard2.1` build.
- **Copying from a package's `analyzers` folder.** Only `lib/<framework>/<Name>.dll` belongs in the project.
- **A second `System.Runtime.CompilerServices.Unsafe.dll`.** Keep exactly one in the whole project, packages included.
- **Mixing versions.** Use the versions that match the `System.Text.Json` version AmberIndex depends on. Running against a different `System.Text.Json` than the one AmberIndex was built with is not verified.
- **Reading a path that doesn't exist.** `tokens.Single(...)`, `GetSingle(...)` and the other `Get` methods throw for a missing path. Use `TryGetSingle` when a token is optional.
- **Using `TokenFileWatcher` in a player.** Use `Reload`.

## Troubleshooting

### "A type exists in both" System.Memory and another assembly

Example: `The type 'StandardFormat' exists in both 'System.Memory, Version=4.0.1.0' ...`.

**Cause:** a NuGet `System.Memory.dll` (or `System.Buffers`, `System.Numerics.Vectors`, `System.Threading.Tasks.Extensions`) in a Unity 2021.2+ project.

**Fix:** delete that DLL from `Assets`. Unity provides it.

A stray `System.Memory.dll` has also been reported to break IL2CPP builds ("Sequence contains no matching element" while processing `ReadOnlySpan<T>`). The details of that report are unverified, and the fix is the same.

### "Multiple precompiled assemblies with the same name"

**Cause:** two copies of the same DLL, usually `System.Runtime.CompilerServices.Unsafe.dll`, one of yours and one from a Unity package.

**Fix:** follow [Step 4](#step-4-keep-exactly-one-systemruntimecompilerservicesunsafe). Keep one copy, preferring to update the package that ships the other.

The same error names any other DLL from Step 3 that exists twice, for example a `System.Text.Json.dll` brought by another plug-in. Keep one copy. Whether AmberIndex works with a different `System.Text.Json` version than the one it was built against is not verified.

### `MissingMethodException` mentioning `Unsafe`

**Cause:** an older `System.Runtime.CompilerServices.Unsafe.dll` from another package won over the one AmberIndex's dependencies expect.

**Fix:** update or remove the package that ships the old copy, so that only the version from Step 3 remains.

### Missing types or methods after stripping

The symptom: a `MissingMethodException`, a `TypeLoadException` or a missing-type error in an IL2CPP player, but not in the Editor.

AmberIndex is built to need no `link.xml`, so this would be a defect. To narrow it down:

1. Set **Managed Stripping Level** to **Minimal** and rebuild. If the error goes away, stripping caused it.
2. As a temporary workaround, preserve the assemblies with a `link.xml` under `Assets` ([Unity manual: preserving code](https://docs.unity3d.com/Manual/managed-code-stripping-preserving.html)):

   ```xml
   <linker>
     <assembly fullname="AmberIndex" preserve="all" />
     <assembly fullname="System.Text.Json" preserve="all" />
   </linker>
   ```

3. Report it in the AmberIndex repository's issue tracker. Include your Unity version, scripting backend, stripping level and the full error.

An `ExecutionEngineException: Attempting to call method ... for which no ahead of time (AOT) code was generated` that comes from AmberIndex is also a defect. Report it the same way.

### Conflicts with Newtonsoft.Json

**None expected.** AmberIndex does not use Newtonsoft.Json. Unity's `com.unity.nuget.newtonsoft-json` package wraps Newtonsoft.Json 13.0.2, which has no `netstandard2.0` dependencies, so it shares no DLL with the list in Step 3 ([package docs](https://docs.unity3d.com/Packages/com.unity.nuget.newtonsoft-json@3.2/manual/index.html)). Both can live in the same project. An error that names Newtonsoft comes from somewhere else in the project.

### Tokens load but values are missing or wrong

Check `tokens.Errors` after loading. Every content problem is reported there with its path, line and column instead of being thrown. Common causes:

- A token with no `$type` on itself or on any parent group. That is an error, and AmberIndex never guesses a type.
- An alias pointing at a path that doesn't exist.
- A path typed with different capitalization. Paths are case-sensitive.

## Related

- [Getting started](getting-started.md), [Value types](value-types.md) and [Native AOT and trimming](aot-and-trimming.md).
- [README: Platforms](https://github.com/kaltinril/AmberIndex#platforms): target frameworks and the `System.Text.Json` dependency.
- [Unity manual: .NET profile support](https://docs.unity3d.com/Manual/dotnet-profile-support.html)
- [Unity manual: managed code stripping](https://docs.unity3d.com/Manual/managed-code-stripping.html)
- [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/): the token file format AmberIndex reads.
