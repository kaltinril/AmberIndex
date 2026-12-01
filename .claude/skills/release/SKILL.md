---
name: release
description: "Cut an AmberIndex release: bump the single centralized version, move CHANGELOG [Unreleased] into a dated section, audit and fix docs, build and test, commit, push, PR, wait for CI, merge only when told, then trigger the NuGet publish. Trigger on 'release', 'cut a release', 'bump version', 'prepare release', 'new version', or /release."
argument-hint: "<version> (e.g., 0.1.0)"
---

# Release

Automate the AmberIndex release from version bump through PR to the publish trigger.

> **Not usable yet.** No package, CI workflow or publish workflow exists. The packaging phase in `plan/master-plan.md` creates them, writes the human runbook `RELEASING.md`, and must update this skill to match (workflow file name, trigger, package list). Until then, stop and tell the user a release is not possible.

## Important

- Run git commands directly, without a `cd <path> &&` prefix (it breaks `Bash(git *)` permission matching).
- Each step that changes shared state (commit, push, PR, merge, publish) still needs the user's go-ahead per `CLAUDE.md`; invoking `/release` authorizes the commit, push and PR, but **merge only when the user says so**.

## Input

`$ARGUMENTS` is the version (e.g., `0.1.0`). If omitted, read the current `<Version>` from `Directory.Build.props` and ask the user for the new one.

**Choosing the bump** (0.y.z, pre-1.0):
- **MINOR** (`0.X.0`): a new consumer-facing capability (a newly resolved type, structural edits, a new package).
- **PATCH** (`0.X.Y`): fixes and maintenance only.
- **MAJOR** (`1.0.0`): a deliberate owner decision, not a numbering consequence.
- If a release doesn't fit one bucket, ask rather than guess.

## Steps

1. **Validate a clean tree.** `git status`; if dirty, warn and stop. Show the current `<Version>`. Then `git checkout main && git pull`.
2. **Branch.** `git checkout -b version/<version>`. If it exists, ask before reusing it.
3. **Bump the version.** Edit the single `<Version>` in `Directory.Build.props`. Never a csproj, never a `PackageVersion` item in `Directory.Packages.props`.
4. **Update `CHANGELOG.md`.** Move everything under `## [Unreleased]` into `## [<version>] - <YYYY-MM-DD>`, leave a fresh empty `## [Unreleased]`, and update the link references at the bottom if the file has them. If `[Unreleased]` was empty, add `- Version bump and documentation updates`.
5. **Ship the public API.** In each packable project with `PublicAPI.*.txt` files (today `src/AmberIndex/` and `src/AmberIndex.Reflection/`), move every line of `PublicAPI.Unshipped.txt` except the `#nullable enable` header to the end of `PublicAPI.Shipped.txt`, leaving `PublicAPI.Unshipped.txt` as just the header (T01.3.5; `RS0016`/`RS0017` keep both files in sync with the code). Then set `<PackageValidationBaselineVersion>` in that csproj to the previous version shipped on nuget.org (F16.2); skip it only for the very first release, which has no baseline.
6. **Update `RELEASING.md`** version examples, once that file exists. Also check that `AmberIndex-icon.png` (the NuGet icon, 128x128) still matches `AmberIndex-icon.svg`: if the SVG changed since the PNG was rendered, re-render it with headless Chrome (an HTML page holding the SVG as a 128px `<img>`, then `chrome --headless=new --disable-gpu --hide-scrollbars --default-background-color=00000000 --window-size=128,128 --screenshot=<repo>\AmberIndex-icon.png <page>`) and commit it with the release.
7. **Docs audit, then FIX every finding before the release commit.** Spawn a read-only Explore agent to audit against the actual code:
   - Public XML doc comments: every public member has an accurate `<summary>`; nothing shipped says "not yet implemented"; members say whether they throw or report a `TokenError`.
   - `README.md`: the status line, the DTCG coverage table, the platforms list and the examples match the code; remove "planned" wording for what has shipped.
   - Package metadata: each packable csproj's `<Description>` and `<PackageTags>`.
   - `plan/master-plan.md` rows vs each phase doc's own status line; Complete phases sit in `plan/done/`.
   - `project_facts.md` statements about the stack and feature state.
   Fix every gap on the release branch, each claim verified against the code. A release never ships with known doc drift; if a fix truly cannot land now, stop and ask the user.
8. **Build and test the full suite.**
   ```bash
   dotnet build AmberIndex.slnx -c Release
   dotnet test --solution AmberIndex.slnx -c Release --no-build
   ```
   Plus the Native AOT publish smoke test and the long mutation run (F13.3: `AMBERINDEX_MUTATION_ITERATIONS=1000000` over the `AmberIndex.Tests.Robustness` namespace on every target; both commands in `CLAUDE.md` → Build & Test). The normal suite runs only a few thousand mutated inputs per property; the long run is what keeps a crash or hang on hostile token files from shipping. A failure prints the seed, case and input: fix it with a red-first regression test before releasing. Stop on any failure.
   Plus the benchmark regression check (T14.4.1): run the **Benchmarks** workflow (Actions > Benchmarks > Run workflow, about 15 minutes), or locally the two commands in `benchmarks/README.md` → Regression check. It fails when a benchmark allocates more than 10% (plus 64 bytes) over `benchmarks/regression-baseline.json`, a per-frame read allocates at all, or a read's time ratio to a dictionary lookup grows past 1.5 times. A failure is a regression to fix, or, for a change meant to cost more, a baseline to rewrite with `-Update` in that change. Stop on any failure.
9. **Commit** with the `/commit` skill (message like `Release <version>`; no co-author or attribution trailer; no em dashes).
10. **Push and open the PR.**
   ```bash
   git push -u origin version/<version>
   gh pr create --title "Release <version>" --body "<summary bullets: version bump, changelog section, doc fixes>"
   ```
   Summary bullets only: no test-plan section, no tool-attribution footer.
11. **Wait for PR CI.** `gh pr checks <pr> --watch`. Never merge on red; stop and report.
12. **Merge, when the user says so.** `gh pr merge <pr> --merge` (never `--auto` unless `main` has required checks).
13. **Wait for post-merge `main` CI**, then tell the user how to trigger the publish workflow (defined by the packaging phase; nuget.org Trusted Publishing, no API key). State whether pushing a tag publishes or whether the workflow is dispatch-only; do not guess, read the workflow file.
14. **Verify after release**: the package appears on nuget.org at `<version>` and a clean consumer project can `dotnet add package AmberIndex --version <version>` and load a token file.

## Edge cases

- **Dirty tree**: stop; ask the user to commit first. Never `git stash`.
- **Branch already exists**: ask before reusing or recreating it.
- **Empty `[Unreleased]`**: add the minimal entry.
- **Merge conflict**: stop; never force-push.
- **CI red**: stop at the wait step; do not merge.
