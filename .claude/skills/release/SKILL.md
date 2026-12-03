---
name: release
description: "Cut an AmberIndex release: bump the single centralized version, move CHANGELOG [Unreleased] into a dated section, ship the public API files, audit and fix docs, run the release review and checks, commit, push, PR, wait for CI, merge only when told, then the owner runs the Release workflow that builds the Native AOT zips, publishes to nuget.org and attaches the zips to the GitHub Release. Trigger on 'release', 'cut a release', 'bump version', 'prepare release', 'new version', or /release."
argument-hint: "<version> (e.g., 0.1.0-preview.2)"
---

# Release

Automate the AmberIndex release from version bump through PR. Publishing is the **Release** workflow (`.github/workflows/release.yml`), which the owner runs by hand once the release PR is merged.

## Important

- Run git commands directly, without a `cd <path> &&` prefix (it breaks `Bash(git *)` permission matching).
- Each step that changes shared state (commit, push, PR, merge, publish) still needs the user's go-ahead per `CLAUDE.md`; invoking `/release` authorizes the commit, push and PR, but **merge only when the user says so**, and the publish is the owner's own workflow run.
- One release publishes every packable package at the one version: `AmberIndex`, `AmberIndex.Generators`, `AmberIndex.Reflection` and the .NET tool `AmberIndex.Cli` (command `amberindex`). It also attaches the Native AOT zips of the standalone editor and of `amberindex` for win-x64, linux-x64 and osx-arm64 to the GitHub Release.
- Nothing that ships is built on a local machine (owner, Q35): the packages and the zips come only from the Release workflow's run, which attests them. Local publishes and packs in the steps below are checks, never release files.
- `develop` is the integration branch (feature branches PR into it); the release branch is cut from `develop` and its PR targets `main`, where the full CI matrix runs.

## Input

`$ARGUMENTS` is the version (e.g., `0.1.0-preview.2`). If omitted, read the current `<Version>` from `Directory.Build.props` and ask the user for the new one.

**Choosing the version** (SemVer 2.0.0, `0.y.z` before 1.0; `project_decisions.md`, Packaging and versioning):
- **MINOR** (`0.X.0`): a breaking change, or a new consumer-facing capability (a newly resolved type, structural edits, a new package).
- **PATCH** (`0.X.Y`): fixes and maintenance only.
- **Prerelease**: a dotted, numbered label (`-preview.1`, `-preview.2`); the workflow marks the GitHub Release as a prerelease.
- **MAJOR** (`1.0.0`): a deliberate owner decision, not a numbering consequence.
- If a release doesn't fit one bucket, ask rather than guess.

## One-time owner setup (done for the first release; check only if the account or policy changed)

