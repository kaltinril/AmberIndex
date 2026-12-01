# Unity smoke check (manual)

The procedure that checks AmberIndex's `netstandard2.0` build in Unity, on the Mono and IL2CPP scripting backends (F16.5). CI cannot run it: IL2CPP needs a Unity Editor install and an activated licence. **It has never run.** Unity 2022.3.5f1 is installed on the owner's machine (`C:\Program Files\Unity\Hub\Editor\2022.3.5f1`), but the Unity Hub is not logged in, so the Editor cannot run in batch mode; once the Hub is logged in and the smoke has run once, it becomes a step in the `/release` skill.

**When to run it:** before a release whenever the `netstandard2.0` build may have changed since the last run: code under `src/AmberIndex/` (including the `#if NET` branches and the internal polyfills), the `System.Text.Json` version in `Directory.Packages.props`, or the generator's Unity build (`src/AmberIndex.Generators`). Record each run's results in `project_facts.md` (Unity): the Unity versions, the backends, any stripping or duplicate-DLL problem and its fix (T16.5.2).

**Unity versions:** one of Unity 2021.3 LTS or 2022.3 LTS, plus Unity 6. **Managed Stripping Level:** High.

## 1. Get the package

Use the release candidate, packed from the release branch:

```bash
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o artifacts/unity-smoke
dotnet pack src/AmberIndex.Generators/AmberIndex.Generators.csproj -c Release -o artifacts/unity-smoke
```

After a release, the same check can run against the packages from nuget.org.

## 2. Create the project

1. In the Unity Hub, create a new project from the **3D (Built-in Render Pipeline)** or **Universal 3D** template.
2. Open **Edit > Project Settings > Player > Other Settings** and set **Managed Stripping Level** to **High**. Leave the Api Compatibility Level at its default.
3. Copy the DLLs into `Assets/Plugins/AmberIndex/` exactly as [Using AmberIndex in Unity](../../docs/articles/unity.md) Steps 2 to 4 describe: `lib/netstandard2.0/AmberIndex.dll` from `artifacts/unity-smoke/AmberIndex.<version>.nupkg`, and the `System.Text.Json` dependency DLLs from nuget.org at the versions the article's table gives. Following the article as written is part of the check: any step that is wrong or missing is a finding.

## 3. Add the token files and the script

1. Copy [`docs/articles/examples/Base.tokens.json`](../../docs/articles/examples/Base.tokens.json) and [`hard.tokens.json`](../../docs/articles/examples/hard.tokens.json) into `Assets/Tokens/`. Unity imports them as `TextAsset`s.
2. Create `Assets/Tokens/Reloaded.tokens.json`, the content the smoke reloads layer 0 with:

   ```json
   {
     "Enemy": {
       "$type": "number",
       "Speed": { "$value": 4 },
       "JumpHeight": { "$value": 3 }
     }
   }
   ```

3. Create `Assets/AmberIndexSmoke.cs`:

   ```csharp
   using System.IO;
   using AmberIndex;
   using UnityEngine;

   public sealed class AmberIndexSmoke : MonoBehaviour
   {
       [SerializeField] private TextAsset baseTokens;     // Base.tokens.json
       [SerializeField] private TextAsset hardTokens;     // hard.tokens.json
       [SerializeField] private TextAsset reloadedTokens; // Reloaded.tokens.json

       private void Start()
       {
           var tokens = new TokenSet();
           tokens.AddLayer(TokenDocument.Load(baseTokens.text));                      // string overload
           tokens.AddLayer(TokenDocument.Load(new MemoryStream(hardTokens.bytes)));   // Stream overload

           float speed = tokens.GetSingle("Enemy.Speed");        // 180, from the override layer
           float jump = tokens.GetSingle("Enemy.JumpHeight");    // 2, from the base layer
           SingleTokenHandle jumpHandle = tokens.Single("Enemy.JumpHeight");
           float changedTo = 0;
           jumpHandle.Changed += (old, now) => changedTo = now;

           tokens.Reload(0, new MemoryStream(reloadedTokens.bytes));                  // layer 0: JumpHeight 2 -> 3

           bool ok = speed == 180 && jump == 2 && jumpHandle.Value == 3 && changedTo == 3
               && tokens.GetSingle("Enemy.Speed") == 180 && tokens.Errors.Count == 0;
           Debug.Log(ok
               ? "AmberIndex Unity smoke OK"
               : $"AmberIndex Unity smoke FAILED: speed {speed}, jump {jump}, handle {jumpHandle.Value}, changed {changedTo}, errors {tokens.Errors.Count}");
       }
   }
   ```

4. Add the component to an object in the scene and drag the three files onto its fields.

## 4. Run it

For each Unity version:

1. **Editor (Mono):** press Play. The Console must show `AmberIndex Unity smoke OK` and no error.
2. **Mono player:** **File > Build Settings**, the desktop platform of the machine, **Scripting Backend** Mono (Player Settings > Other Settings), **Development Build** on, build and run. The player log must show the same line.
3. **IL2CPP player:** the same with **Scripting Backend** IL2CPP and Managed Stripping Level High. The player log must show the same line, with no `MissingMethodException`, `TypeLoadException` or `ExecutionEngineException`. Then check that no `link.xml` was needed.
4. **WebGL (if practical):** an IL2CPP build for the Web platform; the browser console must show the same line.

The player log's location is in Unity's manual (Log files); with **Development Build** on, a player also shows errors on screen.

## 5. Generated accessors (Unity 2021.3 or 2022.3)

The `AmberIndex.Generators` package carries a Roslyn 3.8 build for Unity at `analyzers/dotnet/roslyn3.8/cs/AmberIndex.Generators.dll`. Copy it into `Assets/Plugins/AmberIndex/Editor/`, and in its import settings clear every platform and give it the asset label `RoslynAnalyzer` (Unity's manual: Roslyn analyzers and source generators). The generator needs the token file as an additional file with `AmberIndexClassName` metadata (`build_metadata.AdditionalFiles.AmberIndexClassName`), which Unity has no MSBuild items to give; how to pass it in the Unity version under test is not worked out yet. [`SmokeProject/`](SmokeProject/README.md) is a ready project that tries `csc.rsp` and `Default.globalconfig` (not yet run in Unity). Find a way that works, record it here and in the results, and then check that `GameTokens.Initialize(tokens)` and `GameTokens.Enemy.Speed.Value` compile and read 180 in the Editor and in the IL2CPP player. The Unity article gains a generator section only once this passes (phase-09 Decisions, T09.5.2).

## 6. Record the results

In `project_facts.md` (Unity): the date, the AmberIndex version, each Unity version with backend and stripping level, pass or fail, and every problem with its fix or as a known limit. Fix anything the article got wrong in [`docs/articles/unity.md`](../../docs/articles/unity.md), and remove its "has not yet confirmed" note once the IL2CPP player passes.
