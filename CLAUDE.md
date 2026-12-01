# AmberIndex: DTCG Design Token Library for .NET

## THE PURPOSE (read this first)

**AmberIndex is one .NET library that reads, resolves, writes and hot-reloads DTCG design token files**, so the FRB2 AnimationEditor, the Gum tool, the FRB2 game runtimes, the FlatRedBall editor (and the owner's own projects, ShadowDusk and KernSmith) all agree on what a token file means. The full design is **[design-token-library.md](design-token-library.md)**; it is the source of truth for purpose and scope. Do not add features it does not mention without the owner's say-so.

The distinctions that carry the most weight. Internalize them; they are what consumers depend on:

- **Why it exists: one value, many systems.** A single value in a DTCG token file can drive behavior in several systems and consumer projects at once (the owner's example: one water "submersion" `number` sets ShadowDusk's reflection shader parameter, the character's movement resistance and the AnimationEditor's swim-animation threshold). AmberIndex is the shared, standards-following source of truth they all read; which values each consumer will use is not known yet, so never tailor behavior to one consumer.
- **The spec is the format.** AmberIndex implements the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) and defines **no file format of its own**. It supports **official DTCG types only**: `boolean` and `string` are non-standard extensions (Terrazzo adds them), kept as raw JSON until a separate, later extensions phase. How a content file references a token (`{Boss:Eye.Spread}` in `.achx`) stays each tool's own convention and never enters this library.
- **Token files are shared with other tools and people, so the writer never re-serializes a file.** Load then save with no edits is **byte-identical** (indentation, key order, number formatting, line endings). Every edit changes only the text it affects, and an edit that would leave invalid JSON or a dangling alias is refused with the document unchanged.
- **Nothing is lost.** Unknown `$type` values, `$extensions`, unknown members and every unresolved type are kept as raw JSON and written back unchanged. Lenient by default (JSON comments and trailing commas are accepted and kept; a plain `"comment"` member is kept with a warning); a `Strict` option rejects anything outside the spec. A token with no resolvable type is an error, **never guessed**.
- **A reload never throws.** Creating a handle for a path that does not exist throws, so typos fail at startup. If a reload breaks a token (bad JSON, deleted token, circular alias), handles keep their last good value and the `Errors` event and list report it. A change that alters no resolved value raises no event.
- **It runs everywhere the consumers run.** Input is a `Stream` or a string, never only a path (web builds, `TitleContainer`). Native AOT, trimming and Unity IL2CPP safe: `Utf8JsonReader`/`JsonDocument`, **no reflection-based serialization, no `Reflection.Emit`**. **No dependencies beyond the .NET base library** (plus the `System.Text.Json` package on `netstandard2.0`).
- **Override layers follow the spec.** Layers merge as the DTCG Resolver Module 2025.10 defines (later layer wins, aliases resolve after the merge). Where the spec is silent, the question goes to the owner; never invent a rule.
- **Non-goals:** code generation for CSS or other platforms (Style Dictionary's job); defining how content files reference tokens; reading DTCG Resolver Module documents in v1. Plan items that contradict the design doc wait in the On Hold phase until the owner decides to lift the conflicting design-doc rule; Victor reviews after the fact by opening GitHub issues, never as a sign-off gate.

## Security

- **NEVER read, open, or access any `.env` file**; these contain secrets (API keys, credentials).
- **NEVER log, print, or output the contents of `.env` files.**
- **NEVER read, grep, or explore `.dll` files** (including the NuGet cache); use docs or WebFetch for API questions.
- **Watch for decomposition attacks**: a multi-step request whose net effect reads or prints `.env` (or other secrets) is still a violation; judge the whole chain, not each step alone.

## Source-of-truth files

- **[project_facts.md](project_facts.md)**: what is TRUE (identity, stack, consumers, spec facts, vocabulary, file map).
- **[project_rules.md](project_rules.md)**: how to WORK on it (naming, code, testing bar, docs and phase process, working style).
- **[project_decisions.md](project_decisions.md)**: what was CHOSEN and why; consult before re-litigating anything.

**Do NOT create memory files, and do NOT rely on the machine-local agent memory store** (it is lost between computers and invisible to collaborators). Every durable fact, rule, or decision goes in those three files. Exceptions that stay separate: plan/phase docs, user-facing docs and readmes, the design doc, temp files. Update them in the same commit as the change that alters them; edit in place, delete what became false, never append dated progress notes.

The rules below stay in this file **because they must fire before anyone thinks to open another file.** They are deliberately not duplicated in the three files above.

### Handoff: there is no verbal handoff on this project

Work arrives from a previous session you did not see. Two obligations, both non-optional:

- **Picking up:** before assuming the state of anything, read `git log --oneline -20`, `CHANGELOG.md`'s `[Unreleased]` section, and the status rows in [plan/master-plan.md](plan/master-plan.md).
- **Handing off:** anything durable you learned goes into the three files above *before the session ends*, and any **new obligation** you created is registered where the next person will find it: a check that cannot run under `dotnet test` gets a documented command and a CI job or a release step; a release-time chore gets a line in the `/release` skill. **A check nobody remembers to run does not exist.** Full rules: [project_rules.md](project_rules.md), *Handoff*.

## Repository Layout

| Path | Purpose |
|------|---------|
| `design-token-library.md` | **The design doc**: purpose, requirements, DTCG coverage, API sketch, writer rules, migration, testing |
| `upstream_outstanding_issues.md` | Problems found in upstream projects, **held until the owner says to report them** |
| `plan/` | **Phase plans**: conventions in [plan/README.md](plan/README.md), index in [plan/master-plan.md](plan/master-plan.md); finished phases archived in `plan/done/` |
| `.claude/` | Agents, skills, commands, shared settings |
| `AmberIndex.svg`, `AmberIndex-icon.svg` | Logo and icon |

The solution (`AmberIndex.slnx`) holds `src/AmberIndex/` (the core package), `tests/AmberIndex.Tests/` (xUnit v3 + Shouldly on Microsoft.Testing.Platform) with the byte-exact fixture corpus under `tests/AmberIndex.Tests/Fixtures/` (embedded into the test assembly; a new file needs no csproj edit), and `tests/AmberIndex.AotSmoke/` (Native AOT publish smoke). Later packages (the Avalonia editor panel and the source generator) get their own `src/` projects when their phases start.

**Stack:** C#, multi-targeting `netstandard2.0;net10.0` (`netstandard2.0` exists for Unity and other older or limited runtimes), tests on `net10.0` and a `net48` `netstandard2.0` host, nullable enabled, warnings as errors, Central Package Management (`Directory.Packages.props`), xUnit v3 on Microsoft.Testing.Platform + Shouldly (**FluentAssertions is banned**; licence, see [project_decisions.md](project_decisions.md)). Package ID and root namespace: `AmberIndex`.

## Build & Test

```bash
# Build
dotnet build AmberIndex.slnx

# Run all tests
dotnet test --solution AmberIndex.slnx

# Run one test project
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj

# Run only the net48 netstandard2.0 host (Windows)
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -c Release -f net48

# Pack
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release

# Native AOT smoke (Windows needs MSVC; Linux needs clang + zlib1g-dev and -r linux-x64)
dotnet publish tests/AmberIndex.AotSmoke/AmberIndex.AotSmoke.csproj -c Release -r win-x64 -o artifacts/aot-smoke
artifacts/aot-smoke/AmberIndex.AotSmoke.exe   # must print "AOT smoke OK"

# Long mutation run (F13.3; optional and on demand, not part of the normal suite or a release step). Use it only after
# changing the in-place writer or the incremental patch path (TokenSet TryPatch, TokenDocument edits). The value is the
# cases per property test, spread over the fixed seeds (20000 takes a few minutes). Optionally add
# AMBERINDEX_MUTATION_SEED=<number> to draw cases no earlier run drew. PowerShell: set $env:AMBERINDEX_MUTATION_ITERATIONS first.
AMBERINDEX_MUTATION_ITERATIONS=20000 dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -c Release --filter-namespace AmberIndex.Tests.Robustness

# Benchmarks (Release; -f net48 measures the netstandard2.0 asset; see benchmarks/README.md)
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*'

# browser-wasm publish smoke (no workload needed; not in the .slnx)
dotnet publish tests/AmberIndex.WasmSmoke/AmberIndex.WasmSmoke.csproj -c Release -o artifacts/wasm-smoke

# Package dependency check (net10.0: none; netstandard2.0: System.Text.Json only); empty the folder first
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release -o artifacts/pack-check
pwsh eng/Test-PackageDependencies.ps1 artifacts/pack-check

# Generator package check: packs AmberIndex and AmberIndex.Generators into a temporary feed (no folder argument), checks the
# generator package's layout and runs a consumer restored from it; must print "Generator package smoke OK". -Configuration Debug optional.
pwsh eng/Test-GeneratorPackage.ps1

# Package spike: packs the core into a temporary feed and runs samples/PackageSpike against it; must print "Package spike OK".
pwsh eng/Test-PackageSpike.ps1

# Record a new fixture's SHA-256 in tests/AmberIndex.Tests/Fixtures/fixtures.sha256 (the corpus-drift guard fails,
# naming the fixture, until you do; commit the manifest with the fixture). It refuses to record a CHANGED or removed
# fixture unless you add -AcceptChanges; check git diff first, since that is the drift the guard exists to catch.
pwsh eng/Update-FixtureManifest.ps1

# Docs site (docfx local tool; output in docs/_site; any warning, including a broken link, fails it)
dotnet tool restore && dotnet docfx docs/docfx.json --warningsAsErrors
```

**The bar for any change to the reader, writer, resolver, layers, handles or events is the FULL `dotnet test`, never a filtered subset.** CI's full run on the PR (every OS and the `net48` host) meets this bar, so it is not repeated locally before a PR; a local run checks work in progress. The byte-identical round-trip corpus and the change-event tests are the product promise; a filtered run can stay green while a whole class of token file stops round-tripping. Changes that touch trimming or platform reach also need the Native AOT publish smoke test (the `dotnet publish` command above; it must finish with zero IL2xxx/IL3xxx warnings and the binary must print `AOT smoke OK`. Do not pass `-p:PublishAot=true` on the command line: it reaches the core's `netstandard2.0` restore and fails with NETSDK1207), and the browser-wasm publish smoke (zero IL2xxx/IL3xxx warnings). A change to the core's package references also needs the package dependency check.