1. A **nuget.org account** with two-factor authentication on.
2. A **Trusted Publishing policy** on nuget.org (account menu > Trusted Publishing): repository owner `kaltinril`, repository `AmberIndex`, workflow file `release.yml`, and the environment `release` if the owner protects it (item 4). It lets the workflow exchange GitHub's OIDC token for a short-lived API key; no API key is stored anywhere.
3. The nuget.org user name that owns the policy (`Kaltinril`) is written in `release.yml`'s login step (`user:`); it is public, so no secret holds it. Change it there if the owning account changes.
4. Optional: protection rules on the **`release`** environment (Settings > Environments), for example a required reviewer. The workflow names that environment, so GitHub creates it, unprotected, on the first run if it does not exist.
5. The policy's glob ends in `*` and matches every `AmberIndex` package ID, `AmberIndex.Cli` included (owner, 2026-12-02), so a new package ID that starts with `AmberIndex` needs no change on nuget.org. A package ID outside that pattern needs the policy widened first, or its push is refused.
6. Optional: an **`AmberIndex.*` package ID prefix reservation** on nuget.org (requested from the nuget.org team, see nuget.org's ID prefix reservation docs), so only the owner can publish under that prefix and the packages show as verified.

## Steps

1. **Validate a clean tree.** `git status`; if dirty, warn and stop. Show the current `<Version>`. Then `git checkout develop && git pull`.
2. **Branch.** `git checkout -b version/<version>` from `develop`. If it exists, ask before reusing it.
3. **Bump the version.** Edit the single `<Version>` in `Directory.Build.props`. Never a csproj, never a `PackageVersion` item in `Directory.Packages.props`.
4. **Update `CHANGELOG.md`.** Move everything under `## [Unreleased]` into `## [<version>] - <YYYY-MM-DD>` (the UTC date, as nuget.org shows it), leave a fresh empty `## [Unreleased]`, and update the link references at the bottom if the file has them. If `[Unreleased]` was empty, add `- Version bump and documentation updates`. The workflow publishes that section as the GitHub Release notes and fails if it is missing or empty.
5. **Ship the public API.** In `src/AmberIndex/` and `src/AmberIndex.Reflection/` (the projects with `PublicAPI.*.txt` files), move every line of `PublicAPI.Unshipped.txt` except the `#nullable enable` header to the end of `PublicAPI.Shipped.txt`, leaving `PublicAPI.Unshipped.txt` as just the header (T01.3.5; `RS0016`/`RS0017` keep both files in sync with the code). A `*REMOVED*` line is not appended: it deletes its matching line from `PublicAPI.Shipped.txt`.
6. **Set the package validation baseline** (F16.2): in each packable csproj with `EnablePackageValidation` (`src/AmberIndex/`, `src/AmberIndex.Reflection/`), set `<PackageValidationBaselineVersion>` to the previous version of that package on nuget.org (`0.1.0-preview.1` for the release after the first). Then regenerate each such project's `CompatibilitySuppressions.xml` against the new baseline (`dotnet pack <csproj> -c Release /p:GenerateCompatibilitySuppressionFile=true`), or delete it when the new baseline leaves nothing to suppress, so its suppressions match the new baseline (today neither project has one: the `0.1.0-preview.2` baseline leaves nothing to suppress).
7. **Check the icon.** `AmberIndex-icon.png` (the NuGet icon, 128x128) must still match `AmberIndex-icon.svg`: if the SVG changed since the PNG was rendered, re-render it with headless Chrome (an HTML page holding the SVG as a 128px `<img>`, then `chrome --headless=new --disable-gpu --hide-scrollbars --default-background-color=00000000 --window-size=128,128 --screenshot=<repo>\AmberIndex-icon.png <page>`) and commit it with the release.
8. **Docs audit, then FIX every finding before the release commit.** Spawn a read-only Explore agent to audit against the actual code:
   - Public XML doc comments: every public member has an accurate `<summary>`; nothing shipped says "not yet implemented"; members say whether they throw or report a `TokenError`.
   - `README.md`, the package READMEs (`src/*/README.md` and `tools/AmberIndex.Cli/README.md`, shown on nuget.org) and `docs/articles/`: the status line, the DTCG coverage table, the platforms list, the install commands (each install snippet names the new `<version>`) and the examples match the code; remove "planned" wording for what has shipped.
   - Package metadata: each packable csproj's (`src/*/` and `tools/AmberIndex.Cli/`) `<Description>` and `<PackageTags>`, and `project_decisions.md`'s record of them.
   - `plan/master-plan.md` rows vs each phase doc's own status line; Complete phases sit in `plan/done/`.
   - `project_facts.md` statements about the stack and feature state.
   Fix every gap on the release branch, each claim verified against the code. A release never ships with known doc drift; if a fix truly cannot land now, stop and ask the user.
9. **Build and test, then the release review and checks.** The commands are in the `local-test` skill. Stop on any failure.
   ```bash
   dotnet build AmberIndex.slnx -c Release
   dotnet test --solution AmberIndex.slnx -c Release
   ```
   The test run is the rule for every commit (about 30 s); CI's full matrix runs on the PR into `main` (step 12).
   - **Independent review** (once per release, not per PR; `CLAUDE.md`, standing directives): the QA and security-auditor agents in parallel over everything since the last release (`git diff v<previous version>...HEAD`), then one fix round on this branch, each fix red first. This is the review `main` needs for anything touching the writer, the resolver, change events or the public API.
   - **Native AOT smoke**: the `dotnet publish` of `tests/AmberIndex.AotSmoke` finishes with zero IL2xxx/IL3xxx warnings and the binary prints `AOT smoke OK`.
   - **browser-wasm smoke**: the `dotnet publish` of `tests/AmberIndex.WasmSmoke` finishes with zero IL2xxx/IL3xxx warnings.
   - **Tool package check**: `pwsh eng/Test-ToolPackage.ps1` installs the `AmberIndex.Cli` tool from a local feed and runs it; it must print `Tool package smoke OK`. The Native AOT zips on all three systems are the release PR's `Binaries / ...` checks (step 12), the same workflow the release runs.
   - **Benchmark allocation gate** (T14.4.1): run the **Benchmarks** workflow (Actions > Benchmarks > Run workflow, about 15 minutes), or locally from the repository root the two commands in `benchmarks/README.md`, Regression check (about 10 minutes on a desktop: the 67 benchmarks take about 9, the check seconds). That run is the smallest that feeds the check: it covers the five classes `benchmarks/regression-baseline.json` records, and the check fails on any baseline benchmark the run lacks. It fails when a benchmark allocates more than 10% (plus 64 bytes) over the baseline or a per-frame read allocates at all; times are not compared. A failure is a regression to fix, or, for a change meant to cost more, a baseline to rewrite with `-Update` in that change. BenchmarkDotNet refuses to build while another copy of the benchmark project sits under the repository (an agent worktree in `.claude/worktrees`); use the workflow then.
   - **Unity smoke check** (F16.5): not a release step until it has run once (owner, 2026-12-01; `project_decisions.md`, Testing). What unblocks it: log in to the Unity Hub (Unity 2022.3.5f1 is installed), run `samples/Unity/SmokeProject`, record the results in `project_facts.md` (Unity), then add the step here ("when the `netstandard2.0` build changed since the last recorded run").
10. **Commit** with the `/commit` skill (message like `Release <version>`; no co-author or attribution trailer; no em dashes).
11. **Push and open the PR.**
    ```bash
    git push -u origin version/<version>
    gh pr create --base main --title "Release <version>" --body "<summary bullets: version bump, changelog section, doc fixes>"
    ```
    Summary bullets only: no test-plan section, no tool-attribution footer.
12. **Wait for PR CI.** `gh pr checks <pr> --watch`. Never merge on red; stop and report.
13. **Merge, when the user says so.** `gh pr merge <pr> --merge` (never `--auto` unless `main` has required checks). Then bring `main` back into `develop` (`git checkout develop && git pull && git merge main && git push`), so the release commit is on both branches.
14. **Wait for post-merge `main` CI**, then hand the publish to the owner. The workflow is **dispatch-only**; pushing a tag publishes nothing. Actions > Release > Run workflow, branch `main`, `version` = `<version>` exactly, or `gh workflow run release.yml --ref main -f version=<version>`. First its `Binaries` jobs (`.github/workflows/binaries.yml`) publish the editor and `amberindex` with Native AOT on Windows, Linux and macOS, run the `amberindex` binary, and zip each; only if all six pass does the `Release` job run. It fails unless the input equals `<Version>` in `Directory.Build.props` and it runs on `main`; it builds, runs the full suite, packs the four packages, runs the package checks (the tool check installs the packed `AmberIndex.Cli` and runs it), checks it has exactly the six zips (`AmberIndex.Editor-<version>-<rid>.zip`, `amberindex-<version>-<rid>.zip`) and writes `SHA256SUMS.txt`, attests the zips and the `AmberIndex.Cli` package (GitHub build provenance), logs in through Trusted Publishing, pushes every `.nupkg` (each `.snupkg` goes with it) with `--skip-duplicate`, and creates the GitHub Release and tag `v<version>` from the `CHANGELOG.md` section with the zips and `SHA256SUMS.txt` attached, marked prerelease when the version has a suffix. A re-run after a partial failure skips the packages already published and replaces the release's files with its own.
15. **Verify after release**: the four packages appear on nuget.org at `<version>` (indexing takes a few minutes); the GitHub Release `v<version>` exists with six zips and `SHA256SUMS.txt`; `gh attestation verify <one zip> --repo kaltinril/AmberIndex --signer-workflow kaltinril/AmberIndex/.github/workflows/release.yml --source-ref refs/heads/main` passes; a clean consumer project can `dotnet add package AmberIndex --version <version>` and load a token file; and `dotnet tool install -g AmberIndex.Cli --version <version>` installs a working `amberindex`.

## Edge cases

- **Dirty tree**: stop; ask the user to commit first. Never `git stash`.
- **Branch already exists**: ask before reusing or recreating it.
- **Empty `[Unreleased]`**: add the minimal entry.
- **Merge conflict**: stop; never force-push.
- **CI red**: stop at the wait step; do not merge.
- **Release workflow failed part way**: if code must change, fix it through a PR; otherwise re-run the workflow with the same version. A version already on nuget.org can never be replaced, only unlisted; a broken published package is fixed by the next version.
