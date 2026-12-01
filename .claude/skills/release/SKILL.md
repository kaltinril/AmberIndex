---
name: release
description: "Cut an AmberIndex release: bump the single centralized version, move CHANGELOG [Unreleased] into a dated section, ship the public API files, audit and fix docs, run the release review and checks, commit, push, PR, wait for CI, merge only when told, then the owner runs the Release workflow that publishes to nuget.org. Trigger on 'release', 'cut a release', 'bump version', 'prepare release', 'new version', or /release."
argument-hint: "<version> (e.g., 0.1.0-preview.1)"
---

# Release

Automate the AmberIndex release from version bump through PR. Publishing is the **Release** workflow (`.github/workflows/release.yml`), which the owner runs by hand once the release PR is merged.

## Important

- Run git commands directly, without a `cd <path> &&` prefix (it breaks `Bash(git *)` permission matching).
- Each step that changes shared state (commit, push, PR, merge, publish) still needs the user's go-ahead per `CLAUDE.md`; invoking `/release` authorizes the commit, push and PR, but **merge only when the user says so**, and the publish is the owner's own workflow run.
- One release publishes every packable package at the one version: `AmberIndex`, `AmberIndex.Generators` and `AmberIndex.Reflection`.

## Input

`$ARGUMENTS` is the version (e.g., `0.1.0-preview.1`). If omitted, read the current `<Version>` from `Directory.Build.props` and ask the user for the new one.

**Choosing the version** (SemVer 2.0.0, `0.y.z` before 1.0; `project_decisions.md`, Packaging and versioning):
- **MINOR** (`0.X.0`): a breaking change, or a new consumer-facing capability (a newly resolved type, structural edits, a new package).
- **PATCH** (`0.X.Y`): fixes and maintenance only.
- **Prerelease**: a dotted, numbered label (`-preview.1`, `-preview.2`); the workflow marks the GitHub Release as a prerelease.
- **MAJOR** (`1.0.0`): a deliberate owner decision, not a numbering consequence.
- If a release doesn't fit one bucket, ask rather than guess.

## One-time owner setup (before the first release)

Check with the owner that these exist; the workflow cannot publish without the first two.

