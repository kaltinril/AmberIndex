# Phase 16: CI, release and NuGet publishing

> **Status**: Partial. `0.1.0-preview.1` and `0.1.0-preview.2` are published through `release.yml`. Deferred: the Unity smoke has not run (T16.5.2, T16.5.5: Unity 2022.3.5f1 is installed, but the Unity Hub is not logged in, so the Editor cannot run in batch mode), Unity CI automation (T16.5.4), and the first release run that attaches the editor and CLI zips to the GitHub Release (T16.3.1)

**Goal:** Every pull request into and push to `main` is built and tested on `net10.0` (Windows, Linux, macOS) and on the `net48` `netstandard2.0` host (Windows), and every pull request into `develop` gets the light build-and-test job; the AOT and browser smoke tests run, Unity reach is checked by a documented manual smoke check, and a release publishes the packages to nuget.org through Trusted Publishing.

**Design doc:** Platform requirements ("Runs on every .NET platform"; "Native AOT and trimming safe"); Testing, Platforms ("tests run on ... a `netstandard2.0` host, plus a Native AOT publish smoke test"). Owner overrides: targets `netstandard2.0;net10.0`, tests on `net10.0` plus a `net48` host (see `project_decisions.md`, Platforms and targets).

**Depends on:** Phase 01 (scaffold and basic CI, F01.9).

**Can run in parallel with:** Phases 02 and 03. F16.1 to F16.4 must be complete before Phase 08's first prerelease; F16.5 (Unity) may follow it.

**Why an extra phase:** the plan's first milestone is a published prerelease package that consumers reference (Phase 08), so publishing has to exist and be trustworthy before then; `project_decisions.md` already fixes Trusted Publishing and the single version source.

## Scope

- CI hardening beyond F01.9: `net48` `netstandard2.0` host tests, integration (watcher) tests per OS, AOT smoke per RID, browser-wasm smoke, package validation and public API checks.
- A manual Unity smoke check (Mono and IL2CPP) with a documented procedure, since IL2CPP cannot run in this repo's CI without a Unity install.
- Release workflow: pack, validate, push to nuget.org with Trusted Publishing (GitHub OIDC with `NuGet/login`), GitHub Release with notes from `CHANGELOG.md`, and app artifacts from Phases 04 and 12.
- The `/release` skill's steps for AmberIndex. The owner keeps the skill as written for now and will revisit it; this phase supplies content when that happens.

### Out of scope

- Code signing of desktop app binaries (decide when the editor ships).

## Features

### F16.1 CI matrix

- [x] T16.1.1 Write the failing check first: break a `netstandard2.0`-only code path (caught by the `net48` host) and an integration test, and confirm CI goes red for each. **Accept:** both reds observed, then reverted. Done: throwaway PR #14 broke the `netstandard2.0`-only `BitConverter` float-bits polyfill (only the Windows job, which runs the `net48` host, failed on it) and added a failing `Integration`-tagged test (failed on all three OSes); closed unmerged.
- [x] T16.1.2 Extend CI: `net10.0` on Windows, Linux and macOS; the `net48` `netstandard2.0` host on Windows (a Mono run of `net48` on Linux only if it proves reliable); integration tests; AOT smoke for `win-x64`, `linux-x64`, `osx-arm64`; browser-wasm publish smoke. **Accept:** all jobs green on a PR; required checks configured on `main`. Done: `ci.yml` runs every job (no Mono run on Linux), all seven green on PR #31, and branch protection on `main` requires all seven (the list is in `project_facts.md`, Repo and git).

### F16.2 Package validation

- [x] T16.2.1 Enable `EnablePackageValidation` (baseline version once 0.1 ships) and the public API analyzer from T01.3.5; check the package's dependency list in CI (empty for `net10.0`, only `System.Text.Json` for `netstandard2.0`). **Accept:** adding a dependency to the core fails CI. Done: both are on in `src/AmberIndex/AmberIndex.csproj` (setting the baseline is a `/release` step); `ci.yml` runs `eng/Test-PackageDependencies.ps1` on the packed package.

### F16.3 Release workflow