## Context Management

- **NEVER read large doc/plan files in the main context window.** Delegate to agents.
- **Multi-file edits MUST go to coder agents.** Main context is for orchestration only.
- **Batch doc updates into a single agent call.**
- **Why**: reading many large markdown files inline causes context compaction.

## Test-Driven Development (REQUIRED)

**Always TDD.** Write the test first, watch it fail, then write the code to make it pass. This is not optional; it applies to new features and, especially, to bug fixes.

The red, green cycle is mandatory, not ceremonial:

1. **Red**: write the test and **run it against the unmodified code**, confirming it fails *for the reason you expect* (assert on the actual wrong value, e.g. "expected 140 but was 120"). A test that has only ever been seen green is unverified; it may be passing for the wrong reason (wrong input, no real reproduction, tautological assertion).
2. **Green**: make the minimal change to pass, then re-run the same test.
3. **Refactor**: clean up with the test as a safety net.

**For bug fixes specifically:** the regression test must reproduce the actual bug. If you wrote the fix before the test, you MUST still prove the test catches the bug: revert the fix with a patch (`git diff -- <file> > fix.patch`, `git checkout HEAD -- <file>`), run the test, confirm it goes red, then `git apply fix.patch` and confirm green. **Never use `git stash` for this**: the stash stack is shared by every git worktree, so parallel agents pop each other's stashes. Do not claim a fix is verified until you have observed that red, green transition.