1. A **nuget.org account** with two-factor authentication on.
2. A **Trusted Publishing policy** on nuget.org (account menu > Trusted Publishing): repository owner `kaltinril`, repository `AmberIndex`, workflow file `release.yml`, and the environment `release` if the owner protects it (item 4). It lets the workflow exchange GitHub's OIDC token for a short-lived API key; no API key is stored anywhere.
3. The nuget.org user name that owns the policy (`Kaltinril`) is written in `release.yml`'s login step (`user:`); it is public, so no secret holds it. Change it there if the owning account changes.
4. Optional: protection rules on the **`release`** environment (Settings > Environments), for example a required reviewer. The workflow names that environment, so GitHub creates it, unprotected, on the first run if it does not exist.
5. Optional: an **`AmberIndex.*` package ID prefix reservation** on nuget.org (requested from the nuget.org team, see nuget.org's ID prefix reservation docs), so only the owner can publish under that prefix and the packages show as verified.

## Steps

1. **Validate a clean tree.** `git status`; if dirty, warn and stop. Show the current `<Version>`. Then `git checkout main && git pull`.
2. **Branch.** `git checkout -b version/<version>`. If it exists, ask before reusing it.
3. **Bump the version.** Edit the single `<Version>` in `Directory.Build.props`. Never a csproj, never a `PackageVersion` item in `Directory.Packages.props`.
4. **Update `CHANGELOG.md`.** Move everything under `## [Unreleased]` into `## [<version>] - <YYYY-MM-DD>`, leave a fresh empty `## [Unreleased]`, and update the link references at the bottom if the file has them. If `[Unreleased]` was empty, add `- Version bump and documentation updates`. The workflow publishes that section as the GitHub Release notes and fails if it is missing or empty.
5. **Ship the public API.** In `src/AmberIndex/` and `src/AmberIndex.Reflection/` (the projects with `PublicAPI.*.txt` files), move every line of `PublicAPI.Unshipped.txt` except the `#nullable enable` header to the end of `PublicAPI.Shipped.txt`, leaving `PublicAPI.Unshipped.txt` as just the header (T01.3.5; `RS0016`/`RS0017` keep both files in sync with the code).
6. **Set the package validation baseline** (F16.2): in each packable csproj with `EnablePackageValidation` (`src/AmberIndex/`, `src/AmberIndex.Reflection/`), set `<PackageValidationBaselineVersion>` to the previous version of that package on nuget.org. The first release (`0.1.0-preview.1`) has no baseline, so it skips this step; the release after it sets `0.1.0-preview.1`.
7. **Check the icon.** `AmberIndex-icon.png` (the NuGet icon, 128x128) must still match `AmberIndex-icon.svg`: if the SVG changed since the PNG was rendered, re-render it with headless Chrome (an HTML page holding the SVG as a 128px `<img>`, then `chrome --headless=new --disable-gpu --hide-scrollbars --default-background-color=00000000 --window-size=128,128 --screenshot=<repo>\AmberIndex-icon.png <page>`) and commit it with the release.
8. **Docs audit, then FIX every finding before the release commit.** Spawn a read-only Explore agent to audit against the actual code:
   - Public XML doc comments: every public member has an accurate `<summary>`; nothing shipped says "not yet implemented"; members say whether they throw or report a `TokenError`.
   - `README.md`, the package READMEs (`src/*/README.md`, shown on nuget.org) and `docs/articles/`: the status line, the DTCG coverage table, the platforms list, the install commands and the examples match the code; remove "planned" wording for what has shipped.
   - Package metadata: each packable csproj's `<Description>` and `<PackageTags>`, and `project_decisions.md`'s record of them.
   - `plan/master-plan.md` rows vs each phase doc's own status line; Complete phases sit in `plan/done/`.
   - `project_facts.md` statements about the stack and feature state.
   Fix every gap on the release branch, each claim verified against the code. A release never ships with known doc drift; if a fix truly cannot land now, stop and ask the user.
9. **Build, then the release review and checks.** The commands are in `CLAUDE.md` → Build & Test. Stop on any failure. Do not run the full suite locally: CI's full run on the release PR (step 12) meets the full-suite bar.
   ```bash
   dotnet build AmberIndex.slnx -c Release
   ```
   - **Independent review** (once per release, not per PR; `CLAUDE.md`, standing directives): the QA and security-auditor agents in parallel over everything since the last release (`git diff v<previous version>...HEAD`), then one fix round on this branch, each fix red first. This is the review `main` needs for anything touching the writer, the resolver, change events or the public API.
   - **Native AOT smoke**: the `dotnet publish` of `tests/AmberIndex.AotSmoke` finishes with zero IL2xxx/IL3xxx warnings and the binary prints `AOT smoke OK`.
   - **browser-wasm smoke**: the `dotnet publish` of `tests/AmberIndex.WasmSmoke` finishes with zero IL2xxx/IL3xxx warnings.
   - **Benchmark regression check** (T14.4.1): run the **Benchmarks** workflow (Actions > Benchmarks > Run workflow, about 15 minutes), or locally the two commands in `benchmarks/README.md` → Regression check. It fails when a benchmark allocates more than 10% (plus 64 bytes) over `benchmarks/regression-baseline.json`, a per-frame read allocates at all, or a read's time ratio to a dictionary lookup grows past 1.5 times. A failure is a regression to fix, or, for a change meant to cost more, a baseline to rewrite with `-Update` in that change.
   - **Unity smoke check** (F16.5, T16.5.3), **when the `netstandard2.0` build changed since the last recorded run** (code under `src/AmberIndex/`, the `System.Text.Json` version, or the generator's Unity build; the last run is recorded in `project_facts.md`, Unity; with no recorded run, it is due): the owner runs the manual procedure in `samples/Unity/README.md` (Unity Editor, Mono and IL2CPP players) and records the results in `project_facts.md`. Ask the owner whether it ran and passed; a failure stops the release, and skipping it is the owner's call, said out loud.
10. **Commit** with the `/commit` skill (message like `Release <version>`; no co-author or attribution trailer; no em dashes).
11. **Push and open the PR.**
    ```bash
    git push -u origin version/<version>
    gh pr create --base main --title "Release <version>" --body "<summary bullets: version bump, changelog section, doc fixes>"
    ```
    Summary bullets only: no test-plan section, no tool-attribution footer.
12. **Wait for PR CI.** `gh pr checks <pr> --watch`. Never merge on red; stop and report.
13. **Merge, when the user says so.** `gh pr merge <pr> --merge` (never `--auto` unless `main` has required checks).
14. **Wait for post-merge `main` CI**, then hand the publish to the owner. The workflow is **dispatch-only**; pushing a tag publishes nothing. Actions > Release > Run workflow, branch `main`, `version` = `<version>` exactly, or `gh workflow run release.yml --ref main -f version=<version>`. It fails unless the input equals `<Version>` in `Directory.Build.props` and it runs on `main`; it builds, runs the full suite, packs the three packages, runs the package checks, logs in through Trusted Publishing, pushes every `.nupkg` (each `.snupkg` goes with it) with `--skip-duplicate`, and creates the GitHub Release and tag `v<version>` from the `CHANGELOG.md` section, marked prerelease when the version has a suffix. A re-run after a partial failure skips what was already published.
15. **Verify after release**: the three packages appear on nuget.org at `<version>` (indexing takes a few minutes), the GitHub Release `v<version>` exists, and a clean consumer project can `dotnet add package AmberIndex --version <version>` and load a token file. After the **first** release, the next release sets `PackageValidationBaselineVersion` (step 6); say so to the owner.

## Edge cases

- **Dirty tree**: stop; ask the user to commit first. Never `git stash`.
- **Branch already exists**: ask before reusing or recreating it.
- **Empty `[Unreleased]`**: add the minimal entry.
- **Merge conflict**: stop; never force-push.
- **CI red**: stop at the wait step; do not merge.
- **Release workflow failed part way**: if code must change, fix it through a PR; otherwise re-run the workflow with the same version. A version already on nuget.org can never be replaced, only unlisted; a broken published package is fixed by the next version.
