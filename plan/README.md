# How the plan is organized

This folder holds AmberIndex's implementation plan. The **index** is [master-plan.md](master-plan.md); every phase has its own doc. Scope comes from [../design-token-library.md](../design-token-library.md): a phase never adds a feature the design doc doesn't mention unless the owner approves it, and a gap found there is raised with the owner (see [../project_rules.md](../project_rules.md)). Owner-approved work the design doc does not mention is marked "beyond design doc; owner-approved"; Victor, the design doc's author, may review it after the fact by opening a GitHub issue, and nothing waits for his sign-off. Work that **contradicts** the design doc does not go in an active phase: it goes in the `On Hold` phase until the owner decides to lift the conflicting design-doc rule.

## Hierarchy: phase, feature, task

| Level | What it is | Where it lives | ID |
|---|---|---|---|
| **Phase** | A shippable unit of work with one goal and a clear "done" bar (for example "reader and document model"). Leaves `main` releasable when it lands. | Its own file, `plan/phase-NN-<slug>.md` | `NN` (two digits, zero-padded: `01`, `02`, ... `10`) |
| **Feature** | One coherent capability inside a phase (for example "`$type` inheritance"). Small enough for one PR. | A `###` section in the phase doc | `F<NN>.<n>` (for example `F03.2`) |
| **Task** | One verifiable step of a feature: a test to write, a type to add, a doc to update. | A checklist item under its feature | `T<NN>.<n>.<m>` (for example `T03.2.1`) |

IDs are stable handles for commits, PRs and cross-references. Never renumber an existing ID; append new ones. A feature or task that is dropped is deleted (with a one-line reason in the phase's Decisions or Out of scope section), not struck through.

## Folder layout

```
plan/
  README.md                  this file: the conventions
  master-plan.md             the index: phase table, status, ordering, open questions
  phase-NN-<slug>.md         one doc per active, planned or deferred phase
  phase-NN-appendix/         optional: large tables, measurements, research for phase NN
  templates/
    phase-template.md        copy this to start a phase doc
  done/                      completed phases (and their appendix folders), moved here
  research/                  optional: background research not tied to one phase
```

- **File names are lowercase kebab-case**: `phase-03-alias-resolution.md`. Lowercase avoids case-sensitivity surprises between Windows and Linux.
- **Sub-phases** split from an existing phase take a letter suffix: `phase-03b-ref-and-extends.md` (ID `03b`, feature IDs `F03b.1`).
- **Numbers are sparse on purpose** where it helps: a later phase may be numbered to leave room (`10`, `20`), but numbers never get reused.

## Status markers

Every phase doc has **one** status line directly under its title:

```
> **Status**: Planning
```

Allowed values (the same word goes in the master-plan table):

| Status | Meaning |
|---|---|
| `Planning` | Scoped, no implementation started |
| `In Progress` | Implementation underway |
| `Partial` | Some features done, the rest explicitly deferred (name them) |
| `Complete` | Every feature done and the done-when bar met; the doc moves to `done/` |
| `Deferred` | Deliberately postponed; say what would un-defer it |
| `Future` | A known later phase with no commitment yet |
| `On Hold` | Paused until the owner decides to lift the conflicting design-doc rule (Victor, its author, may weigh in through a GitHub issue), because it contradicts [../design-token-library.md](../design-token-library.md); each item names the section it conflicts with |

Tasks use GitHub checkboxes: `- [ ]` open, `- [x]` done. A feature is done when all its tasks are ticked; it has no separate status line.

## Rules for phase docs

- **Lean specs, not logs or journals.** The status is ONE line, replaced rather than appended. No dated annotations, no commit SHAs, no "was X, now Y", no strikethrough. State the current truth and delete what it replaced; history lives in git.
- **Every feature names its tests.** AmberIndex is TDD (see [../CLAUDE.md](../CLAUDE.md)); a feature's first task is the failing test. Name the test category it belongs to: round trip, edit before/after, resolution, change events, platforms.
- **Cite the design doc** section a feature comes from (for example `design: Writing token files`), so scope stays traceable.
- **A phase status change updates its row in [master-plan.md](master-plan.md) in the same commit.**
- **On completion**, `git mv` the doc (and its `phase-NN-appendix/`, if any) to `done/`, update the master-plan link to `done/...`, and fix relative links in the moved doc and in every doc that points at it, all in the same commit.
- **Anything every future change must do** (an always-on check, a release step) does not belong in a phase doc. Put it in `CLAUDE.md`, `project_rules.md` or the `/release` skill, where it is read every session.
- **No status counts or inventories that drift.** Record a number only when it is load-bearing.

## Starting a new phase

1. Copy [templates/phase-template.md](templates/phase-template.md) to `plan/phase-NN-<slug>.md`.
2. Fill in the goal, the design-doc sections it serves, its features and tasks, and the done-when bar.
3. Add its row to the right table in [master-plan.md](master-plan.md).
