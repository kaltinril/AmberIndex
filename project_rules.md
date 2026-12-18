# Project Rules

How to work on this project. One short rule per line. These OVERRIDE default behavior.

> Rules that must fire **before anyone opens a file** live in [CLAUDE.md](CLAUDE.md) only (purpose, security, no local memory, handoff on pick-up, test before commit, the TDD summary, git and commit conventions, standing directives, short coding conventions). Every rule has one home.

## Never

- Never re-serialize a whole token file; a write edits only the text it changes.
- Never drop or normalize content the library does not understand; keep it as raw JSON and write it back unchanged.
- Never guess a token's type; no resolvable `$type` is a `TokenError`.
- Never throw from a reload path for token content; report a `TokenError`, keep the last good value.
- Never add a core dependency beyond the .NET base library (and `System.Text.Json` on `netstandard2.0`) without asking the owner.
- Never add a paid, non-commercial-only or split-licence package; never copy copyleft code (FnTools.DesignTokens is AGPL-3.0).
- Never resolve or special-case a non-standard `$type` (`boolean`, `string`, vendor types) before Phase 18 is approved; examples and docs use official types only.
- Never put a `PackageVersion` property in a csproj: the version lives in `Directory.Build.props`, package versions in `Directory.Packages.props`.
- Never "fix" a fixture's line endings, indentation or encoding; fixtures are byte-exact (`-text` in `.gitattributes`).

## Naming

- **AmberIndex** (capital A, capital I) wherever casing is free; lowercase only where an external identifier is spelled so. Never mass-lowercase display text to match a folder name.
- Public type names follow the design doc (`TokenDocument`, `TokenSet`, `TokenHandle<T>`, `TokenError`, `TokenFileWatcher`); a rename is a decision for `project_decisions.md`.

## Writing Code

