# Project Rules

How to work on this project. One short rule per line. These OVERRIDE default behavior.

> The rules that must fire **without anyone opening a file** stay in [CLAUDE.md](CLAUDE.md) and are deliberately NOT repeated here: the purpose and its distinctions, security, the no-local-memory directive, handoff on pick-up, TDD, context management, the git workflow and commit conventions, the standing owner directives, and the C# coding conventions. Every rule has exactly one home.

## Never

- Never re-serialize a whole token file. Every write edits only the text it changes; a whole-file rewrite breaks the byte-identical round trip that other tools and people rely on.
- Never drop or normalize content the library does not understand (unknown `$type`, `$extensions`, unknown members, unresolved types); keep it as raw JSON and write it back unchanged.
- Never guess a token's type; a token with no resolvable `$type` is a `TokenError`.
- Never throw from a reload path for a problem in token content; report it as a `TokenError` and keep the last good value.
- Never add a dependency to the core package beyond the .NET base library (and `System.Text.Json` on `netstandard2.0`) without asking the owner first.
- Never add a package with a paid, non-commercial-only or split licence, and never copy code from a copyleft implementation (FnTools.DesignTokens is AGPL-3.0); see `project_decisions.md`.
- Never use reflection-based JSON serialization, a `JsonSerializerContext` or `System.Reflection.Emit` in the core; it breaks the trimming, Native AOT and Unity IL2CPP promise.
- Never resolve or special-case a non-standard `$type` (`boolean`, `string`, vendor types); keep it raw until the non-standard type extensions phase (Phase 18) is approved. Examples, samples and docs use official DTCG types only.
- Never add a `PackageVersion` **property** to a csproj; the version lives only in `Directory.Build.props`, and package versions only in `Directory.Packages.props`.
- Never "fix" the line endings, indentation or encoding of a test fixture. Fixtures are byte-exact inputs, protected by `-text` in `.gitattributes`; an editor or formatter that rewrites them invalidates the round-trip tests.
- Never destroy a background agent's uncommitted output; commit or copy out first, clean up last.

## Naming

- Default to **AmberIndex** (capital A, capital I) everywhere casing is a free choice: prose, headings, link text, PackageId, namespaces, assembly names.
- Use a lowercase spelling only where an external identifier is genuinely spelled that way (a URL path, a GitHub repo name if it differs).
- Never mass-lowercase brand or display text to "match" a repo or folder name.
- Public type names follow the design doc (`TokenDocument`, `TokenSet`, `TokenHandle<T>`, `TokenError`, `TokenFileWatcher`); renaming one is a decision for `project_decisions.md`, not a refactor.

## Writing Code

