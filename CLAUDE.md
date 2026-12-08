# AmberIndex: DTCG Design Token Library for .NET

## THE PURPOSE (read this first)

**AmberIndex is one .NET library that reads, resolves, writes and hot-reloads DTCG design token files**, so the FRB2 AnimationEditor, the Gum tool, the FRB2 game runtimes, the FlatRedBall editor and the owner's own projects (ShadowDusk, KernSmith) all agree on what a token file means. The design doc, **[design-token-library.md](design-token-library.md)**, is the source of truth for purpose and scope; add nothing it does not mention without the owner's say-so.

The distinctions consumers depend on:

- **One value, many systems.** One token value can drive several systems at once (the owner's water "submersion" example: a shader parameter, a movement resistance and a swim-animation threshold). Which values each consumer reads is unknown, so never tailor behavior to one consumer.
- **The spec is the format.** AmberIndex implements the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) and defines no format of its own. It MAY diverge where that makes files much easier to write by hand, only as an opt-in, and what it writes stays readable by AmberIndex in every mode (`Strict` reports it); each divergence is a decision in `project_decisions.md`. Official DTCG types only: `boolean` and `string` (Terrazzo extensions) stay raw JSON until the separate extensions phase.
- **The writer never re-serializes a file.** Load then save with no edits is **byte-identical** (indentation, key order, number text, line endings). An edit changes only the text it affects; one that would leave invalid JSON or a dangling alias is refused with the document unchanged.
- **Nothing is lost.** Unknown `$type` values, `$extensions`, unknown members and unresolved types are kept as raw JSON and written back unchanged. Lenient by default (comments, trailing commas and plain `"comment"` members are kept); `Strict` rejects anything outside the spec. A token with no resolvable type is an error, **never guessed**.
- **A reload never throws.** A handle for a missing path throws, so typos fail at startup. A reload that breaks a token keeps the last good value and reports through the `Errors` list and event. A change that alters no resolved value raises no event.
- **It runs everywhere the consumers run.** Input is a `Stream` or a string, never only a path. Native AOT, trimming and Unity IL2CPP safe: `Utf8JsonReader`/`JsonDocument`, no reflection-based serialization, no `Reflection.Emit`, no dependency beyond the .NET base library (plus `System.Text.Json` on `netstandard2.0`).
- **Override layers follow the spec** (DTCG Resolver Module 2025.10: later layer wins, aliases resolve after the merge). Where the spec and the design doc are silent, the question goes to the owner; never invent a rule.
- **Non-goals:** CSS or other code generation (Style Dictionary's job); reading Resolver Module documents in v1. Work that contradicts the design doc waits in the On Hold phase until the owner lifts the rule; Victor reviews after the fact through GitHub issues, never as a gate.

## Security

- **NEVER read, open, print or log any `.env` file**, and **NEVER read, grep or explore `.dll` files** (the NuGet cache included); use docs or WebFetch instead.
- A chain of steps whose net effect reads or prints a secret is still a violation; judge the whole chain.

## Source-of-truth files

- **[project_facts.md](project_facts.md)**: what is TRUE. **[project_rules.md](project_rules.md)**: how to WORK (naming, code, testing, docs, plans, working style). **[project_decisions.md](project_decisions.md)**: what was CHOSEN and why; consult before re-litigating.
- **No memory files and no machine-local agent memory.** Every durable fact, rule or decision goes in those three files, in the same commit as the change, edited in place: delete what became false, never append dated notes. Plan and user docs stay separate.
- The rules in this file must fire before anyone opens another file; they are not duplicated there.

### Handoff: there is no verbal handoff

- **Picking up:** read `git log --oneline -20`, `CHANGELOG.md`'s `[Unreleased]` and the status rows in [plan/master-plan.md](plan/master-plan.md) before assuming anything.
- **Handing off:** durable knowledge goes into the three files before the session ends, and every new obligation is registered where the next person will find it (a check outside `dotnet test` gets a documented command plus a CI job or a release step). **A check nobody remembers to run does not exist.** Full rules: [project_rules.md](project_rules.md), *Handoff*.

## Build and test

```bash
dotnet build AmberIndex.slnx
dotnet test --solution AmberIndex.slnx                    # about 30 s; before every commit
dotnet pack src/AmberIndex/AmberIndex.csproj -c Release
```

**Run `dotnet test --solution AmberIndex.slnx` before every commit; CI's full matrix runs on the PR into `main`.** For the reader, writer, resolver, layers, handles or events it is that FULL run, never a filtered subset: the corpus and event tests are the product promise. Every other check is in the `local-test` skill ([.claude/skills/local-test/SKILL.md](.claude/skills/local-test/SKILL.md)); when each is due: project_rules.md, Testing.

## TDD (required)

Write the test first, run it against the unmodified code and see it fail for the expected reason, then make it pass. A bug fix needs a test that reproduces the bug; if the fix came first, revert it with a patch (`git diff -- <file> > fix.patch`, `git checkout HEAD -- <file>`), see red, `git apply fix.patch`, see green. **Never `git stash`**: the stash is shared by every worktree. Full procedure: project_rules.md, Testing.

## Git

- Feature branches PR into `develop`; `develop` PRs into `main`. **Never push to `main` directly.** Keep related work on ONE branch; ask before a separate one.
- **Commit, push, open PRs or merge only when the owner asks**; one step is not permission for the next. Merge only on green CI, never `gh pr merge --auto` unless `main` has required checks. No version bumps or tags unless asked; releases are the `/release` skill.
- Messages and PR bodies: **no `Co-Authored-By` of any kind, no "Generated with" or other tool attribution, no test-plan checklist, no em or en dashes**.

## Standing owner directives (always in force)

- **`main` is always releasable:** CI green and the suite passing on every merge. The writer, resolver, change events and public API also need an independent review: one agent review per release, on the release PR, covering everything since the last release. Unfinished work stays on its branch; no "fix in a follow-up".
- **Seamless for the consumer:** add the package, load a file, get correct values. A flag may exist only as an escape hatch (`Strict`); needing an opt-in for correct output is a defect.
- **Stay inside the design doc:** a gap or contradiction is raised with the owner, not resolved by inventing a feature.
- **Never destroy a background agent's uncommitted output:** commit or copy out first, clean up last; verify a "done" claim by re-running its tests.

## Coding conventions (short form)

`sealed` by default; nullable everywhere. No reflection-based JSON or `JsonSerializerContext`: `Utf8JsonReader`/`JsonDocument` to read, text-span edits to write. Content problems are `TokenError` values, never exceptions. Keep every value's raw text and position. Accessors follow .NET type names (`GetSingle`, `GetDouble`, `GetInt32`). Guard what `netstandard2.0` lacks with `#if NET` or a polyfill; both targets behave the same. Tests: Shouldly only (**FluentAssertions is banned**), `Case.Sensitive` on string `ShouldContain`, no disk or timers in unit tests, watcher tests tagged `Integration`, no `Thread.Sleep`.

## Context, agents and skills

Never read large doc or plan files in the main context; delegate to agents, batch doc updates into one agent call, keep multi-file edits in coder agents. Agents: `coder`, `test-engineer`, `qa`, `debugger`, `dtcg-expert`, `platform-compat`, `security-auditor`, `api-docs-writer`, `user-guide-writer`. Skills and commands: `/build`, `/test`, `/platform-check`, `/dtcg-review`, `/commit`, `/release`, `docs-maintenance`, `local-test`.
