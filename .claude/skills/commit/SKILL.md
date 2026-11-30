---
name: commit
description: "Commit staged and unstaged AmberIndex changes with an auto-drafted message, following the project's conventions: status check, diff analysis, plan-doc status updates, selective staging (skips .env and secrets), no attribution trailers, no em dashes. Use whenever the user says 'commit', 'commit changes', 'commit this', or any variation of wanting to save their work to git."
argument-hint: "[optional -m message override]"
---

# Commit

Automate the git commit workflow in one pass. Only run this when the user asked for a commit; a commit is never permission to push, open a PR or merge (see `CLAUDE.md` → Git & Release Workflow).

## Important

Run git commands directly (e.g., `git status`) without prefixing `cd <path> &&`. The shell already runs in the project's working directory, and the `cd` prefix breaks permission allow-list matching on `Bash(git *)`.

## Steps

### 1. Gather context (run all three in parallel)

```bash
git status           # overview of staged, unstaged, untracked (NEVER use -uall)
git diff --stat      # summary of changes
git log --oneline -5 # recent messages for style matching
```

If this is the repository's first commit, `git log` fails; that is expected.

### 2. Bundle the doc updates the change requires

Scan the diff and include, in the same commit (never a separate one):

- **`CHANGELOG.md`**: an `[Unreleased]` entry for any consumer-visible change.
- **`project_facts.md` / `project_rules.md` / `project_decisions.md`**: if the change makes a fact true or false, settles a choice, or changes how work is done.
- **XML doc comments** on public API members the change touches.

### 3. Update phase status (follow `plan/README.md` exactly)

If the change implements work from a phase:

- Tick the finished tasks (`- [x] TNN.n.m ...`) in `plan/phase-NN-<slug>.md`.
- If the phase status changed, replace its single `> **Status**:` line (`Planning`, `In Progress`, `Partial`, `Complete`, `Deferred`, `Future`, `On Hold`) and update the same word in its `plan/master-plan.md` row.
- **When a phase becomes Complete**: `git mv` the doc (and its `phase-NN-appendix/`, if any) to `plan/done/`, move its row to the Completed table in `plan/master-plan.md` with the link pointing at `done/...`, and fix relative links in the moved doc and in every doc that referenced it.
- If unsure which phase is affected, skip this step rather than guess.

### 4. Draft the commit message

- Imperative, descriptive first line under ~72 characters, with a scope prefix where it helps (`Reader:`, `Writer:`, `Phase 03:`, `Fix:`, `Docs:`).
- Explain the **why** in the body when it isn't obvious.
- **Never use em dashes or en dashes** (`—`, `–`); use a comma, colon, parentheses or a new sentence.
- **No `Co-Authored-By` trailer of any kind and no "Generated with" or tool-attribution line.**

If `$ARGUMENTS` starts with `-m`, use the text after `-m` verbatim as the message.

### 5. Stage files selectively

Add files by name. **Never use `git add -A` or `git add .`.**

**Always skip** (do not stage):
- `.env`, `.env.*` files
- `credentials.*` or other secrets
- `.claude/settings.local.json`, `.claude/worktrees/`
- Build output and large binaries unless the user explicitly included them

Test fixtures under `tests/**/Fixtures/` are staged like source. Before staging a new fixture, check `git check-attr text -- <file>` reports `unset`, so git keeps its bytes, and stage `tests/AmberIndex.Tests/Fixtures/fixtures.sha256` with it (updated by `pwsh eng/Update-FixtureManifest.ps1`).

### 6. Commit

Use a HEREDOC to preserve formatting:

```bash
git commit -m "$(cat <<'EOF'
<first line>

<optional body>
EOF
)"
```

### 7. Verify

Run `git status` to confirm the commit succeeded and the tree is clean (or shows only the expected untracked files).

## Edge cases

- **Nothing to commit**: say so and stop. Never create an empty commit.
- **Pre-commit hook failure**: fix the cause and create a **new** commit (never `--amend`, never `--no-verify`).
- **Secrets in the diff**: warn the user and exclude them.
- **On `main`**: warn the user; work belongs on a feature branch. Ask before committing to `main`.