- Follow existing patterns: check 2-3 nearby files before writing new code.
- Read the relevant section of `design-token-library.md` before adding or changing a public type or member.
- Comments carry INVARIANTS the code cannot show: load-bearing constraints, keep-in-sync obligations, why a dead-looking entry stays, measured "don't undo this" facts.
- Comments are NOT chronicles: no dated readings, no "was X, became Y", no phase-supersession trails, no reviewer-facing justification. State the constraint in the present tense and stop.
- Never hardcode credentials; use environment variables.
- Read code, not git history, when debugging.
- Search actual identifiers, not guesses.
- Use WebFetch, not curl, for web research.
- Check spec behavior against the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) text first and [Terrazzo](https://github.com/terrazzoapp/terrazzo) second; record the answer in `project_facts.md` when it was not obvious.
- Keep the public API usable from every target (`netstandard2.0`, `net10.0`); a member that only exists on some targets is a decision, not an accident.

## Testing

- The test suite pins behavior other tools and people depend on, so it carries the most weight in review.
- Every behavior has a unit test; a behavior without one is not done.
- Every fixed bug earns a permanent regression test (red first, per the TDD rule in `CLAUDE.md`) so it can never silently return.
- **Categories and folders.** Core tests live in `tests/AmberIndex.Tests/<Category>/`, namespace `AmberIndex.Tests.<Category>`: `RoundTrip/` (load, use, save with no edits), `Edits/` (before and after pairs), `Resolution/` (aliases, `$ref`, `$extends`, `$type` inheritance, layers, resolved values), `Errors/` (one test per `TokenErrorKind`), `Events/` (handles, reload, layer switches, change events, watcher), `Platform/` (target assets, culture, line endings, `#if NET` paths, the `net48` host), `Conformance/` (the vendored DTCG test suite, driven by its manifests), `Numbers/` (golden parse and format tables, seeded differential tests), `Docs/` (the docs site's article snippets: each snippet is a `#region` of a test that runs it and checks what the article says, and the article includes the region, so no snippet is pasted text; the example token files live in `docs/articles/examples/`, embedded under their own prefix, outside the fixture corpus), `Robustness/` (seeded mutation tests: every parser fed mutated corpus and synthetic inputs never throws, answers the same twice, stays within its work budget and agrees with an independent route). Mapping and generator tests (Phases 05, 06, 09) live in `tests/AmberIndex.Generators.Tests/`. The reflection package's tests (Phase 20) live in `tests/AmberIndex.Reflection.Tests/` (`net10.0` and the `net48` host): its model types mirror the Phase 05 and 06 generator test types and are compiled by the in-repo generator, so each test runs the generated code and the reflection route on the same type and compares them; a generator test type added in `tests/AmberIndex.Generators.Tests/` gets its mirror there. Its `Docs/` folder holds the snippets of the docs site's mapping article, which need the generator and the reflection package, by the same region rule as the core `Docs/` folder. Editor unit tests (the editor core's view models, Phases 04, 11, 19) live in `tests/AmberIndex.Editor.Core.Tests/`, `net10.0` only like the editor core, in `AmberIndex.slnx` so the full `dotnet test` runs them; they never open a window or touch the disk (the head's `IFileAccess` is faked), except the `[Trait("Category","Integration")]` tests of `InPlaceFileWriter`, which save real files in a temporary folder and skip, saying why, what the OS or account cannot set up (a symbolic link without the privilege). Editor app code that uses only the base library (the desktop head's `GameLoopSynchronizationContext`) is tested there too, its source file compiled in by a `<Compile Include Link>`, because referencing an `apps/` project would bring KNI and Gum into `AmberIndex.slnx`. A file that predates this layout moves into its folder when next edited.
- Plan tasks name their category with these words: round trip, edit before/after, resolution, error kinds, change events, platforms, conformance, numbers, robustness, mapping, editor unit tests.
- Shared helpers live in `Support/` (`Fixture.cs` reads the embedded fixtures; the seeded random generator goes there too).
- Test classes are `sealed`, named `<Subject>Tests` (`AliasResolutionTests`), one per file; methods are underscore-separated sentences stating the behavior (`Every_embedded_fixture_matches_its_recorded_sha256`).
- **Fixtures** live in `tests/AmberIndex.Tests/Fixtures/`, are embedded automatically, and are named for the shape they test (`number-crlf-4space-bom-no-final-newline.tokens.json`). Edit pairs are `Fixtures/Edits/<name>.before.tokens.json` and `<name>.after.tokens.json`; golden number tables go in `Fixtures/Numbers/`; each vendored third-party set has its own folder (`Fixtures/dtcg-test-suite/`, `Fixtures/terrazzo/`) whose `README.md` records source, commit and licence. The corpus plan is `plan/done/phase-01-appendix/corpus-plan.md`.
- **Corpus-drift guard:** every non-vendored fixture's SHA-256 is in `Fixtures/fixtures.sha256` and `RoundTrip/CorpusDriftTests.cs` fails, naming the fixture, on any changed, missing or unlisted one. A new fixture is recorded with `pwsh eng/Update-FixtureManifest.ps1` and committed with the manifest; never hand-edit the manifest, and never pass `-AcceptChanges` to silence a fixture you did not mean to change.
- An exact allocation test (zero bytes, or a tight bound) measures through `Support/Allocation.Least`, which runs the whole measured action once to warm and keeps the least of up to three measured runs, never a single loop after one warm-up call: tiered compilation (on-stack replacement, call-counting stubs) can allocate on the test thread during the first runs of a loop and makes such a test flaky.
- Randomized tests are seeded from a fixed seed list and print the seed and inputs on failure; they never use an unseeded or time-based source.
- **Mutation tests** go through `Support/MutationHarness.cs` and `Support/Mutator.cs`: each case draws from its own seed, so a failure names the seed and case and replays alone. Every new parser or loader entry point gets one, with at least one independent route to compare against (a second API, a rewrite by another writer, an oracle), and each test asserts it was not vacuous (enough inputs accepted and rejected, every route actually compared). A test drawing from the fixture corpus sets that floor as a share of what its drawn cases hold, counted per case, never per token or against the case count alone: adding a fixture changes which files the fixed seeds pick, and one large file outweighs every other case in tokens. Prove the floor with a mutation that makes the route vacuous. The normal suite runs `MutationHarness.Seeds` at a few thousand cases; the long run (`AMBERINDEX_MUTATION_ITERATIONS`, command in `CLAUDE.md`) is optional and on demand, only after a change to the in-place writer or the incremental patch path (`TokenSet` TryPatch, `TokenDocument` edits), at a modest count such as 20000.
- A test that cannot fail is worse than no test: a soft-skip or a check that reports PASS without actually running is indistinguishable from real coverage.
- Verify a gate FAILS, not just that it passes: reintroduce the condition, confirm the non-zero exit, then revert.
- Run the full `dotnet test`, not a filtered subset, when touching the reader, writer, resolver, layers, handles or events. CI's full run on the PR to `main` meets this bar; a local run checks work in progress and is not repeated before the PR.
- **Round trips:** every fixture in the corpus (varied indentation, CRLF and LF, key orders, number formats, `$extensions`) must load, be used (values read, resolved, listed, handles created) and save byte-identical with no edits; reading never changes what is saved. A new fixture shape found in the wild joins the corpus.
- **Edits:** each value and structural edit is a before and after pair asserting that only the expected text changed; compare whole files byte for byte, never a parsed view.
- **Resolution:** cover aliases, chains, `$ref`, `$extends`, `$type` inheritance, layer overrides and every `TokenError` kind, each with a test that asserts the error's path and kind, not just that an error exists.
- **Change events:** a reload or layer switch raises exactly the changed paths with correct old and new values, and nothing for unchanged values; assert the full set, not "contains".
- **Platforms:** tests run on `net10.0` and the `net48` `netstandard2.0` host, plus a Native AOT publish smoke test; a change that touches trimming or platform reach is not done until all of them pass.
- **Hostile-input self-check before handing work to review.** Token files are untrusted, and the same bug classes recur, so the author probes each new reader, resolver, writer or reload path for them before review, with a Robustness test that counts work or bounds allocation (never wall time): work quadratic in the input (repeated members, long chains, many pointers or `$extends` copies of one place); memory multiplied by repetition (a long name or path quoted per token or per finding, per-token copies of shared data, a parse repeated per reader instead of memoized per place); recursion proportional to input; a loop or wait that never ends on a cycle; results that depend on document order; an exception escaping load, reload, resolve or an edit; and, for anything shared across threads or layers, check-then-act races (two edits each passing a check the other invalidates).
- **One release-candidate branch per session (owner directive): all of a session's work lands on `develop`, and only `develop` goes to `main`.** A session starts `develop` fresh from `main`. A feature branch is based on, and merges from, `develop`, never `main`, and merges into `develop` locally (no feature PR) when its author's full `dotnet test` is green and the hostile-input self-check above is done; there is no per-feature review. GitHub workflows run only on PRs into `main` and pushes to `main`, so nothing on `develop` or a feature branch spends CI time. At the end of the session's work, one PR from `develop` to `main` runs the full validation suite (main's required checks) and merges when green; there is no per-PR review. The independent review the standing directives require for the writer, resolver, events and public API is one agent review per release (QA and security-auditor in parallel over everything since the last release, then one fix round), done on the release PR by the `/release` skill.
- **Who runs what.** CI runs the full suite on Windows, Linux and macOS, the `net48` host, the Native AOT and browser-wasm smokes and the docs build, so local runs are not repeated: CI's full run on the PR satisfies the full-suite bar, the author's local `dotnet test` (TDD needs it) checks work in progress and is not re-run before the PR, and the author runs the AOT, wasm or docfx steps locally only when the change touches trimming, platform reach or docs; a reviewer runs targeted probes, not the whole suite. Duplicate local runs compete for CPU on a shared machine and slow every agent.
- A corpus that cannot see a bug class proves nothing about it: when a bug escapes, widening the corpus is part of the fix, not a follow-up.
- An output-preserving optimization proves itself against a frozen copy of the code it replaced, kept in the test project as the oracle (`Reference*` / `*EquivalenceTests`), plus a mutation that turns it red. Never "optimize" the oracle.
- A test never rewrites a tracked file during a normal run: it compares and FAILS on drift, naming what moved and how to regenerate. After any test run, `git status` must be clean.
- Unit tests stay pure (no disk, no timers); tests that use a real file system watcher are tagged `[Trait("Category","Integration")]` and wait on a signal with a `CancellationToken` timeout, never a sleep.
- Assertions use Shouldly; never write `.Should()`. Two gotchas: string `ShouldContain`/`ShouldNotContain` default to **case-insensitive**, so pass `Case.Sensitive` explicitly on string receivers; and `ShouldBe(…, ignoreOrder: true)` compares with `Equals`, so reference types without value equality need `ShouldBeEquivalentTo`.

