# AmberIndex samples

Small programs that use AmberIndex the way an application does. Those in `AmberIndex.slnx` reference the core project; the package spike restores the freshly packed `AmberIndex` package from a local feed, as an application does, and the Unity smoke project opens in the Unity Editor.

| Sample | Shows |
|---|---|
| [`apps/samples/KniDesktop`](../apps/samples/KniDesktop/SampleGame.cs) | A KNI desktop game whose box reads its size, speed and colors from a token file and hot-reloads them on save (`TokenFileWatcher`, `ApplyPendingChanges` in `Update`); it lives with the editor apps to use their KNI packages, and its commands are in [`apps/README.md`](../apps/README.md) |
| [`Console`](Console/Program.cs) | Loading a base file and an override layer, reading resolved and typed values, a handle and change events on `Reload`, a value edit the set sees at once, a refused edit, and saving with only the edited text changed |
| [`PackageSpike`](PackageSpike/Program.cs) | The first consumer by package (Phase 08): it references the `AmberIndex` package, never the project, loads the console sample's base and hard files from streams, reads handles and reloads one layer. It is not in `AmberIndex.slnx`; `pwsh eng/Test-PackageSpike.ps1` packs the core into a temporary feed and runs it, and CI runs that script |
| [`Unity`](Unity/README.md) | The manual Unity smoke check (F16.5): a step-by-step procedure plus a ready Unity 2022.3 project (`SmokeProject`) that loads layers from `TextAsset`s, reads values, a handle and generated accessors, and reloads a layer in the Editor and in Mono and IL2CPP players. It has not run yet; it becomes a `/release` step once it has |

Run one from the repository root:

```bash
dotnet run --project samples/Console/AmberIndex.Samples.Console.csproj
```

CI runs the console sample and compares what it prints with [`Console/expected-output.txt`](Console/expected-output.txt), so a library change that changes what the sample shows is seen there. Update that file in the same change, with the sample's output (LF line endings).
