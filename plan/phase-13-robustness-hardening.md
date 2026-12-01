# Phase 13: Robustness and untrusted-input hardening

> **Status**: In Progress (the limits T13.1.x, paths built on demand T13.2.4 and the symlink policy T13.4.x are being built on `owner-decisions-2`; the `security-auditor` review of the watcher follows them)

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

- [x] T13.1.1 Write the failing tests (resolution, error kinds): nesting deeper than the limit, a file larger than the limit, an alias chain longer than the limit, and an `$extends` graph whose merged size exceeds the limit each yield a specific `TokenError` within a time budget, never an exception or a hang. **Accept:** red.
  - The `$extends` limits exist already (F02.6): 65,536 inherited tokens and groups plus 64 per written one (`ExtendsMerge`), and 1,048,576 characters plus 64 per byte of the file for the inherited paths findings build (the resolver), each reported as `ExtendsTooLarge`, once in all (beyond the object model, awaiting owner approval). T13.1.2 adds their option and confirms the defaults.
- [x] T13.1.2 Implement the limits with documented defaults and a `TokenReaderOptions` to raise them. **Accept:** tests green; defaults recorded in `project_facts.md`.
  - Done for the accepted defaults (owner ruling, 2026-11-30: the two accepted limits on `TokenLoadOptions`, no new options type): `MaxFileSize` (16 MB; `FileTooLarge`, nothing read, bytes kept, and an edit past it refused) and `MaxAliasChainLength` (1,024 links of aliases and whole-token pointers, held per layer; `AliasChainTooLong` at the first token past it, `DependsOnBrokenToken` after), each raisable (`Errors/LimitErrorKindTests`); two new kinds, since no existing kind names either limit (as `ExtendsTooLarge` names its own). Nesting stays fixed at 64 and the `$extends` caps keep their defaults; neither got an option. The 10,000-link chain tests raise the option. Defaults recorded in `project_facts.md`.

### F13.2 Algorithmic safety

- [x] T13.2.1 Write the failing tests: resolution time grows roughly linearly with tokens for chains, diamonds and wide `$extends` fan-out (a test asserts the operation count, not wall time); no recursion depth proportional to input. **Accept:** red where current code is quadratic or recursive. Done: `Robustness/ResolutionWorkTests` resolves alias and pointer chains, many aliases into one chain, a long cycle, a pointer diamond, `$extends` fan-out, a `$extends` chain and one past the `ExtendsTooLarge` limit at two sizes, and bounds the growth of the bytes allocated (net10.0) by the growth of the input or of the tokens resolved; the chains (20,000 to 40,000 long) would overflow a recursive walk. With them: `PointerWalkWorkTests` (a long pointer and many pointers into one value), `LongNameAmplificationTests`, the stack tests in `Resolution` (alias, pointer and `$extends` chains) and `ExtendsResolutionTests` (wide fan-out, many variants of a large base). No shape was red: the walk was already iterative and memoized. A test-side mutation that makes the measured work quadratic turns six shapes red.
- [x] T13.2.2 Fix each finding (iterative traversal, memoized resolution). **Accept:** tests green. Nothing to fix (T13.2.1 found no finding).
- [x] T13.2.3 Escaped unpaired surrogates in names and strings (`"\ud800"`): the reader learns that one cannot be unescaped only from the exception `Utf8JsonReader.GetString()` throws, so each costs one caught exception (about 8 s per million names; found in the F02.2 review). Replace the catch with a pre-scan of the escaped bytes, or bound the count with an F13.1 limit. **Accept:** a test counts the slow path (not wall time) over a file of many such names and fails on one exception per name. Done: `Internal/JsonStrings` scans the escaped bytes before any decode or comparison (`Utf8JsonReader.ValueTextEquals` throws for such text too), and `Robustness/EscapedSurrogateWorkTests` counts first-chance exceptions over load (both modes), resolve, every read and a rename of a file holding such text in every decoded position; it found a rename that threw on such a member name inside a value.
- [ ] T13.2.4 Long-name amplification: a path repeats every ancestor's name, so a long group or token name copied into every path, message or key under it or naming it costs name length times count (found in the PR #36 review: a 100,000-character name with 20,000 tokens under it, or 20,000 aliases depending on it, allocated about 4 GB from under 1 MB of input). Guarded now: `ObjectNode.Path` is built only on use, demotions keep the owner node, alias resolution navigates name by name, the tokens depending on one broken token share one message, messages never repeat the token's own path and share any quoted text per place or cause, and inherited copies' paths are built only for findings, whose path text is limited, so many copies under a long name stop at `ExtendsTooLarge` (`Robustness/LongNameAmplificationTests.cs`). Still open: every reported finding carries its token's full path (`TokenError.Path`), so many written findings under one long-named group still multiply it, and F02.8's path-keyed snapshot (object model section 6) will hold every path. Decide between a name-length limit (F13.1) and paths built on demand. **Accept:** a test over many findings under a long-named group allocates linearly. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): paths built on demand, no name-length limit (the coordinator's recommendation; none was recorded).
- [x] T13.2.5 Pointer fan-in: n pointers into one large value cost n times its size when each walks it from its start. Done in the PR #37 review: each object or array a pointer steps into is read once per resolve, and each reference inside a value is resolved once. **Accept:** `Robustness/PointerWalkWorkTests.Many_pointers_into_one_large_value_read_it_once` stays within a linear allocation budget and a time guard.