## Documentation and phases

- Don't document unsupported or scaffold features in user-facing docs until they work. Once a feature works but is incomplete, document it as clearly-labeled experimental rather than hiding it.
- Keep XML doc-comments on the public API accurate; they render into the API reference, so a stale "not yet implemented" ships to readers.
- Add the change to the `[Unreleased]` section of `CHANGELOG.md` in the same PR.
- Don't sprinkle counts or status numbers through docs. Record a number only when it is load-bearing.
- When auditing docs, verify every factual claim against the code, not against another doc.
- Plan conventions (phase, feature and task IDs, status values, template, archiving) are in [plan/README.md](plan/README.md); follow them exactly.
- Read [plan/master-plan.md](plan/master-plan.md) first for phase status; each phase's own doc is the detail.
- A phase status change updates its row in `plan/master-plan.md` in the same commit.
- A completed phase doc moves to `plan/done/` in the same commit, fixing relative links in the moved doc and in every referrer.
- Phase docs are lean specs, not logs or journals: status is ONE line, replaced rather than appended; no dated annotations, no commit SHAs, no "was X, now Y", no strikethrough.
- Keep `.claude/skills/`, `.claude/agents/` and `.claude/commands/` current when paths or conventions change.

## Working Style

- Problems found in upstream projects (Gum, KNI, System.Text.Json, the DTCG spec, Terrazzo and others) go into [upstream_outstanding_issues.md](upstream_outstanding_issues.md), never straight to the upstream tracker. Nothing in that file is reported upstream until the owner says so; a session that finds a new one adds an entry and tells the coordinator or the owner.
- Direct, no-fluff answers. The owner pushes back on assertions that aren't argued: give the reasoning, not the conclusion alone.
- Stay in scope: review, validate and doc requests don't authorize implementation; don't let prior-turn momentum widen a bounded task.
- Debug then ask: trace the path once and form a hypothesis; if the cause isn't clear, ask what the owner observes rather than re-running static analysis. Scope debug agents narrowly (one file, one theory).
- Surface decisions in chat with context and a recommendation in plain text before asking; don't bury the question inside a tool batch.
- **The owner does no reviews and no manual checks (owner directive, 2026-11-30).** Agents review and verify everything: code and plan reviews, acceptance checks marked "reviewed by the owner", manual runs, consumer spikes in other repos (in local scratch clones, never pushed) and Unity checks (with the locally installed Unity 2022.3.5f1). A plan item never waits on the owner for a review or a check; an agent does it and records that it did so under this directive. The only owner actions are those that need the owner's own accounts or credentials: publishing to nuget.org, and sending messages to other people (Victor, upstream trackers). A question the spec, the design doc and a defensible recommendation cannot settle is decided by the coordinator and recorded in `project_decisions.md` as a default, revisable later.
- Decide by recommendation; ask the owner only what truly needs the owner. When a question has a defensible recommendation consistent with the design doc and the spec, adopt it, record it in `project_decisions.md` and tell the owner in one line. Reserve owner questions for things only the owner (or Victor) can know or choose: business intent, a third party's agreement, irreversible or outward-facing actions. When questions do pile up, give the owner one consolidated list in a single message, then stop and wait.
- Number questions to the owner uniquely across the whole conversation: a new set either continues the numbering (the last set ended at 7, so the next starts at 8) or uses a letter prefix per set (A1, A2, then B1, B2). Never restart at 1, so the owner can answer "3" without ambiguity.
- Verify before asserting, and re-check a claim before carrying it forward: a fact copied from a previous session without re-checking is how stale information gets enshrined as truth.
- The owner's statements are fact: act on them rather than re-verifying. Only if something observed contradicts one, say so.
- Answer questions before making edits; a research question is not a build request.
- Don't overthink: match effort to task size; prefer a direct fix over an elaborate workflow.
- Parallel agents for independent tasks, but never on overlapping files (`CHANGELOG.md`, `project_facts.md`, the same source files); sequence those, or the second PR has to be redone.
- Size delegated work to one verifiable unit: one feature, one bug, one PR.
- Fix the defect class, not the reported instance: grep for sibling call sites and test the adjacent shapes in the same PR.
- Prove a requested feature on the requester's own inputs, not only on our fixtures: when a consumer (the AnimationEditor, Gum, FRB2) reports something, run their real token files through the change before calling it done.
- An issue is "ready for validation" only when nothing in it is left; a remainder "tracked elsewhere" is not done unless the owner re-scoped it explicitly.
- Performance is a first-class concern for per-frame reads: measure handle reads and `ApplyPendingChanges` with nothing pending before claiming they are cheap.

