---
name: docs-maintenance
description: "Edit or maintain AmberIndex's user-facing documentation: README.md, CHANGELOG.md, public XML doc comments, and the docs site. Trigger on doc edits, fixing docs, updating the README, or questions about where doc content lives."
---

# Docs Maintenance

## Scope: what is published

- **In scope**: `README.md`, `CHANGELOG.md`, public XML doc comments in `src/` (they render into the API reference and IntelliSense), package `<Description>`/`<PackageTags>`, and the docfx site under `docs/` (`docfx.json`, `toc.yml`, `index.md`, and articles as they are added; `docs/api/*.yml` and `docs/_site/` are generated and gitignored).
- **Internal, never edited as user docs**: `plan/**`, `design-token-library.md` (the design record, owned by its author), `CLAUDE.md`, `project_*.md`, `.claude/**`.

## Hard rules

- **Document only what works.** A feature from the design doc that isn't implemented stays out of user docs (or is clearly labeled planned). Once it works but is incomplete, label it experimental rather than hiding it.
- **Write as if published**: no time-relative framing that flips to wrong on release ("not on NuGet yet", "until the first release") outside the README's status line, which the `/release` skill keeps current.
- **Install snippets name the current version**: the `<Version>` in `Directory.Build.props`; the `/release` skill's docs audit (step 8) moves every install snippet to the new version.
- **Phase numbers**: drop them for completed work (bookkeeping); keep them for planned work (the reader's tracking handle).
- **Present tense, current truth.** History lives in git and `CHANGELOG.md`.
- **No drifting counts**: don't write "supports 7 types" or "40 tests"; name the things instead.
- **Spec terms match the DTCG spec** (`$type`, `$value`, alias, group, `$extends`, `$root`) and type names match the code (`TokenDocument`, `TokenSet`, `TokenHandle<T>`, `TokenError`, `TokenFileWatcher`).
- **Say what throws and what reports.** Any doc of a load, reload or query API states which failures are exceptions and which are `TokenError`s.

## Verify before done

- Every code sample compiles against the current API (paste it into a scratch test if unsure).
- Every link resolves (relative links inside the repo, absolute links to the spec and Terrazzo).
- The docs site builds with 0 warnings: `dotnet tool restore`, then `dotnet docfx docs/docfx.json --warningsAsErrors` (CI runs the same in `.github/workflows/docs.yml`). Links between pages use relative paths inside `docs/` or `xref:` UIDs; a link out of `docs/` (to `README.md`, `plan/`) is a broken link there, so use an absolute GitHub URL.

## Audit greps (catch regressions)

- `not yet|coming soon|TODO|TBD` in published files: only allowed on clearly-labeled planned items.
- `[0-9]+\.[0-9]+\.[0-9]+` hardcoded package versions in install snippets.
