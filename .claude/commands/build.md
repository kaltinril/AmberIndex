# /build: Build the AmberIndex solution

Builds the full solution in Release configuration (every target framework) and reports any errors.

```bash
dotnet build AmberIndex.slnx --configuration Release
```

If the solution file does not exist yet, say so: the solution is created by the solution-scaffold phase in `plan/master-plan.md`.

If the build fails, read the error output carefully:
- **CS errors**: type or namespace issues; check `using` directives and project references. An error on only some targets (`netstandard2.0`, `net8.0` or `net10.0`, or the `net48` test host) usually means a modern API needs an `#if NET` guard or a polyfill.
- **IL2xxx / IL3xxx**: trimming or AOT analyzer warnings, which are errors here; never suppress them, fix the reflection use.
- **NETSDK errors**: missing SDK, wrong TFM, or NuGet restore failure; check `dotnet --list-sdks` for the .NET 10 SDK and run `dotnet restore`. Building the `net48` test target on Linux or macOS needs the .NET Framework reference-assembly package; running it needs Windows (or Mono).
- **NU errors**: a package version outside `Directory.Packages.props`, or a csproj with its own version.

After a successful build, report:
1. Which projects and target frameworks were built
2. Any warnings that did not fail the build
3. Output locations under `bin/Release/`