- [ ] T16.3.1 Write `release.yml` (manual dispatch with a `version` input; see Open questions): verify the version matches `<Version>`, build, test, pack every package, push with Trusted Publishing, create a GitHub Release with the `CHANGELOG.md` section, attach editor and CLI artifacts when those phases exist: from Phase 04, a zip per RID of the Native AOT desktop editor (`dotnet publish apps/AmberIndex.Editor.Desktop/AmberIndex.Editor.Desktop.csproj -c Release -r <rid>` for win-x64, linux-x64 and osx-arm64; the output folder, with its `Content/` and native libraries) and the static web build of `apps/AmberIndex.Editor.Web` once its upstream block (T04.2.4) is fixed. **Accept:** a dry run to a test feed succeeds; the first real publish, `0.1.0-preview.1` (T01.5.2), succeeds. Done except a release run with the zips: `.github/workflows/release.yml` first calls `binaries.yml` (the editor and `amberindex` Native AOT zips for win-x64, linux-x64 and osx-arm64, the workflow `ci.yml` also runs on every PR into `main`), then checks the input against `<Version>` and that it runs on `main`, builds, runs the full suite, packs the four packages (`AmberIndex.Cli` included), runs the package checks, attests the zips and the tool package (build provenance), pushes through `NuGet/login` with `--skip-duplicate`, and creates the GitHub Release (prerelease for a suffixed version) with the zips and `SHA256SUMS.txt` attached. Its first real run published `0.1.0-preview.1` to nuget.org and created the prerelease GitHub Release `v0.1.0-preview.1`. There was no test-feed dry run: the owner chose to publish directly. Open until the first release that runs the binaries and attestation steps attaches the zips; the web build waits on T04.2.4.
- [x] T16.3.2 When the owner revisits the `/release` skill (it stays as written until then), align it with `release.yml`: the trigger, the workflow file name, the package list and the Unity smoke step from F16.5. **Accept:** the skill's steps match the workflow; one release cut end to end with it. Aligned: the skill names `release.yml`, its dispatch trigger, the three packages, the one-time nuget.org setup and the Unity smoke step. Done: `0.1.0-preview.1` was cut end to end with it.

### F16.4 Consumer prerelease channel

- [x] T16.4.1 Decide how consumers get previews before a release (nuget.org prereleases versus a GitHub Packages feed). **Accept:** decision recorded; Phase 08 uses it. Done: nuget.org prereleases (Open questions; `project_decisions.md`, Accepted by default), which T08.6.2 publishes to.

### F16.5 Unity smoke check (manual)

`netstandard2.0` exists for Unity (Mono and IL2CPP). CI cannot build IL2CPP without a Unity Editor install and licence activation, so this check is manual for now and is marked as a later check: it may land after the first prerelease.

- [x] T16.5.1 Create a minimal Unity project under `samples/Unity/` (or document one) that copies in the AmberIndex `netstandard2.0` DLL and the `System.Text.Json` DLLs from T01.4.5, loads a layered token set from `TextAsset`/`StreamingAssets` streams, reads `number` values and handles, reloads through `Reload(layerIndex, stream)` (no watcher), and, once Phase 09 exists, compiles generated accessors. **Accept:** the project and a step-by-step procedure exist in the repo. Done: the procedure `samples/Unity/README.md` and the ready project `samples/Unity/SmokeProject`; the generated-accessor step still has to find how Unity passes the token file and its metadata to the generator.
- [ ] T16.5.2 Run it in the Unity Editor (Mono) and in an IL2CPP player build (desktop, plus WebGL if practical), recording the Unity version, any stripping or duplicate-DLL problems and the fixes (for example a `link.xml`, which should not be needed if no reflection is used). **Accept:** results recorded in `project_facts.md` (Unity); failures are fixed or recorded as known limits. Not run: Unity 2022.3.5f1 is installed (`C:\Program Files\Unity\Hub\Editor\2022.3.5f1`), but the Unity Hub is not logged in, so the Editor cannot run in batch mode; the ready project is `samples/Unity/SmokeProject`. Unblock: log in to the Hub, run the smoke, record the results, then re-add the Unity step to the `/release` skill.
- Note for T16.5.2 (Phase 07): Mono's `FileSystemWatcher` in the Unity Editor and players is less reliable than .NET's (it may poll, miss events or not exist on a platform), so the smoke reloads through `TokenSet.Reload(layerIndex, stream)` and treats `TokenFileWatcher` in the Editor as a convenience to check, never as the reload path.
- [ ] T16.5.5 (moved from Phase 09) Check the generator's Unity build (`analyzers/dotnet/roslyn3.8/cs` of the `AmberIndex.Generators` package) in a Unity 2021.3 or 2022.3 Editor with the `RoslynAnalyzer` label: it generates the accessors and they compile and run (T09.1.2, T09.5.2). **Accept:** results recorded with T16.5.2's. Not run; blocked as T16.5.2 is.
- [x] T16.5.3 Register the check so it is not forgotten: the procedure's command and steps are documented, and the `/release` skill gets a "run the Unity smoke check when `netstandard2.0` code changed" step when the owner revisits it (T16.3.2). **Accept:** registered in the procedure doc and listed for the skill revision. Registered: the procedure says when to run it and `project_facts.md` (Unity) records each run; the `/release` skill carries a one-line note and gets the step back once the smoke has run once.
- [ ] T16.5.4 Re-evaluate automation (for example GameCI with a Unity licence secret) once a Unity consumer depends on AmberIndex. **Accept:** decision recorded.

## Done when

- CI covers every platform promise in the design doc on `net10.0` and the `net48` host; package validation guards the dependency rule and the public API; a prerelease has been published through Trusted Publishing; the Unity smoke procedure exists and has been run once; `CHANGELOG.md` updated.

## Decisions

- None yet.

## Open questions

- [x] Release trigger: tag push or manual dispatch? Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): `workflow_dispatch` with a `version` input, run by the owner by hand; the workflow fails unless the input equals `<Version>` (`project_decisions.md`, Accepted by default).
- [x] nuget.org prereleases for consumers, or a separate feed? Recommendation: nuget.org prereleases. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): nuget.org prereleases.
