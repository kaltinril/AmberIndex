# Unity smoke project (not yet run in Unity)

A ready-made Unity 2022.3 project for the manual Unity smoke check ([../README.md](../README.md), F16.5), including the
generated accessors. **It has not been run in Unity yet** (T16.5.2, `plan/phase-16-ci-release-nuget.md`): Unity 2022.3.5f1 is
installed at `C:\Program Files\Unity\Hub\Editor\2022.3.5f1`, but the Unity Hub is not logged in, so the Editor cannot
run in batch mode.
It was checked only outside Unity: the smoke script compiles at C# 9 and passes on .NET 10 against stand-in UnityEngine
types, and the .NET SDK's compiler hands the token file and its `Default.globalconfig` metadata to the generator's
Unity build. The first real run is itself part of the check.

It is not in `AmberIndex.slnx` and has no `.csproj`, so `dotnet build` and `dotnet test` never compile it. Only text
sources are tracked; the DLLs below are copied in by hand and ignored by git.

## What it does

`Assets/Scripts/AmberIndexSmoke.cs` loads two layers (the `TextAsset` `Assets/Resources/game.tokens.json` and a
`Stream`), reads values with `GetSingle`, a cached handle and the generated `GameTokens` accessors (a `number`, an alias,
a `dimension` and a `color`), reloads with `Reload(layerIndex, stream)` (checking the change events and that a broken
reload keeps the last good value), and checks a byte-identical writer round trip and two number edits. It prints
`AmberIndex Unity smoke OK` (or `AmberIndex Unity smoke FAILED: ...`). A player runs it at start-up, writes the same line
to `amberindex-smoke.txt` beside the executable and quits with exit code 0 or 1.

`Assets/Editor/SmokeBuild.cs` has three batchmode entry points: `RunInEditor` (the check under the Editor's Mono),
`BuildMono` and `BuildIl2Cpp` (a StandaloneWindows64 player in `Builds/Mono` or `Builds/IL2CPP`, Managed Stripping Level
High, with an empty scene created on first use).

## Copy in the DLLs

Pack both packages, then open each `.nupkg` (a zip) and copy:

```bash
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o artifacts/unity-smoke
dotnet pack src/AmberIndex.Generators/AmberIndex.Generators.csproj -c Release -o artifacts/unity-smoke
```

| Copy | To |
|---|---|
| `lib/netstandard2.0/AmberIndex.dll` from `AmberIndex.<version>.nupkg` | `Assets/Plugins/AmberIndex/` |
| The five dependency DLLs in the Unity 2021.2 and later table of [Using AmberIndex in Unity](../../../docs/articles/unity.md), Step 3 (`System.Text.Json`, `System.Text.Encodings.Web`, `System.IO.Pipelines`, the `netstandard2.1` build of `Microsoft.Bcl.AsyncInterfaces`, `System.Runtime.CompilerServices.Unsafe`) | `Assets/Plugins/AmberIndex/` |
| `analyzers/dotnet/roslyn3.8/cs/AmberIndex.Generators.dll` from `AmberIndex.Generators.<version>.nupkg` | `Assets/Analyzers/` (its tracked `.meta` already clears every platform and gives it the `RoslynAnalyzer` label) |

## How the generator gets the token file

Unity has no MSBuild items, so the project passes them in two files:

- `Assets/csc.rsp`: `-additionalfile:Assets/Resources/game.tokens.json`.
- `Assets/Default.globalconfig`: `build_metadata.AdditionalFiles.AmberIndexClassName = GameTokens` in its global section,
  which applies to every additional file of the assembly (here, the one token file). The class goes in the global
  namespace, since Unity provides no root namespace.

**Two open questions the first run must answer:** whether Unity 2022.3 honours `-additionalfile:` in `csc.rsp`, and
whether it reads `Default.globalconfig`. Unity's 2022.3 manual documents neither (Unity 6 documents
`Default.globalconfig` and `<AnalyzerName>.additionalfile` files). If either is ignored, the compile fails with
`GameTokens` not found; record what works in `../README.md` (section 5).

## Run it

Unity 2022.3.5f1 is installed at the path below. Log in to the Unity Hub first (the Editor refuses batch mode until the
licence check passes), and install the Windows Build Support (IL2CPP) module for the IL2CPP player; then, from this
folder in PowerShell:

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\2022.3.5f1\Editor\Unity.exe'
$project = (Get-Location).Path
# Unity.exe and the players are GUI programs: Start-Process -Wait waits for them and gives the exit code.
function Run([string] $exe, [string] $arguments) {
    $p = Start-Process -FilePath $exe -ArgumentList $arguments -Wait -PassThru -NoNewWindow
    "$exe exited with $($p.ExitCode)"
}
Run $unity "-batchmode -nographics -projectPath `"$project`" -logFile `"$project\import.log`" -quit"
Run $unity "-batchmode -nographics -projectPath `"$project`" -logFile `"$project\editor.log`" -executeMethod SmokeBuild.RunInEditor"
Run $unity "-batchmode -nographics -projectPath `"$project`" -logFile `"$project\build-mono.log`" -executeMethod SmokeBuild.BuildMono"
Run "$project\Builds\Mono\UnitySmoke.exe" "-batchmode -nographics -logFile `"$project\player-mono.log`""
Get-Content "$project\Builds\Mono\amberindex-smoke.txt"
Run $unity "-batchmode -nographics -projectPath `"$project`" -logFile `"$project\build-il2cpp.log`" -executeMethod SmokeBuild.BuildIl2Cpp"
Run "$project\Builds\IL2CPP\UnitySmoke.exe" "-batchmode -nographics -logFile `"$project\player-il2cpp.log`""
Get-Content "$project\Builds\IL2CPP\amberindex-smoke.txt"
```

Each step must exit with code 0, and `editor.log` and each `amberindex-smoke.txt` must show `AmberIndex Unity smoke OK`. The
IL2CPP build needs Visual Studio's C++ tools. Record the results as `../README.md` section 6 describes, then put the
Unity step back into the `/release` skill (it is left out until this smoke has run once).