### F13.3 Randomized and mutation testing

- [x] T13.3.1 Add a mutation test that takes every corpus file and applies byte flips, truncations and token-level mutations (fixed seed list in the normal suite, long run as a documented command): loading never throws, untouched round trip of any file that loads stays byte-identical, and edits on loaded mutants keep the Phase 03 invariant. **Accept:** green; the long-run command is registered in CI (scheduled) or the `/release` skill.
  - In place: the engine (`Support/Mutator.cs`: bit flips, byte and span insertion, deletion, duplication, truncation, and token-level mutations such as string-for-number swaps, `{`, `[`, an escaped lone surrogate, `$ref`, deep nesting, huge exponents and invalid UTF-8), the corpus (`Support/MutationCorpus.cs`: every embedded fixture, whole and cut into the pieces each parser reads, plus synthetic seeds), the harness (`Support/MutationHarness.cs`) and `Robustness/` tests for every unit the loader will call: `JsonNumber`, `TokenPath`, `AliasSyntax`, `JsonPointer`, `RawTokenValue`'s constructors and every `TokenValueParsers` parser. Each never throws, answers the same twice, stays within its work budget and agrees with an independent route. The long run is in `CLAUDE.md` (Build and Test) and is a `/release` step.
  - Loader part in place: `Robustness/LoaderMutationTests.cs` feeds mutants of every `MutationCorpus.Files` entry, the synthetic value files, corpus and synthetic texts in every name and string position, and the loader's own synthetic seeds (every BOM and encoding, empty and comment-only files, every line ending, nesting at and past 64, lenient syntax) to `TokenDocument.Load` through bytes, a stream, a one-byte-per-read stream and a string, lenient and Strict. Loading never throws, reports the same errors twice and on every route, keeps the input bytes exactly (BOM included), reports positions that exist in the text (or the documented 0/0) in source order, agrees with `JsonDocument` and the UTF-8 decoder on whether and why a document cannot load, and Strict never reports fewer findings or keeps different bytes. String mutants either load as their UTF-8 bytes or report the first unpaired surrogate at its line and UTF-16 column. Escaped unpaired surrogates (`"\ud800"`) in names, `$type`, aliases, `$ref`, `$extends`, `$description` and `$extensions` are pinned to load without a document error. A comment standing in place of a comma or a value (`{"a": 1 /* c */ "b": 2}`, `{"a": /* c */ }`) is `MalformedJson` (`LoaderMutationTests.Comment_in_place_of_a_comma_or_a_value_is_MalformedJson`).
  - Edit part in place: `Robustness/EditSequenceTests.Random_edit_sequences_on_mutants_keep_the_edit_safety_invariants` plays the random edit sequences on corpus mutants (the first of up to eight that loads) as well as on the corpus files: the untouched document saves its input exactly, a refused edit leaves bytes, tree, findings and version unchanged, an applied edit changes bytes only inside the object of the token or group it is on (an add, the nearest existing group; a delete, the parent; renames and moves rewrite references elsewhere and are left to their own tests), reloads to the same model and findings, and adds no error. The long run is the existing `CLAUDE.md` command over the `Robustness` namespace, a `/release` step.