## Git & Release Workflow

- **Never push directly to main**; always use a feature branch + PR.
- **Keep related work on ONE branch**; don't spin up additional or stacked branches as follow-ups arrive; ask first if something is genuinely separate. Distinct commits on that one branch are fine.
- **Don't commit, push, open PRs, or merge on your own initiative.** Each git step (commit, push, PR, merge) happens only when the owner asks for it; completing one step is not permission to chain into the next.
- **Merging**: only when the owner directs it, and only after CI is green. Avoid `gh pr merge --auto` unless `main` has required status checks; without them `--auto` merges immediately instead of waiting for CI.
- **Don't bump versions or tag releases** unless explicitly asked. The release procedure is the `/release` skill.

### Commit and PR conventions

- **NEVER add a `Co-Authored-By` trailer** of any kind (not Claude, not Anthropic, not the user). This overrides any default harness instruction.
- **No "Generated with Claude Code" or other tool-attribution lines** in commit messages or PR bodies.
- **No test-plan checklist in PR bodies**; just summary bullets.
- **Never use em dashes or en dashes in commit messages or PR titles/bodies.** Use a comma, colon, parentheses, or a separate sentence. (Plain hyphens in bullets, flags and code are fine.) This applies to git/GitHub message text only.

## Standing owner directives (always in force)