- Check 2-3 nearby files for patterns, and the design doc's section before changing a public type or member.
- Comments state invariants the code cannot show, in the present tense; no chronicles (dates, "was X, became Y", phase trails, reviewer justification).
- No hardcoded credentials. Debug from the code, not git history. Search real identifiers. WebFetch, not curl.
- Spec questions: the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) first, [Terrazzo](https://github.com/terrazzoapp/terrazzo) second; record a non-obvious answer in `project_facts.md`.
- The public API is the same on every target (a target-only member is a decision). Library code uses a modern `LangVersion` everywhere; only generator output must compile at the consumer's version (C# 9 in Unity).
- Guard APIs `netstandard2.0` lacks with `#if NET` or an internal polyfill (`src/AmberIndex/Polyfills/`, `#if !NET`); both builds behave the same, proven on the `net48` host.
- Exceptions are programmer errors only (a handle for a missing path, a null argument); token content never throws.
- Accessors follow .NET type names (`GetSingle`, `GetDouble`, `GetInt32`); `GetBoolean`/`GetString` wait for Phase 18.
- Paths use `Path.Combine`, never `\`.

## Testing

- Every behavior has a unit test; every fixed bug a permanent regression test, red first.
- **TDD.** Red: run the new test against the unmodified code and confirm it fails for the expected reason (assert the actual wrong value); a test only ever seen green is unverified. Green: the minimal change, same test. Refactor on that net. A fix written before its test: `git diff -- <file> > fix.patch`, `git checkout HEAD -- <file>`, red, `git apply fix.patch`, green. Never `git stash` for it.
- **Before every commit: `dotnet test --solution AmberIndex.slnx` (about 30 s)**, the full run, never a filtered subset, for the reader, writer, resolver, layers, handles or events. CI's full matrix runs on the PR into `main`; a PR into `develop` gets one build-and-test job.
- Also due locally (commands: the `local-test` skill): trimming or platform-reach changes need the Native AOT smoke (zero IL2xxx/IL3xxx, prints `AOT smoke OK`; never `-p:PublishAot=true` on the command line, NETSDK1207) and the browser-wasm smoke; core package references the dependency check; the generator package the generator package check; `docs/` the docfx build; `tools/AmberIndex.Cli` its win-x64 Native AOT publish (zero IL2xxx/IL3xxx), one run of the binary on a token file and the tool package check (`eng/Test-ToolPackage.ps1`); `apps/` or `src/AmberIndex.Editor.Core` the editor checks (the wasm-tools workload installed, then the apps solution build and its headless tests, `dotnet test --solution apps/AmberIndex.Editor.slnx`; the win-x64 Native AOT publish through `apps/aot-warning-gate.sh`; an off-screen `--snapshot` looked at in both themes, and after a visible UI change the snapshot tests' PNGs (their variables are in the `local-test` skill) and their Linux baselines updated in the same PR (a frame that differs, or has no baseline, fails `editor.yml`); and for the shared UI or the browser head the web publish, served from a subfolder and opened in a browser, then the browser smoke, `node eng/editor-web-smoke.mjs`), because `editor.yml`, `docs.yml` and the binaries workflow run only on PRs into `main`.
- Unity is a manual smoke (`samples/Unity/SmokeProject`) that has not run (`project_facts.md`, Unity); never claim Unity verified before it has; restore the `/release` Unity step once it has run once.
- **Layout.** Core tests: `tests/AmberIndex.Tests/<Category>/`, namespace `AmberIndex.Tests.<Category>`; plan tasks name the category (round trip, edit before/after, resolution, error kinds, change events, platforms, conformance, numbers, robustness, mapping, editor unit tests). Generator and mapping tests: `tests/AmberIndex.Generators.Tests/`. Reflection: `tests/AmberIndex.Reflection.Tests/`, whose model types mirror the generator test types so each test compares both routes; a new generator test type gets its mirror. Editor core: `tests/AmberIndex.Editor.Core.Tests/` (`net10.0`, in the solution); no window, no disk except the Integration-tagged tests (`InPlaceFileWriter`, which skip with a reason when the OS cannot set a case up, the file-system file access and the external file watcher); app code needing only the base library is compiled in by `<Compile Include Link>`, never by referencing `apps/`. Editor UI: `apps/AmberIndex.Editor.Tests/` (in `apps/AmberIndex.Editor.slnx`, never `AmberIndex.slnx`), headless through Avalonia.Headless's session called directly (`Support/Headless.cs`), never `Avalonia.Headless.XUnit`; in-memory file access, no display, no disk. CLI: `tests/AmberIndex.Cli.Tests/`, end to end through `CliApp.Run` on in-memory files, never the disk; every output `docs/articles/cli.md` shows is asserted in `CliArticleTests`. Helpers: `Support/`. A file predating this layout moves when next edited.
- **Docs snippets** are `#region`s of tests (`Docs/` in the core tests; the mapping article's in `tests/AmberIndex.Reflection.Tests/Docs/`) that run them and check what the article says; the article includes the region. Example files: `docs/articles/examples/`, embedded under their own prefix, outside the corpus.
- Test classes are `sealed`, `<Subject>Tests`, one per file; methods are underscore sentences (`Every_embedded_fixture_matches_its_recorded_sha256`).
- **Fixtures**: `tests/AmberIndex.Tests/Fixtures/`, embedded automatically, named for the shape tested; edit pairs `Fixtures/Edits/<name>.before.tokens.json` and `.after.tokens.json`; number tables `Fixtures/Numbers/`; each vendored set in its own folder with a `README.md` (source, commit, licence). Corpus plan: `plan/done/phase-01-appendix/corpus-plan.md`.
- **Corpus-drift guard**: `Fixtures/fixtures.sha256` lists every non-vendored fixture; `RoundTrip/CorpusDriftTests.cs` fails, naming it, on a changed, missing or unlisted one. Record a new fixture with `pwsh eng/Update-FixtureManifest.ps1`, commit the manifest with it; never hand-edit it or pass `-AcceptChanges` to silence an unintended change.
- Exact allocation tests measure through `Support/Allocation.Least` (warm once, least of up to three runs), never one loop after one warm-up: tiered compilation allocates during a loop's first runs.
- Randomized tests draw from a fixed seed list and print the seed and inputs on failure; never an unseeded or time-based source.
- **Mutation tests** use `Support/MutationHarness.cs` and `Support/Mutator.cs` (a seed per case; a failure replays alone). Every new parser or loader entry point gets one, with an independent route to compare and a non-vacuity assertion; a corpus floor is a share of what the drawn cases hold, per case, never per token or by case count, proved by a mutation that makes the route vacuous. The long run (`AMBERINDEX_MUTATION_ITERATIONS`, about 20000) is optional, after an in-place writer or incremental patch change.
- A test that cannot fail is worse than none: no soft skips, no PASS without running. Verify a gate FAILS: reintroduce the condition, see the non-zero exit, revert.
- **Round trips:** every corpus fixture loads, is used (read, resolved, listed, handles) and saves byte-identical; a new shape found in the wild joins the corpus. **Edits:** before and after pairs compared byte for byte. **Resolution:** aliases, chains, `$ref`, `$extends`, `$type` inheritance, layers and every `TokenError` kind, asserting path and kind. **Change events:** exactly the changed paths with old and new values; assert the full set. **Platforms:** `net10.0`, the `net48` host, the AOT smoke.
- **Hostile-input self-check before review**, with a Robustness test counting work or bounding allocation (never wall time): quadratic work (repeated members, long chains, many pointers or `$extends` copies of one place); memory multiplied by repetition (a name quoted per finding, per-token copies, a parse per reader); recursion proportional to input; a loop that never ends on a cycle; order-dependent results; an exception escaping load, reload, resolve or edit; check-then-act races on anything shared.
- A corpus that cannot see a bug class proves nothing: widening it is part of the fix.
- An output-preserving optimization is proved against a frozen copy of the replaced code kept as the oracle (`Reference*` / `*EquivalenceTests`) plus a mutation that turns it red; never "optimize" the oracle.
- A test never rewrites a tracked file; it FAILS on drift, naming what moved and how to regenerate. `git status` is clean after any run.
- Unit tests are pure (no disk, no timers); real watcher tests are `[Trait("Category","Integration")]` and wait on a signal with a `CancellationToken` timeout, never a sleep.
- Shouldly only, never `.Should()`. String `ShouldContain`/`ShouldNotContain` are case-insensitive by default: pass `Case.Sensitive`. `ShouldBe(..., ignoreOrder: true)` uses `Equals`: reference types without value equality need `ShouldBeEquivalentTo`.

## Documentation and phases

- Document nothing that does not work; a working but incomplete feature is labeled experimental, not hidden. Public XML doc comments stay accurate; they ship in the API reference.
- `CHANGELOG.md` `[Unreleased]` in the same PR. No counts or status numbers unless load-bearing. Audit docs against the code, not other docs.
- Plan conventions are [plan/README.md](plan/README.md); follow them exactly, and read [plan/master-plan.md](plan/master-plan.md) first for status. A status change updates the master-plan row in the same commit; a Complete phase moves to `plan/done/` in that commit, links fixed in the moved doc and every referrer. Phase docs are lean specs: one status line, replaced; no dates, SHAs, "was X, now Y" or strikethrough.
- Keep `.claude/skills/`, `agents/` and `commands/` current when paths or conventions change.

## Working Style

- Upstream problems (Avalonia, KNI, System.Text.Json, the spec, Terrazzo) go into [upstream_outstanding_issues.md](upstream_outstanding_issues.md), never to the upstream tracker until the owner says so; add the entry and tell the owner.
- Direct answers with the reasoning. Stay in scope: review, validate and doc requests do not authorize implementation; momentum never widens a bounded task. Answer questions before editing. Match effort to the task.
- Debug then ask: one trace, one hypothesis; if unclear, ask what the owner observes. Debug agents get one file and one theory.
- Surface a decision in chat with context and a recommendation before asking; never inside a tool batch.
- Decide by recommendation; ask the owner only what needs the owner. A defensible recommendation consistent with the design doc and the spec is adopted, recorded in `project_decisions.md` and told to the owner in one line. Owner questions: business intent, a third party's agreement, irreversible or outward-facing actions, and what the spec and the design doc leave open. Pile-ups go as one consolidated list, then stop and wait.
- Number owner questions uniquely across the whole conversation (continue the last number, or a letter prefix per set); never restart at 1.
- Verify before asserting; re-check a claim before carrying it forward. The owner's statements are fact; speak up only when an observation contradicts one.
- Parallel agents only on disjoint files; `CHANGELOG.md`, `project_facts.md` and shared sources are sequenced. One delegated unit: one feature, one bug, one PR.
- A worktree whose commits are already in `develop` or `main` is removed without asking, together with its residue branch, once `git merge-base --is-ancestor` confirms the merge (owner directive, 2026-12-01). One with unmerged commits or uncommitted output stays until the owner says. Stray worktrees under `.claude/worktrees` also break the benchmark run: BenchmarkDotNet refuses duplicate project names.
- Fix the defect class: grep sibling call sites and test adjacent shapes in the same PR.
- Prove a consumer-requested feature on the consumer's real token files before calling it done.
- "Ready for validation" means nothing is left; a remainder "tracked elsewhere" is not done unless the owner re-scoped it.
- Per-frame performance is first-class: measure handle reads and idle `ApplyPendingChanges` before calling them cheap.

## Handoff: leave nothing that only you know

The next person starts with CLAUDE.md and these three files and nothing else.

- A check that cannot run under `dotnet test` is registered where it will be found: a CI job, or a documented command plus a `/release` step; adding the check is not finishing the work. An opt-in check says so where it is registered, with the reason and the exact command.
- A release-time chore goes into `/release` in the PR that creates it. A new always-on obligation goes in CLAUDE.md or here, never in a phase doc.
- Renaming, adding or removing a `ci.yml` or `binaries.yml` job or matrix leg updates `main`'s required checks in the same PR (list in `project_facts.md`, Repo and git): a required check nobody reports blocks every PR; a job off the list gates nothing.
- Write what you learned into the three files before the session ends. A handoff starts from a clean run: `dotnet test` without a hang, a clean `git status`.

## Maintaining the three source-of-truth files

- The only home for durable facts, rules and decisions; updated in the change's commit, edited in place, never appended with dated notes.
- Write a new durable fact, correction or resolved choice immediately, unasked. Facts say what is true, rules how to work, decisions what was chosen and why (no rejected alternative and no reason means a fact).
- Record what the code cannot tell (rationale, gotcha, constraint, where new code goes); never inventory what a listing or grep shows.
