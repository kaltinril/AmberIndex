# AmberIndex samples

Small programs that use AmberIndex the way an application does. Each references the core project, so it builds with `AmberIndex.slnx`; an application references the `AmberIndex` package instead.

| Sample | Shows |
|---|---|
| [`apps/samples/KniDesktop`](../apps/samples/KniDesktop/SampleGame.cs) | A KNI desktop game whose box reads its size, speed and colors from a token file and hot-reloads them on save (`TokenFileWatcher`, `ApplyPendingChanges` in `Update`); it lives with the editor apps to use their KNI packages, and its commands are in [`apps/README.md`](../apps/README.md) |
| [`Console`](Console/Program.cs) | Loading a base file and an override layer, reading resolved and typed values, a handle and change events on `Reload`, a value edit the set sees at once, a refused edit, and saving with only the edited text changed |

Run one from the repository root:

```bash
dotnet run --project samples/Console/AmberIndex.Samples.Console.csproj
```

CI runs the console sample and compares what it prints with [`Console/expected-output.txt`](Console/expected-output.txt), so a library change that changes what the sample shows is seen there. Update that file in the same change, with the sample's output (LF line endings).
