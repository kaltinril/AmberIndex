# Phase 14: Benchmarks and per-frame performance

> **Status**: Complete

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

- [x] T14.1.1 Create `benchmarks/AmberIndex.Benchmarks` with scenarios: `handle.Value`, `GetSingle(path)`, `TryGetSingle` miss, `ApplyPendingChanges()` idle, `Load` plus resolve (100, 5,000, 50,000 tokens, plus the AnimationEditor's files if Victor shares them), `Reload` with one changed value, `SetValue` on a large file, `Save`. **Accept:** runs with one documented command; results in `benchmarks/README.md` (Baseline section).
  - Exists: the project (net10.0, plus net48 for the `netstandard2.0` asset; in the `.slnx`, skipped by `dotnet test`), run commands in `benchmarks/README.md`, benchmarks for the D-08 number parser and formatter, `RawTokenValue` and `TokenPath`, and `LoadBenchmarks`: `TokenDocument.Load` from a span, a `MemoryStream` and a string, lenient and `Strict`, over seeded synthetic files of 100, 5,000 and 50,000 tokens, a 5,000-token file with comments and trailing commas, and the Primer fixture, against a `JsonDocument` parse of the same bytes. On `net48` the project swaps System.Text.Json's closure to its `netstandard2.0` builds as the test project does (System.Buffers excepted) and checks it at run time. `--job short` number, `TokenPath` and Load runs are recorded in `benchmarks/README.md` on `net10.0` and `net48`. Done: `ResolveBenchmarks` (load plus resolve and listing at 100, 5,000 and 50,000 tokens and Primer), `ReadBenchmarks` (`handle.Value`, idle `ApplyPendingChanges`, `GetSingle` hits, a `TryGetSingle` miss, `GetDimension`, `GetColor`, against a dictionary lookup), `EditBenchmarks` (`SetValue`, `SetRawValue`, `Save`, `ToUtf8Bytes` on 5,000 and 50,000 tokens) and `ReloadBenchmarks` (one change and none), with `TokenSetReadBenchmarks` from Phase 07; results on `net10.0` and `net48` in `benchmarks/README.md`, Baseline. The AnimationEditor's files are not shared yet.
- [x] T14.1.2 Add a Native AOT and a browser-wasm measurement of the per-frame paths (cold and steady state). **Accept:** numbers recorded with machine details. Done: Native AOT on win-x64, steady and cold, against the JIT (`benchmarks/README.md`, Native AOT and cold calls; the `--nativeaot` switch in `Program.cs`), and browser-wasm, steady and cold, interpreted and WebAssembly AOT, under Node.js (`benchmarks/README.md`, browser-wasm): `benchmarks/AmberIndex.WasmBenchmarks`, a `Stopwatch` harness over `ReadBenchmarks`' reads and set (not BenchmarkDotNet's WebAssembly toolchain), published and started by CI's browser-wasm job. The per-frame reads allocate nothing there either; a read by path keeps its JIT ratio to a dictionary lookup (2 to 4.7 times), and a handle read is about 12 ns.

### F14.2 Allocation guards

- [x] T14.2.1 Write the failing tests (platforms): `handle.Value`, `GetSingle` on a hit and idle `ApplyPendingChanges()` allocate zero bytes (`GC.GetAllocatedBytesForCurrentThread`); a reload that changes nothing allocates no event payloads. **Accept:** red if any path allocates; green after fixes. Done: `TokenHandleTests` (handle reads), `PendingChangesTests` (idle apply), `TokenSetQueryTests` and `TypedValueRulingTests` (hits), and `Platform/PerFrameAllocationTests` (misses on every `TryGet` read, `GetInt32`, `GetRaw` and the `TokenPath` reads on a hit, and a reload that changes no resolved value raising no event), all with `Allocation.Least`. The paths were already allocation-free, so the new guards were green at once; an allocation injected into the measured loop turns each red (32 bytes per iteration, and two events for a reload that changes a value).

### F14.3 Optimizations with oracles

