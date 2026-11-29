---
name: docs-maintenance
description: "Edit or maintain AmberIndex's user-facing documentation: README.md, CHANGELOG.md, public XML doc comments, and (once it exists) the docs site. Trigger on doc edits, fixing docs, updating the README, or questions about where doc content lives."
---

# Docs Maintenance

## Scope: what is published

- **In scope**: `README.md`, `CHANGELOG.md`, public XML doc comments in `src/` (they render into the API reference and IntelliSense), package `<Description>`/`<PackageTags>`, and a docs site under `docs/` if one is added later.
- **Internal, never edited as user docs**: `plan/**`, `design-token-library.md` (the design record, owned by its author), `CLAUDE.md`, `project_*.md`, `.claude/**`.

## Hard rules

- **Document only what works.** A feature from the design doc that isn't implemented stays out of user docs (or is clearly labeled planned). Once it works but is incomplete, label it experimental rather than hiding it.
- **Write as if published**: no time-relative framing that flips to wrong on release ("not on NuGet yet", "until the first release") outside the README's status line, which the `/release` skill keeps current.
- **No hardcoded versions**: reference `Directory.Build.props` `<Version>` or use a floating version in install snippets.
- **Phase numbers**: drop them for completed work (bookkeeping); keep them for planned work (the reader's tracking handle).
- **Present tense, current truth.** History lives in git and `CHANGELOG.md`.
- **No drifting counts**: don't write "supports 7 types" or "40 tests"; name the things instead.
- **Spec terms match the DTCG spec** (`$type`, `$value`, alias, group, `$extends`, `$root`) and type names match the code (`TokenDocument`, `TokenSet`, `TokenHandle<T>`, `TokenError`, `TokenFileWatcher`).
- **Say what throws and what reports.** Any doc of a load, reload or query API states which failures are exceptions and which are `TokenError`s.

## Verify before done

- Every code sample compiles against the current API (paste it into a scratch test if unsure).
- Every link resolves (relative links inside the repo, absolute links to the spec and Terrazzo).
- If a docs site is added: its build runs with 0 warnings, and this skill gains its build command.

## Audit greps (catch regressions)

- `not yet|coming soon|TODO|TBD` in published files: only allowed on clearly-labeled planned items.
- `[0-9]+\.[0-9]+\.[0-9]+` hardcoded package versions in install snippets.