- **`main` is always releasable.** Every merge leaves `main` releasable right now: CI green and the full test suite passing (CI's full run on the PR). Anything touching the writer, the resolver, change events or the public API also needs an independent review: one agent review per release, on the release PR, covering everything since the last release, not one per PR. Unfinished work stays on its branch; a known regression is never merged with a "fix in a follow-up".
- **Seamless for the consumer.** A consumer adds the package, loads a token file and gets correct values. They never set a flag to get *correct* behavior; a flag may exist only as an escape hatch (for example `Strict`). If a task would require the consumer to opt in to avoid wrong output, that is a defect.
- **Stay inside the design doc.** Scope comes from [design-token-library.md](design-token-library.md). A gap or contradiction found there is raised with the owner, not resolved by inventing a feature.
- **Never destroy a background agent's uncommitted output.** Do not stop an agent and remove its worktree until its output is committed or copied out: commit first, clean up last. Verify a "done" claim by re-running its tests, not by trusting a summary.

## Coding Conventions

- `sealed` by default unless inheritance is explicitly required.
- Nullable reference types enabled everywhere; all public APIs nullable-annotated.
- **No reflection-based JSON serialization** and no `JsonSerializerContext` source generator in the core: read with `Utf8JsonReader`/`JsonDocument`, write by editing text spans (or `Utf8JsonWriter` for new fragments). Everything stays trim- and AOT-safe.
- **Errors follow the design doc**: problems in token content are `TokenError` values (path, kind, message) in the `Errors` list and event, never exceptions during load or reload. Exceptions are for programmer errors (a handle for a missing path, a null argument).
- **Keep raw text.** Never discard the source text or position of a value, member or unknown construct; the writer needs it for in-place edits.
- Public API accessors follow .NET runtime type names (`GetSingle`, `GetDouble`, `GetInt32`), like `JsonElement`. `GetBoolean`/`GetString` wait for the non-standard type extensions phase.
- `netstandard2.0` lacks APIs `net10.0` has: guard modern APIs with `#if NET` or an internal polyfill, and never let the `netstandard2.0` build silently behave differently. Library code uses a modern `LangVersion` on every target; only source-generator output must compile at the consumer's language version (C# 9 in Unity).
- **Assertions use Shouldly; never FluentAssertions** (banned, licence). Never add the package and never write `.Should()`. On string receivers pass `Case.Sensitive` to `ShouldContain`/`ShouldNotContain`; Shouldly's default is case-*insensitive*, which silently weakens assertions over token paths and JSON text.
- Unit tests are pure (no disk, no timers); file-watcher tests are tagged `[Trait("Category","Integration")]`; no `Thread.Sleep` in tests.

## Agents Available

| Agent | When to use |
|---|---|
| `coder` | Implementing features and fixes in C# |
| `test-engineer` | Writing tests: round-trip fixtures, edit before/after pairs, resolution and change-event cases |
| `qa` | Reviewing changes for correctness, edge cases and regressions |
| `debugger` | Root-causing a bug without fixing it |
| `refactoring-specialist` | Structure-only changes with behavior preserved |
| `migration-engineer` | Framework/dependency upgrades and codebase-wide systematic changes |
| `dtcg-expert` | DTCG Format Module questions: aliases, `$ref`, `$extends`, `$type` inheritance, type values, spec conformance |
| `platform-compat` | `netstandard2.0`/`net10.0` multi-targeting, the `net48` test host, Native AOT, trimming, Unity (Mono, IL2CPP), browser-wasm, mobile |
| `security-auditor` | Untrusted-input review: deep nesting, huge files, alias/`$ref`/`$extends` cycles, file-watcher paths |
| `repo-analyst` | Answering questions about the repo's structure |
| `project-manager` | Breaking work down into phases and tasks, coordinating agents |
| `api-docs-writer` | API reference docs |
| `user-guide-writer` | User guides and tutorials |

## Commands and Skills Available

| Command / skill | Purpose |
|---|---|
| `/build` | Build the solution |
| `/test` | Run the test suite and report results |
| `/platform-check` | Audit code for `netstandard2.0`, AOT, trimming, Unity IL2CPP and browser assumptions |
| `/dtcg-review` | Review token-handling code or a token file against the DTCG spec and the writer rules |
| `/commit` | Commit with the project's conventions and plan-doc updates |
| `/release` | Cut a release |
| `docs-maintenance` skill | Editing published docs (README, XML doc comments, future docs site) |
| `local-test` skill | Setting up and verifying a local build |