- [x] T14.3.1 For each optimization the baseline justifies, keep the replaced implementation as a test oracle (`Reference*`/`*EquivalenceTests`) and add a mutation that turns the equivalence test red. **Accept:** each optimization PR has its oracle test and before/after numbers.
  - Done for the D-08 number code, the optimizations the first baseline justified: the parser rounds lexemes of at most 19 significant digits with decimal exponents from -27 to 19 exactly on 128-bit integers (`Fixed128`, integer-only, so x87 extended precision and C++ contraction cannot matter; Clinger's floating-point fast path was rejected because a `(double)` cast rounds the result of an x87 extended-precision product a second time), and the formatter runs the same Burger and Dybvig steps on `Fixed128` whenever every intermediate fits, writing into `stackalloc` buffers. The `BigInteger` paths stay as the fallback and as the oracles (`NumberParser.TryParseExact`, `ShortestFormatter.FormatExact`), compared bit for bit by `NumberParserEquivalenceTests` and `ShortestFormatterEquivalenceTests` (seeded, over 2 million inputs per target, halfway points included, plus fixed rows for binade carries and the window edges) with `Fixed128Tests` pinning every 128-bit operation against `BigInteger`; dropping the parser's sticky bit or its binade carry, the formatter's inclusive bound or a multiply overflow check each turns them red on net10.0 and net48. Before and after numbers: `benchmarks/README.md`, Baseline. A later optimization follows the same rule.

- [x] T14.3.2 Patch the snapshot for a simple edit instead of resolving the set again. Since Phase 07 (F07.5) every applied edit to a document in a token set costs one full resolve of the set, the price of live queries, handles and events (accepted on PR #46; `LayerEditTests` bounds an edit at about one resolve, and a 400-group `$extends` file costs about 77 MB per edit). Add an incremental path: a number-to-number `SetValue` on a layer whose token nothing aliases, points into (`$ref`) or inherits (`$extends`) patches the snapshot, its handle states and the listing in place and raises the same events, without a full resolve; every other edit keeps the full resolve. **Accept:** the full resolve is kept as the oracle (an equivalence test over random edits compares the patched snapshot, its `Errors`, handle states and raised events with a full resolve's, and a mutation turns it red); the allocation of such an edit on the `LayerEditTests` fixture drops to a stated small bound.

  - Done: `TokenSet.DocumentEdited` patches when `SetValue` set a number over a number on a token that is a literal number written in the edited layer and winning the merge, that no alias, `$ref`, composite sub-value or inherited copy depends on (a set built once per resolution and shared by its patches), on a layer read from its current content with no resolution finding after the value on its line. The patch is copy-on-write: a new `ResolvedToken` and copies of the groups on the path from the root, everything else shared, so the previous state stays whole for readers, the diff and the last-good carry; the layer's errors are listed again with its new load errors, handles are refreshed, and the events come from comparing the one token. A patch costs the groups on its path and the token list, never a resolve. Oracle: `IncrementalEditTests` runs 200 seeded edits against a fresh full resolve after each (listing, values, raw text, errors, handles) and against a set with patching off (events); dropping the error re-listing, the dependency check or the same-line rule each turns it red. `LayerEditTests` is back to its 4 MB bound for an override literal over a 400-group `$extends` base (77 MB with a full resolve).

### F14.4 Regression check

- [x] T14.4.1 Register a benchmark run in CI (scheduled or manual) or the `/release` skill, comparing against the baseline with a stated tolerance. **Accept:** registered with its exact command (a check nobody remembers to run does not exist). Done: `.github/workflows/benchmarks.yml` (manual dispatch, on demand after a change to a hot path, and a `/release` step) runs the commands in `benchmarks/README.md`, Regression check; `eng/Test-BenchmarkRegression.ps1` compares allocations with `benchmarks/regression-baseline.json`: at most 10% plus 64 bytes over, zero stays zero. Seen red on a copy of a run with an injected allocation and a 20% larger allocation; green on the run itself.

### F14.5 Stream-load allocation

The `LoadBenchmarks` baseline (`benchmarks/README.md`) shows `TokenDocument.Load` from a `Stream` allocating 3.2 to 4.2 times the file size (12.2 MB for the 3.8 MB file): the growing `MemoryStream`, its `ToArray` copy and the 16 KB read chunk. Sizing the buffer up front from a seekable stream's remaining length would bring it close to the span path. Follows F14.3's oracle rule; a non-seekable stream and a stream whose length is wrong must still load exactly its bytes.

- [x] T14.5.1 Write the failing tests (platforms, round trip): loading from a seekable stream allocates at most a stated small multiple of the file size (`GC.GetAllocatedBytesForCurrentThread` on `net10.0`); seekable, non-seekable, one-byte-per-read and wrong-length streams (`Length` too short or too long, a non-zero `Position`) keep exactly the input bytes and report the same errors as the span path. **Accept:** red on the allocation bound only.
- [x] T14.5.2 Size the read buffer from `Length - Position` when the stream can seek, falling back to the growing buffer otherwise or when the stream has more bytes than its length said. **Accept:** tests green on `net10.0` and the `net48` host; `LoadStream` before and after numbers recorded in `benchmarks/README.md`.

## Done when

- Baseline recorded; per-frame allocation guards green in the normal suite; regression check registered; `CHANGELOG.md` updated if public behavior changed.

## Decisions

- Decided by recommendation under the owner's 2026-11-30 delegation (stands until the owner reverses it): the per-read baseline is the measured one, about 49 ns for `GetSingle` by path (4.7 times a dictionary lookup); a handle is the per-frame path. `PendingScenarios.cs` is deleted, since no scenario waits for library code.
- The regression check compares allocations only, not time ratios: `--job short` timings on a shared runner are too noisy for a 1.5x tolerance, the Benchmarks workflow had never run, and allocations are deterministic. It runs on demand, not before each release.

## Open questions

- [x] What per-read cost is acceptable for FRB2 on mobile and web? Recommendation: within 2x of a dictionary lookup for `GetSingle`, a field read plus a volatile load for `handle.Value`. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): `GetSingle` within 2x of a dictionary lookup; `handle.Value` a field read plus a volatile load. Then, against the measurement (`benchmarks/README.md`), about 49 ns per path read, 4.7 times a dictionary lookup, was accepted as the baseline under the same delegation; `handle.Value` meets its budget.
