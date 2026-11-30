# Phase 14: Benchmarks and per-frame performance

> **Status**: In Progress

**Goal:** The per-frame paths (handle reads, path reads, `ApplyPendingChanges()` with nothing pending) are measured, allocation-free and guarded against regression, and load, resolve, reload and edit costs are known for realistic file sizes.

**Design doc:** Requirement 3 ("Cached handles for per-frame reads"); Threading ("`ApplyPendingChanges()` ... a flag check when nothing changed"); FRB2 runtime row ("read values by path every frame").

**Depends on:** Phase 07 (handles and apply). Load and edit benchmarks can start after Phases 02 and 03.

**Can run in parallel with:** Phases 04 to 13.

**Why an extra phase:** `project_rules.md` makes per-frame performance a first-class concern ("measure ... before claiming they are cheap"), and game runtimes on mobile and web are the most constrained consumers.

## Scope

- A BenchmarkDotNet project (MIT) covering per-frame reads, load and resolve, reload and diff, value edits and save, at small, medium and large synthetic and real file sizes.
- Allocation guard tests in the normal suite for the per-frame paths.
- A recorded baseline and a regression check.

### Out of scope

- Optimizing for size or speed beyond what consumers need; any optimization must keep output identical (proved against a frozen oracle, per `project_rules.md`).

## Features

### F14.1 Benchmark harness

- [ ] T14.1.1 Create `benchmarks/AmberIndex.Benchmarks` with scenarios: `handle.Value`, `GetSingle(path)`, `TryGetSingle` miss, `ApplyPendingChanges()` idle, `Load` plus resolve (100, 5,000, 50,000 tokens, plus the AnimationEditor's files if Victor shares them), `Reload` with one changed value, `SetValue` on a large file, `Save`. **Accept:** runs with one documented command; results in `benchmarks/README.md` (Baseline section).
  - Exists: the project (net10.0, plus net48 for the `netstandard2.0` asset; in the `.slnx`, skipped by `dotnet test`), run commands in `benchmarks/README.md`, benchmarks for the D-08 number parser and formatter, `RawTokenValue` and `TokenPath`, and `LoadBenchmarks` over seeded synthetic files of 100, 5,000 and 50,000 tokens with only a `JsonDocument` parse as reference. `--job short` number and `TokenPath` runs are recorded in `benchmarks/README.md`. Waiting for the reader, handles and edits: the scenarios listed as `TODO T14.1.1` in `benchmarks/AmberIndex.Benchmarks/PendingScenarios.cs`.
- [ ] T14.1.2 Add a Native AOT and a browser-wasm measurement of the per-frame paths (cold and steady state). **Accept:** numbers recorded with machine details.

### F14.2 Allocation guards

- [ ] T14.2.1 Write the failing tests (platforms): `handle.Value`, `GetSingle` on a hit and idle `ApplyPendingChanges()` allocate zero bytes (`GC.GetAllocatedBytesForCurrentThread`); a reload that changes nothing allocates no event payloads. **Accept:** red if any path allocates; green after fixes.

### F14.3 Optimizations with oracles

- [ ] T14.3.1 For each optimization the baseline justifies, keep the replaced implementation as a test oracle (`Reference*`/`*EquivalenceTests`) and add a mutation that turns the equivalence test red. **Accept:** each optimization PR has its oracle test and before/after numbers.
  - Found by the first baseline: the D-08 parser takes the `BigInteger` path for every non-integer lexeme (about 83 ns and 36 B for `1.5` on net10.0), and `FormatDouble` allocates a `byte[]` plus a `BigInteger` per call. Candidates: an exact fast path for short decimals (for example Clinger's, with exactly representable powers of ten and integer-only checks so x87 precision does not matter) and a pooled or `stackalloc` formatter buffer, both guarded by the existing golden tables as oracles.

### F14.4 Regression check

- [ ] T14.4.1 Register a benchmark run in CI (scheduled or manual) or the `/release` skill, comparing against the baseline with a stated tolerance. **Accept:** registered with its exact command (a check nobody remembers to run does not exist).

## Done when

- Baseline recorded; per-frame allocation guards green in the normal suite; regression check registered; `CHANGELOG.md` updated if public behavior changed.

## Decisions

- None yet.

## Open questions

- [ ] What per-read cost is acceptable for FRB2 on mobile and web? Recommendation: within 2x of a dictionary lookup for `GetSingle`, a field read plus a volatile load for `handle.Value`.
