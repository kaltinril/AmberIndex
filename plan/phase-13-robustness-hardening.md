# Phase 13: Robustness and untrusted-input hardening

> **Status**: Planning

**Goal:** No token file, however malformed, huge or hostile, can crash, hang or exhaust the memory of a game or tool that loads it; every such file produces `TokenError`s within bounded time and memory.

**Design doc:** "Errors never throw during a reload"; Requirement 4 ("Circular and missing targets are errors"); Platform requirements (runs in game runtimes on mobile and web); Testing.

**Depends on:** Phase 02 (reader and resolver), Phase 03 (writer), Phase 07 (reload and watcher).

**Can run in parallel with:** Phases 04 to 12; best started once Phase 02's resolver is stable, then repeated after each phase that adds parsing (Phase 10).

**Why an extra phase:** token files are shared between tools and people, the web runtime may load files from a network, and the resolver follows aliases, pointers and `$extends` chains that can be crafted to explode. The repo already has a `security-auditor` agent for this; it needs a plan with a done bar.

## Scope

- Limits with safe defaults and options: nesting depth, file size, token count, alias and pointer chain length, `$extends` depth and fan-out.
- Defenses against expansion attacks (`$extends` and alias graphs that multiply work), stack overflow, and quadratic behavior.
- Randomized and mutation testing of the reader, resolver and writer.
- File-watcher path handling.

### Out of scope

- Network transport security (consumers own their channels).
- Sandboxing consumer code in event handlers.

## Features

### F13.1 Limits

- [ ] T13.1.1 Write the failing tests (resolution, error kinds): nesting deeper than the limit, a file larger than the limit, an alias chain longer than the limit, and an `$extends` graph whose merged size exceeds the limit each yield a specific `TokenError` within a time budget, never an exception or a hang. **Accept:** red.
- [ ] T13.1.2 Implement the limits with documented defaults and a `TokenReaderOptions` to raise them. **Accept:** tests green; defaults recorded in `project_facts.md`.

### F13.2 Algorithmic safety

- [ ] T13.2.1 Write the failing tests: resolution time grows roughly linearly with tokens for chains, diamonds and wide `$extends` fan-out (a test asserts the operation count, not wall time); no recursion depth proportional to input. **Accept:** red where current code is quadratic or recursive.
- [ ] T13.2.2 Fix each finding (iterative traversal, memoized resolution). **Accept:** tests green.

### F13.3 Randomized and mutation testing

- [ ] T13.3.1 Add a mutation test that takes every corpus file and applies byte flips, truncations and token-level mutations (fixed seed list in the normal suite, long run as a documented command): loading never throws, untouched round trip of any file that loads stays byte-identical, and edits on loaded mutants keep the Phase 03 invariant. **Accept:** green; the long-run command is registered in CI (scheduled) or the `/release` skill.
- [ ] T13.3.2 Evaluate a coverage-guided fuzzer (licence-checked) and adopt it only if it finds what the mutation test cannot. **Accept:** decision recorded.

### F13.4 Watcher and path handling

- [ ] T13.4.1 Write the failing tests (integration): the watcher ignores files outside its directory, follows the decided symlink policy, survives the directory being deleted and recreated, and never reads a file it was not told to map to a layer. **Accept:** red.
- [ ] T13.4.2 Implement. **Accept:** tests green; `security-auditor` review recorded.

### F13.5 Error message hygiene

- [ ] T13.5.1 Write the failing tests: error messages include path, kind and position but never more than a bounded excerpt of file content. **Accept:** red, then green.

## Done when

- Every limit and hostile-input case yields bounded-time `TokenError`s; the mutation suite runs in CI; the `security-auditor` agent has reviewed reader, resolver, writer and watcher with no open high-severity findings; `CHANGELOG.md` updated.

## Decisions

- None yet.

## Open questions

- [ ] Default limits (depth, size, chain length): values? Recommendation: depth 128, size 16 MB, chain 1,024, with options to raise.
- [ ] Follow symlinks in the watched directory? Recommendation: no.