## Handoff: leave nothing that only you know

The next person or agent starts with CLAUDE.md and these three files and nothing else. Anything you know that they do not is lost work.

- **A check that cannot run under `dotnet test` must be registered somewhere it will be found**: a CI job, or a documented command plus a step in the `/release` skill. Adding the check is not finishing the work.
- **If a check is deliberately opt-in** (needs a specific OS, a workload, a publish), say so where it is registered, with the reason and the exact command.
- **Anything that must be refreshed at release time** goes into the `/release` skill (and the release runbook, once it exists) in the same PR that creates the need.
- **A new always-on obligation goes in CLAUDE.md, not in a phase doc.**
- **Before ending a work session, write what you learned into these three files.**
- **Changing a `ci.yml` job's name, or adding or removing a job or matrix leg, updates `main`'s required status checks in the same PR** (the list is in `project_facts.md`, Repo and git): a required check whose name no job reports blocks every PR forever, and a new job left off the list never gates a merge.
- **A handoff starts from a clean full run:** `dotnet test` finishes without a hang, and `git status` is clean afterwards.

## Maintaining the three source-of-truth files

- `project_facts.md`, `project_rules.md` and `project_decisions.md` are the only home for durable facts, rules and decisions. CLAUDE.md carries the prohibition on memory files that makes that true.
- Update them in the same commit as the change that alters them.
- Edit in place and delete entries that become false; never append changelogs or dated progress notes, since history lives in git.
- When a conversation surfaces a new durable fact, a correction to behavior, or a resolved choice, write it to the right file immediately without being asked.
- Facts state what is true; rules state how to work; decisions state what was chosen and why. An entry with no rejected alternative and no reason is a fact, not a decision.
- Favor what reading the code cannot tell you: a rationale, a gotcha, a constraint, a convention for where new code goes. Don't inventory what a directory listing or a grep would show.