- [x] T13.3.2 Evaluate a coverage-guided fuzzer (licence-checked) and adopt it only if it finds what the mutation test cannot. **Accept:** decision recorded.

### F13.4 Watcher and path handling

- [ ] T13.4.1 Write the failing tests (integration): the watcher ignores files outside its directory, follows the decided symlink policy, survives the directory being deleted and recreated, and never reads a file it was not told to map to a layer. **Accept:** red.
- [ ] T13.4.2 Implement. **Accept:** tests green; `security-auditor` review recorded.
  - In place (`Events/FileWatcherTests`, integration): an unmapped file in the directory is never flagged, so never read; a layer outside the directory is not watched, from a sibling directory whose name starts with the watched one's or through a `..` path; and a directory deleted and created again is watched again, every watched layer flagged once it is back (it was red: no change was seen after the directory came back). The directory's parent is watched, filtered to its name, to re-arm the watcher; a root directory, or a parent that cannot be watched, gets no re-arming. Tested on Windows (net10.0 and net48) only.
  - Open: the symlink policy waits on the owner (Open questions), and the `security-auditor` review is not yet recorded.

### F13.5 Error message hygiene

- [x] T13.5.1 Write the failing tests: error messages include path, kind and position but never more than a bounded excerpt of file content. **Accept:** red, then green. Done: `Errors/MessageExcerptTests` puts 10,000-character text in every position a load, resolve or edit refusal quotes (names, aliases, pointers, `$extends`, cycle members, the token a broken one depends on, group paths, edit arguments); every message quoted all of it (up to 30,100 characters) and now quotes at most 80 characters per name (`Internal/Excerpt`).

## Done when

- Every limit and hostile-input case yields bounded-time `TokenError`s; the mutation suite runs in CI; the `security-auditor` agent has reviewed reader, resolver, writer and watcher with no open high-severity findings; `CHANGELOG.md` updated.

## Decisions

- No coverage-guided fuzzer for now (T13.3.2); revisit when `TokenDocument` lands, then again after Phase 03 adds edits. The candidate is SharpFuzz (MIT) driving libFuzzer through libfuzzer-dotnet (MIT; libFuzzer itself is Apache-2.0 with the LLVM exception) or AFL++ (Apache-2.0), all acceptable licences (re-check at adoption). Not adopted because: the units on `main` are small, flat parsers whose branches the seeded mutation tests already reach, with independent-route oracles a fuzzer would not add, and a 10-million-case run of those tests found nothing; coverage guidance pays off on deep, stateful code (the tree builder, alias and `$extends` resolution, edits), which does not exist yet; SharpFuzz instruments the assembly and runs only on .NET (Core), so it cannot reach the `netstandard2.0` asset on `net48` that the mutation tests cover; and it needs a separate instrumented project, a native fuzzer toolchain and a CI job outside `dotnet test`, an obligation worth taking on only once there is code for it to find bugs in. It would never be a dependency of the core package.

## Open questions

- [x] Default nesting depth? Decided by the owner (follow the spec): 64 levels, the limit the loader already ships (`DocumentReader.MaxDepth`, equal to `System.Text.Json`'s default reader `MaxDepth`), with an option to raise it (T13.1.2), because the DTCG Format Module 2025.10 sets no maximum depth, alias chain length or file size (`project_decisions.md`, Spec ambiguity rulings).
- [x] Default file size and alias chain length limits? Recommendation for T13.1.1: size 16 MB, chain 1,024, with options to raise; the spec sets neither. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): 16 MB and 1,024 links, with options to raise them.
- [x] Follow symlinks in the watched directory? Recommendation: no. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): do not follow symlinks.
