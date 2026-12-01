# AmberIndex benchmarks

BenchmarkDotNet (MIT) harness for Phase 14 ([plan/done/phase-14-benchmarks-performance.md](../plan/done/phase-14-benchmarks-performance.md)). The project is never packed and is not a test project: it is in `AmberIndex.slnx` so the normal build keeps it compiling, and `dotnet test` skips it.

## Running

Always Release. From the repository root:

```bash
# Everything (net10.0)
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*'

# The netstandard2.0 asset, as Unity and other older runtimes run it (Windows: .NET Framework 4.8 host)
dotnet run -c Release -f net48 --project benchmarks/AmberIndex.Benchmarks -- --filter '*'

# One class, or a quick check that the harness works (fewer iterations, wider error bars)
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*JsonNumber*' --job short

# List the benchmarks without running them
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --list flat
```

`--filter` takes globs over `Namespace.Class.Method`. Results (Markdown, CSV, HTML) go to `BenchmarkDotNet.Artifacts/results/` under the working directory, which git ignores. `net48` is built only on Windows unless `AmberIndexNetFrameworkHost=true` is set, as for the test project. Like the test project, its build swaps System.Text.Json and its dependencies from their `lib/net462` builds (NuGet's pick for a .NET Framework process) to the `lib/netstandard2.0` builds Unity runs (`AmberIndexUseNetStandardAssets` in the csproj), except System.Buffers, which BenchmarkDotNet's own dependencies pin to its `lib/net462` build; `LoadBenchmarks` fails its setup if any other swapped assembly loads as a .NET Framework build. Close other heavy programs while measuring, and keep the laptop on mains power.

## Reading the results

- **Mean** is the time per operation. The number benchmarks run over 4,096 inputs per call with `OperationsPerInvoke`, so their Mean is the time per number; the mixes are described in `Numbers/NumberMixes.cs`.
- **Error** is half the 99.9% confidence interval and **StdDev** the spread. With `--job short` (3 iterations) Error is often larger than the differences you care about; use the default job for numbers you record or compare.
- **Allocated** is managed bytes allocated per operation (`MemoryDiagnoser` is on for every class); `-` means zero. **Gen0** is collections per 1,000 operations.
- **Ratio** compares with the `Baseline = true` method of the same class. `TokenPathLookupBenchmarks` uses the same lookup keyed by plain strings; `LoadBenchmarks` uses a plain `JsonDocument` parse of the same bytes (comments skipped and trailing commas allowed, as `TokenDocument.Load` accepts them) as its baseline, the floor AmberIndex's load is measured against. `JsonDocument` rents its buffers from `ArrayPool` and returns them on `Dispose`, so its Allocated is near zero and the Alloc Ratio column of that class says nothing; compare Allocated with the file size instead.
- A number means nothing without its machine: record every result with the BenchmarkDotNet header (CPU, OS, runtime, JIT) and the date, as below.

## Scenarios

| Class | Measures |
|---|---|
| `JsonNumberParseBenchmarks` | D-08 `TryParseDouble`/`TryParseSingle` over three mixes: short decimals, long and hard cases, every number in the GitHub Primer fixture |
| `JsonNumberFormatBenchmarks` | D-08 `FormatDouble`/`FormatSingle` over the same mixes |
| `RawTokenValueBenchmarks` | `RawTokenValue` construction (classifying and known-kind), `Kind`, `GetRawText`, for a number, an alias and a color object |
| `TokenPathBenchmarks` | `TokenPath.TryParse` and `TryParseAlias` (2 and 8 segments), segment enumeration, `OrdinalComparer` equality and hash code |
| `TokenPathLookupBenchmarks` | A hit lookup in a 5,000-entry `Dictionary<TokenPath, int>` (`OrdinalComparer`, the synthetic generator's paths), against a `Dictionary<string, int>` baseline |
| `TokenSetReadBenchmarks` | `handle.Value` (a `Single` handle), `TokenSet.GetSingle` on a hit and `TryGetSingle` on a miss, over a three-level path |
| `LoadBenchmarks` | `TokenDocument.Load` from a span, a `MemoryStream` and a string, lenient and `Strict`, over synthetic files of 100, 5,000 and 50,000 tokens (`Support/SyntheticTokenFile.cs`, seeded SplitMix64), the 5,000-token file with a comment and a trailing comma per ten tokens (`Trivia5000`, the trivia path), and the GitHub Primer fixture (165 KB) (load only; `ResolveBenchmarks` adds resolution) |
| `ResolveBenchmarks` | Load plus resolve (`TokenSet.AddLayer` on a fresh document) and load, resolve and list (`GetTokens`), against the load alone, over the 100, 5,000 and 50,000-token files and Primer |
| `ReadBenchmarks` | The per-frame reads on a resolved 5,000-token set, against a `Dictionary<string, double>` lookup: `handle.Value`, `ApplyPendingChanges` with nothing pending, `GetSingle` on a literal, an alias and by `TokenPath`, `TryGetSingle` on a miss, `GetDimension` and `GetColor` |
| `EditBenchmarks` | `SetValue` from one number to another, `SetRawValue` of a `color` and `Save`, on the 5,000 and 50,000-token files (each edit alternates between two values, so every call applies) |
| `ReloadBenchmarks` | `TokenSet.Reload` of the 5,000 and 50,000-token layer with one number changed (one set event and one handle event) and with the same bytes (no event) |

Every T14.1.1 scenario has a benchmark. Each class checks in its `[GlobalSetup]` that it measures what it says (no errors, edits applied, the expected events), and `LoadBenchmarks` also checks the synthetic generator in its `[GlobalSetup]` (a golden 12-token file, determinism, valid JSON, exact token count, aliases only to earlier tokens) and that every entry point loads its input with no errors (lenient), the expected `StrictJsonViolation` count (`Strict`) and the exact input bytes; a failed check fails the run. `ReadBenchmarks`, `EditBenchmarks` and `ReloadBenchmarks` pick their tokens from the middle of the file by what the generator wrote there (`SyntheticTokenFile.FindFrom`).

## Regression check

`eng/Test-BenchmarkRegression.ps1` compares a run with `regression-baseline.json` (T14.4.1). It checks allocated bytes per operation only, which are deterministic: they may grow at most 10% plus 64 bytes and must stay zero where the baseline is zero (the per-frame reads). Times are not checked: `--job short` timings on a shared runner are too noisy for a gate, so the earlier time-ratio check (each `ReadBenchmarks` read against `DictionaryHit`, 1.5 times) was removed. `regression-baseline.json` still carries that check's `ratio` fields; the script ignores them, and the next `-Update` drops them. It is a `/release` step, and runs on demand after a change to a hot path, through the **Benchmarks** workflow (`.github/workflows/benchmarks.yml`, run by hand) or locally:

```bash
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*.ReadBenchmarks.*' '*.ResolveBenchmarks.*' '*.EditBenchmarks.*' '*.ReloadBenchmarks.*' '*.LoadBenchmarks.*' --job short --exporters json --artifacts artifacts/benchmarks
pwsh eng/Test-BenchmarkRegression.ps1 artifacts/benchmarks/results
```

Run it from the repository root: BenchmarkDotNet looks for the benchmark project under the working directory and refuses when it finds more than one copy. For a change meant to cost more (or after an optimization), rewrite the baseline in that change with `pwsh eng/Test-BenchmarkRegression.ps1 artifacts/benchmarks/results -Update`. The current baseline is a `net10.0` run on the machine below, 2026-11-30.

## Baseline (AMD Ryzen 7 5800X, 2026-11-29)

Number and `TokenPath` benchmarks, `--job short` (3 warmup and 3 measured iterations), so treat the Error column seriously; this proves the harness works rather than fixing a regression baseline.

```
BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.9974)
AMD Ryzen 7 5800X 3.80GHz, 1 CPU, 16 logical and 8 physical cores
.NET SDK 10.0.404
  [Host]   : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1  WarmupCount=3
```

### Number parser and formatter (T14.3.1)

Before is `main` at 4a2f7ea (every non-integer lexeme parsed on the `BigInteger` path; every format on `BigInteger` with a `byte[]` and a `StringBuilder`); after is the exact 128-bit fast paths (`Fixed128`: short decimals in the parser, the same Burger and Dybvig steps in the formatter, the `BigInteger` path kept as fallback and as the test oracle). Both runs on the same machine and day, `--job short`. Mean (Error) per number; allocation per number.

The parser rows describe the current code. The formatter's 128-bit path was removed later (formatting runs only on edits, where its gain was invisible; parsing runs on every reload), so a number written by an edit is formatted by the exact `BigInteger` algorithm alone: the `Format*` After columns are history and the formatter's current cost has not been measured again.

| Method         | Mix    | Before             | After             | Before alloc | After alloc |
|--------------- |------- |-------------------:|------------------:|-------------:|------------:|
| TryParseDouble | Short  |   59.81 (79.09) ns |  26.23 (36.13) ns |         36 B |           - |
| TryParseSingle | Short  |  54.02 (148.63) ns |   24.91 (8.41) ns |            - |           - |
| TryParseDouble | Long   |  590.89 (771.3) ns | 352.22 (150.0) ns |        387 B |       313 B |
| TryParseSingle | Long   |  423.65 (943.2) ns | 351.53 (437.9) ns |        282 B |       230 B |
| TryParseDouble | Primer |  225.69 (609.9) ns |  53.70 (86.84) ns |        201 B |           - |
| TryParseSingle | Primer |  190.81 (170.5) ns |  43.39 (30.49) ns |        156 B |           - |
| FormatDouble   | Short  |    307.3 (650.0) ns |   37.44 (7.99) ns |        464 B |        28 B |
| FormatSingle   | Short  |    125.4 (266.0) ns |  36.49 (17.73) ns |        164 B |        28 B |
| FormatDouble   | Long   | 2,283.5 (2,129.6) ns | 1,876.2 (2,541.8) ns |     4272 B |      3256 B |
| FormatSingle   | Long   |   579.6 (1,032.4) ns |  202.78 (142.8) ns |        744 B |       268 B |
| FormatDouble   | Primer | 1,209.8 (1,063.8) ns |  177.64 (158.6) ns |       1716 B |        48 B |
| FormatSingle   | Primer |    211.8 (107.1) ns |   96.46 (25.64) ns |        206 B |        37 B |

The parser's remaining allocation, in the `Long` mix, is the `BigInteger` fallback for lexemes of more than 19 significant digits or decimal exponents outside -27 to 19, where the 128-bit integers would overflow.

`TokenPath` (net10.0, same header). The lookup Mean is per lookup (`OperationsPerInvoke` = 5,000); lookup keys are separate string instances, so equality compares characters.

| Method                     | Length | Mean      | Error     | StdDev    | Gen0   | Allocated |
|--------------------------- |------- |----------:|----------:|----------:|-------:|----------:|
| TryParse                   | Short  | 16.439 ns | 14.998 ns | 0.8221 ns |      - |         - |
| TryParseAlias              | Short  | 24.521 ns | 22.658 ns | 1.2420 ns | 0.0029 |      48 B |
| EnumerateSegments          | Short  |  7.978 ns | 28.481 ns | 1.5611 ns |      - |         - |
| OrdinalComparerEquals      | Short  |  3.673 ns |  5.328 ns | 0.2920 ns |      - |         - |
| OrdinalComparerGetHashCode | Short  |  7.355 ns | 13.036 ns | 0.7145 ns |      - |         - |
| TryParse                   | Long   | 61.892 ns | 41.687 ns | 2.2850 ns |      - |         - |
| TryParseAlias              | Long   | 76.877 ns | 40.927 ns | 2.2433 ns | 0.0081 |     136 B |
| EnumerateSegments          | Long   | 43.916 ns | 26.782 ns | 1.4680 ns |      - |         - |
| OrdinalComparerEquals      | Long   |  4.508 ns |  9.067 ns | 0.4970 ns |      - |         - |
| OrdinalComparerGetHashCode | Long   | 33.255 ns | 10.254 ns | 0.5621 ns |      - |         - |

| Method                    | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|-------------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| StringDictionaryLookup    | 11.47 ns | 13.98 ns | 0.766 ns |  1.00 |    0.08 |         - |          NA |
| TokenPathDictionaryLookup | 16.38 ns | 15.28 ns | 0.838 ns |  1.43 |    0.10 |         - |          NA |

The number benchmarks on the `netstandard2.0` asset (same machine and date, same before and after; as above, the `Format*` After columns are history):

```
  [Host]   : .NET Framework 4.8 (4.8.10008.0), X64 RyuJIT VectorSize=256
  ShortRun : .NET Framework 4.8 (4.8.10008.0), X64 RyuJIT VectorSize=256
```

| Method         | Mix    | Before               | After                | Before alloc | After alloc |
|--------------- |------- |---------------------:|---------------------:|-------------:|------------:|
| TryParseDouble | Short  |    277.2 (80.21) ns |    81.22 (152.4) ns |        177 B |           - |
| TryParseSingle | Short  |    230.6 (213.8) ns |    83.54 (212.9) ns |        146 B |           - |
| TryParseDouble | Long   | 1,337.1 (1,543.6) ns |    772.44 (406.0) ns |       1020 B |       804 B |
| TryParseSingle | Long   |  1,322.6 (875.4) ns |    689.53 (382.8) ns |        881 B |       674 B |
| TryParseDouble | Primer |    824.0 (717.4) ns |    125.82 (199.4) ns |        499 B |           - |
| TryParseSingle | Primer |    894.7 (722.5) ns |    113.76 (43.74) ns |        480 B |           - |
| FormatDouble   | Short  |  1,173.9 (580.4) ns |     213.4 (437.8) ns |        594 B |        32 B |
| FormatSingle   | Short  |    487.6 (563.4) ns |     186.6 (35.04) ns |        227 B |        32 B |
| FormatDouble   | Long   | 4,451.3 (1,197.3) ns | 3,362.7 (5,448.2) ns |       4567 B |      3403 B |
| FormatSingle   | Long   |  1,412.9 (689.9) ns |     681.9 (541.3) ns |        875 B |       292 B |
| FormatDouble   | Primer | 3,099.8 (1,028.3) ns |     830.1 (414.6) ns |       1966 B |        51 B |
| FormatSingle   | Primer |  1,106.1 (558.7) ns |    454.2 (68.88) ns |        282 B |        41 B |

### TokenDocument.Load (T14.1.1)

`LoadBenchmarks` on `main` at 6558571 (load is UTF-8 validation plus one `Utf8JsonReader` pass that records errors; no tree and no resolution yet), `--job short`, same machine and date and the same `net10.0` header as above. The synthetic files are about 8 KB, 381 KB and 3.8 MB (about 76 bytes per token); `Trivia5000` adds 1,000 comments and 1,000 trailing commas to the 5,000-token file; Primer is 164,899 bytes. Each cell is Mean (Error) and, for the loads, the ratio to `JsonDocumentParse`.

| Method | Tokens100 | Tokens5000 | Tokens50000 | Trivia5000 | Primer |
|---|---:|---:|---:|---:|---:|
| JsonDocumentParse | 19.16 us (0.624 us) | 1,325.08 us (5,103.934 us) | 12,807.86 us (9,900.761 us) | 1,085.41 us (570.770 us) | 417.16 us (986.760 us) |
| LoadSpan | 22.54 us (75.978 us), 1.18 | 1,124.14 us (1,375.627 us), 0.88 | 8,693.14 us (5,478.684 us), 0.68 | 1,187.59 us (2,662.102 us), 1.09 | 468.20 us (689.160 us), 1.14 |
| LoadSpanStrict | 20.32 us (32.857 us), 1.06 | 1,294.62 us (717.302 us), 1.01 | 11,184.73 us (1,702.126 us), 0.87 | 1,502.01 us (2,923.578 us), 1.38 | 591.60 us (216.166 us), 1.44 |
| LoadStream | 18.90 us (14.878 us), 0.99 | 1,317.70 us (611.918 us), 1.03 | 12,404.89 us (7,987.117 us), 0.97 | 1,057.37 us (389.783 us), 0.97 | 450.44 us (409.832 us), 1.09 |
| LoadStreamStrict | 18.63 us (1.961 us), 0.97 | 1,434.33 us (1,134.147 us), 1.12 | 11,854.79 us (4,395.308 us), 0.93 | 1,480.83 us (1,404.688 us), 1.37 | 425.82 us (56.002 us), 1.03 |
| LoadString | 20.85 us (32.150 us), 1.09 | 1,016.83 us (1,651.771 us), 0.79 | 9,131.68 us (733.721 us), 0.71 | 1,053.82 us (1,153.097 us), 0.97 | 501.46 us (280.359 us), 1.22 |
| LoadStringStrict | 19.38 us (13.725 us), 1.01 | 997.10 us (131.937 us), 0.78 | 9,824.83 us (3,548.469 us), 0.77 | 1,667.85 us (1,983.912 us), 1.54 | 576.95 us (152.334 us), 1.40 |

| Allocated | Tokens100 | Tokens5000 | Tokens50000 | Trivia5000 | Primer |
|---|---:|---:|---:|---:|---:|
| JsonDocumentParse | 72 B | 72 B | 72 B | 72 B | 72 B |
| LoadSpan | 8112 B | 381056 B | 3834669 B | 388456 B | 165018 B |
| LoadSpanStrict | 8144 B | 381102 B | 3834701 B | 477518 B | 165050 B |
| LoadStream | 32656 B | 1430093 B | 12223806 B | 1437567 B | 689635 B |
| LoadStreamStrict | 32688 B | 1430125 B | 12223777 B | 1526566 B | 689787 B |
| LoadString | 8112 B | 381056 B | 3834669 B | 388456 B | 165018 B |
| LoadStringStrict | 8144 B | 381088 B | 3834701 B | 477502 B | 165050 B |

The same on the `netstandard2.0` asset, with System.Text.Json's `netstandard2.0` build:

```
  [Host]   : .NET Framework 4.8 (4.8.10008.0), X64 RyuJIT VectorSize=256
  ShortRun : .NET Framework 4.8 (4.8.10008.0), X64 RyuJIT VectorSize=256
```

| Method | Tokens100 | Tokens5000 | Tokens50000 | Trivia5000 | Primer |
|---|---:|---:|---:|---:|---:|
| JsonDocumentParse | 143.05 us (40.98 us) | 6,599.12 us (8,997.95 us) | 65,202.21 us (72,242.85 us) | 6,392.99 us (6,296.64 us) | 2,457.71 us (1,857.60 us) |
| LoadSpan | 95.09 us (341.27 us), 0.66 | 5,059.13 us (983.92 us), 0.77 | 51,221.71 us (46,448.06 us), 0.79 | 5,148.53 us (1,831.73 us), 0.81 | 1,843.87 us (2,515.68 us), 0.75 |
| LoadSpanStrict | 106.86 us (141.88 us), 0.75 | 4,935.90 us (1,221.09 us), 0.75 | 55,637.83 us (48,340.65 us), 0.86 | 5,401.37 us (3,513.85 us), 0.85 | 1,722.56 us (1,960.07 us), 0.70 |
| LoadStream | 113.40 us (122.24 us), 0.79 | 4,759.93 us (10,558.68 us), 0.72 | 51,273.68 us (44,390.39 us), 0.79 | 5,271.39 us (5,795.07 us), 0.83 | 1,762.31 us (3,665.64 us), 0.72 |
| LoadStreamStrict | 115.30 us (29.11 us), 0.81 | 5,034.61 us (3,019.06 us), 0.77 | 54,482.27 us (25,818.24 us), 0.84 | 5,712.67 us (5,587.00 us), 0.90 | 1,829.38 us (5,036.80 us), 0.75 |
| LoadString | 111.63 us (236.21 us), 0.78 | 4,951.77 us (3,743.48 us), 0.75 | 56,229.66 us (32,085.61 us), 0.86 | 4,995.73 us (9,294.72 us), 0.78 | 1,794.64 us (3,743.88 us), 0.73 |
| LoadStringStrict | 116.24 us (89.68 us), 0.81 | 5,077.68 us (6,670.47 us), 0.77 | 54,450.20 us (65,809.45 us), 0.84 | 5,803.67 us (11,440.15 us), 0.91 | 1,912.80 us (2,175.35 us), 0.78 |

| Allocated | Tokens100 | Tokens5000 | Tokens50000 | Trivia5000 | Primer |
|---|---:|---:|---:|---:|---:|
| JsonDocumentParse | 72 B | 0 B | 14680472 B | 0 B | 64 B |
| LoadSpan | 8170 B | 382325 B | 3834552 B | 389725 B | 165328 B |
| LoadSpanStrict | 8213 B | 382276 B | 3834552 B | 478353 B | 165328 B |
| LoadStream | 32815 B | 1435377 B | 12224947 B | 1443137 B | 690816 B |
| LoadStreamStrict | 32858 B | 1435497 B | 12225083 B | 1530196 B | 690816 B |
| LoadString | 8170 B | 381601 B | 3834552 B | 389001 B | 165328 B |
| LoadStringStrict | 8213 B | 381665 B | 3834552 B | 477764 B | 165328 B |

What the numbers say:

- **Load costs about what a `JsonDocument` parse costs.** On `net10.0` it is 0.68 to 1.54 times the baseline, mostly within the short job's error; on `net48` it is 0.66 to 0.91 times. Load reads every byte twice, once in the byte-at-a-time `Utf8Validator` (one implementation on every target, since `Utf8.IsValid` does not exist on `netstandard2.0`) and once in `Utf8JsonReader`, so the validator is the first place to look if load time matters. `net48` is 4 to 6 times slower than `net10.0` for both.
- **Span and string loads allocate the file once**: the exact-size source copy plus about 120 bytes (164,899 bytes of Primer cost 165,018). That is about 76 bytes per synthetic token, against the near-zero `Allocated` of `JsonDocument`, which rents pooled buffers and returns them on `Dispose` (so its Alloc Ratio is meaningless). A file above 85,000 bytes is one large-object-heap allocation per load (the Gen2 column), which matters for frequent reloads in a game runtime.
- **Stream loads allocate 3.2 to 4.2 times the file size** (1.43 MB for the 381 KB file, 12.2 MB for 3.8 MB, 32 KB for 8 KB): a growing `MemoryStream`, its `ToArray` copy and the 16 KB read chunk. F14.5 sizes the buffer from a seekable stream's remaining length; see Stream load buffer below.
- **`Strict` has no cost this run can resolve when there are no violations**, and costs about 89 bytes per reported violation (`Trivia5000`: 1,000 comments and 1,000 trailing commas add 89 KB). On `Trivia5000` it takes 1.3 to 1.6 times the lenient load on `net10.0` (about 1.1 on `net48`), for collecting, sorting and positioning 2,000 `TokenError`s. Lenient loads of `Trivia5000` cost the same as `Tokens5000`.
- On `net48` the `JsonDocument` baseline allocates 14.7 MB at 50,000 tokens, most likely because its buffers for a 3.8 MB file exceed the largest array the .NET Framework `ArrayPool.Shared` pools (1 MB), so each rent allocates. `net48` allocation figures come from AppDomain monitoring and are coarse (some baseline rows read 0 B).

### Stream load buffer (T14.5.2)

`LoadSpan`, `LoadStream` and `LoadStreamStrict` before and after F14.5, same machine and date, `--job short`, the same headers as above. Before is `main` at bf0114b (a growing `MemoryStream` filled in 16 KB chunks, then `ToArray`); after is `Utf8Source.ReadAll`, which sizes one exact array from `Length - Position` when the stream can seek and falls back to a growing buffer, trimmed to the content, when it cannot, when `Length` or `Position` throws, when the length is above 64 MB, or when the stream holds more bytes than its length said (`ReferenceStreamRead` in the test project keeps the old read as the oracle). Mean (Error) and allocation per load. The before runs shared the machine with test builds for part of their time, so compare the Mean columns with care; the allocation figures are deterministic.

| Method | Input | Before | After | Before alloc | After alloc |
|---|---|---:|---:|---:|---:|
| LoadSpan | Tokens100 | 27.84 us (6.453 us) | 29.27 us (7.941 us) | 7.92 KB | 7.92 KB |
| LoadStream | Tokens100 | 28.39 us (3.539 us) | 30.31 us (7.436 us) | 31.89 KB | 7.95 KB |
| LoadStreamStrict | Tokens100 | 24.27 us (32.159 us) | 22.54 us (4.348 us) | 31.92 KB | 7.98 KB |
| LoadSpan | Tokens5000 | 1,270.56 us (1,535.344 us) | 1,012.29 us (1,102.676 us) | 372.15 KB | 372.13 KB |
| LoadStream | Tokens5000 | 1,606.21 us (211.928 us) | 1,349.85 us (289.791 us) | 1396.59 KB | 372.85 KB |
| LoadStreamStrict | Tokens5000 | 1,601.69 us (663.196 us) | 1,406.97 us (886.267 us) | 1396.93 KB | 372.92 KB |
| LoadSpan | Tokens50000 | 13,478.45 us (2,003.596 us) | 12,241.20 us (10,323.824 us) | 3744.79 KB | 3744.79 KB |
| LoadStream | Tokens50000 | 16,008.11 us (26,755.392 us) | 12,869.17 us (16,007.261 us) | 11937.3 KB | 3744.95 KB |
| LoadStreamStrict | Tokens50000 | 16,740.99 us (23,562.584 us) | 14,250.22 us (4,085.674 us) | 11937.31 KB | 3745.26 KB |
| LoadSpan | Trivia5000 | 1,157.20 us (856.711 us) | 1,696.15 us (257.753 us) | 379.35 KB | 379.35 KB |
| LoadStream | Trivia5000 | 1,237.94 us (1,869.462 us) | 1,496.73 us (238.995 us) | 1403.8 KB | 380.1 KB |
| LoadStreamStrict | Trivia5000 | 1,443.92 us (1,439.096 us) | 2,017.54 us (442.928 us) | 1490.88 KB | 466.99 KB |
| LoadSpan | Primer | 417.20 us (416.122 us) | 593.90 us (881.984 us) | 161.15 KB | 161.15 KB |
| LoadStream | Primer | 458.05 us (164.227 us) | 489.31 us (1,306.390 us) | 673.47 KB | 161.18 KB |
| LoadStreamStrict | Primer | 595.70 us (161.877 us) | 486.12 us (167.568 us) | 674.72 KB | 161.21 KB |

The same on the `netstandard2.0` asset (.NET Framework 4.8 host):

| Method | Input | Before | After | Before alloc | After alloc |
|---|---|---:|---:|---:|---:|
| LoadSpan | Tokens100 | 109.1 us (111.71 us) | 97.70 us (201.27 us) | 7.98 KB | 7.98 KB |
| LoadStream | Tokens100 | 107.6 us (59.84 us) | 84.29 us (105.42 us) | 32.05 KB | 8.01 KB |
| LoadStreamStrict | Tokens100 | 112.0 us (83.17 us) | 84.87 us (143.56 us) | 32.09 KB | 8.05 KB |
| LoadSpan | Tokens5000 | 5,332.7 us (4,027.59 us) | 3,952.45 us (7,853.15 us) | 373.13 KB | 373.23 KB |
| LoadStream | Tokens5000 | 5,511.9 us (6,003.35 us) | 4,637.08 us (2,930.83 us) | 1401.8 KB | 373.26 KB |
| LoadStreamStrict | Tokens5000 | 6,026.2 us (1,493.70 us) | 4,841.12 us (6,168.19 us) | 1401.55 KB | 373.28 KB |
| LoadSpan | Tokens50000 | 52,184.2 us (60,449.15 us) | 61,157.60 us (26,299.77 us) | 3744.68 KB | 3744.68 KB |
| LoadStream | Tokens50000 | 49,433.4 us (104,570.89 us) | 58,162.62 us (9,952.56 us) | 11938.55 KB | 3744.68 KB |
| LoadStreamStrict | Tokens50000 | 50,736.1 us (39,971.94 us) | 52,811.59 us (79,822.06 us) | 11938.83 KB | 3744.68 KB |
| LoadSpan | Trivia5000 | 5,456.1 us (4,157.32 us) | 4,928.61 us (3,849.51 us) | 380.17 KB | 380.36 KB |
| LoadStream | Trivia5000 | 4,109.9 us (1,489.58 us) | 4,572.90 us (7,713.38 us) | 1409.02 KB | 380.49 KB |
| LoadStreamStrict | Trivia5000 | 6,921.6 us (9,087.88 us) | 4,762.80 us (2,086.53 us) | 1494.17 KB | 467.55 KB |
| LoadSpan | Primer | 1,774.6 us (2,350.06 us) | 1,471.47 us (3,848.48 us) | 161.44 KB | 161.45 KB |
| LoadStream | Primer | 1,488.7 us (1,101.34 us) | 1,335.33 us (1,012.59 us) | 674.63 KB | 161.45 KB |
| LoadStreamStrict | Primer | 1,778.7 us (5,835.96 us) | 1,394.90 us (1,549.70 us) | 674.63 KB | 161.45 KB |

A seekable stream now allocates within 1 KB of what the span route allocates (32 bytes more for most inputs on `net10.0`, the one-byte read that confirms the length was right): 3.83 MB instead of 12.2 MB for the 3.8 MB file and 165 KB instead of 690 KB for Primer, on both targets. The time difference is inside the short job's error. A non-seekable stream still grows a buffer, doubling from 16 KB, which allocates up to about four times the content plus the final exact copy; so does a stream whose `Length` is too short, refused, or above the 64 MB up-front cap.

### Token set reads (T07.1.2)

`TokenSetReadBenchmarks`, `net10.0`, 2026-11-30, `--job short`, the same machine and headers as above. A handle reads its value from the set's current state with one volatile read and one array read; a lookup by path walks the path one name at a time.

| Method | Mean | Error | Allocated |
|---|---:|---:|---:|
| HandleValue | 0.8328 ns | 2.4616 ns | - |
| GetSingleHit | 72.4380 ns | 32.0777 ns | - |
| TryGetSingleMiss | 36.1441 ns | 110.2475 ns | - |

### Token sets: reads, resolve, edits and reload (T14.1.1)

`phase-14-benchmarks` on top of `develop` at 41d15be (Phases 02, 03, 07 and 10), 2026-11-30, the same machine as above with nothing else running. `ReadBenchmarks` ran with the default job (`DefaultJob`, .NET 10.0.15, X64 RyuJIT x86-64-v3, .NET SDK 10.0.404); the other classes with `--job short`. Each cell is Mean (Error); the reads allocate nothing on either target.

`ReadBenchmarks`, a resolved 5,000-token set, ratio to a `Dictionary<string, double>` hit by the same path:

| Method | net10.0 | net48 (`--job short`) |
|---|---:|---:|
| DictionaryHit | 10.57 ns (0.42 ns) | 29.28 ns (37.44 ns) |
| HandleValue | 0.71 ns (0.08 ns), 0.07 | 3.08 ns (4.98 ns), 0.11 |
| ApplyPendingChangesIdle | 3.30 ns (0.13 ns), 0.32 | 33.01 ns (125.18 ns), 1.13 |
| GetSingleHit | 49.21 ns (1.39 ns), 4.72 | 149.04 ns (163.10 ns), 5.11 |
| GetSingleAliasHit | 48.21 ns (1.82 ns), 4.63 | 145.72 ns (554.40 ns), 4.99 |
| GetSingleTokenPathHit | 48.15 ns (1.76 ns), 4.62 | 159.96 ns (178.41 ns), 5.48 |
| TryGetSingleMiss | 43.12 ns (1.98 ns), 4.14 | 134.39 ns (136.63 ns), 4.61 |
| GetDimensionHit | 47.78 ns (1.82 ns), 4.59 | 151.77 ns (425.68 ns), 5.20 |
| GetColorHit | 48.52 ns (2.02 ns), 4.66 | 160.24 ns (412.27 ns), 5.49 |

A handle read is a field read plus a volatile load, as the open question recommends; a read by path walks the path one name at a time and costs about 4.7 times a dictionary lookup, outside the open question's suggested 2 times; that measurement (about 49 ns) is the accepted baseline (`project_decisions.md`), since a handle is the per-frame path.

`ResolveBenchmarks`, ratio to the load alone, with what each allocates:

| Method | Tokens100 | Tokens5000 | Tokens50000 | Primer |
|---|---:|---:|---:|---:|
| LoadOnly (net10.0) | 93.23 us, 114 KB | 4,691.90 us, 5,498 KB | 133,570.78 us, 54,998 KB | 1,167.28 us, 940 KB |
| LoadAndResolve (net10.0) | 285.38 us, 3.06, 251 KB | 18,399.80 us, 3.96, 11,943 KB | 317,247.38 us, 2.38, 118,189 KB | 1,462.51 us, 1.26, 1,824 KB |
| LoadResolveAndList (net10.0) | 270.60 us, 2.90, 264 KB | 24,540.29 us, 5.28, 12,635 KB | 262,081.57 us, 1.96, 124,856 KB | 1,630.11 us, 1.40, 1,911 KB |
| LoadOnly (net48) | 277.6 us, 117 KB | 13,972.5 us, 5,629 KB | 207,925.1 us, 56,351 KB | 3,028.1 us, 961 KB |
| LoadAndResolve (net48) | 714.3 us, 2.59, 261 KB | 44,314.5 us, 3.20, 12,438 KB | 475,118.1 us, 2.31, 123,107 KB | 5,201.9 us, 1.74, 1,902 KB |
| LoadResolveAndList (net48) | 736.2 us, 2.67, 275 KB | 51,630.4 us, 3.73, 13,131 KB | 581,691.6 us, 2.83, 129,800 KB | 6,750.8 us, 2.26, 1,988 KB |

The short job's error bars here are wide (for example 9,905 us on the 5,000-token `LoadOnly`); the allocations are exact. Load now builds the document tree, so it costs and allocates more than the load-only `LoadBenchmarks` baseline above, which predates the tree. Resolving adds about 2.2 times the load's allocation.

`EditBenchmarks` and `ReloadBenchmarks`, per call:

| Method | Tokens5000 net10.0 | Tokens50000 net10.0 | Tokens5000 net48 | Tokens50000 net48 |
|---|---:|---:|---:|---:|
| SetValue (number to number) | 7.57 ms, 5.6 MB | 141.83 ms, 56.3 MB | 21.01 ms, 5.8 MB | 240.74 ms, 57.7 MB |
| SetRawValue (color) | 29.22 ms, 12.3 MB | 367.44 ms, 121.3 MB | 57.91 ms, 12.8 MB | 582.47 ms, 126.3 MB |
| Save (into a reused stream) | 6.92 us, 0 B | 156.48 us, 0 B | 7.07 us, 0 B | 136.55 us, 0 B |
| ToUtf8Bytes | 49.04 us, 381 KB | 746.86 us, 3.8 MB | 45.23 us, 381 KB | 2,816.31 us, 3.8 MB |
| ReloadOneChange | 27.42 ms, 12.1 MB | 394.99 ms, 119.3 MB | 57.39 ms, 12.5 MB | 645.84 ms, 124.1 MB |
| ReloadUnchanged | 28.28 ms, 12.1 MB | 412.58 ms, 119.3 MB | 61.34 ms, 12.5 MB | 726.73 ms, 124.1 MB |

`Save` copies the document's bytes and allocates nothing. A `SetValue` from one number to another allocates about what loading the file does (56 MB for the 3.8 MB file, against 55 MB for `LoadOnly`), and a `SetRawValue` about what loading and resolving it does (121 MB against 118 MB), close to the cost of a reload. A reload with no change costs the same as one with a change; only the events differ. These are the F14.3 candidates if a consumer needs faster edits on very large files.

### Native AOT and cold calls (T14.1.2)

`ReadBenchmarks` compiled with Native AOT on win-x64 (`--nativeaot`, a `ShortRun` job with `Runtime=NativeAOT 10.0`; `ShortRun : .NET 10.0.15, X64 NativeAOT x86-64-v3`), 2026-11-30, the same machine, nothing else running. The switch is handled in `Program.cs`: BenchmarkDotNet publishes its own runner project inside this repository, which inherits warnings as errors, and its own trim warnings (in BenchmarkDotNet and CommandLineParser) would stop that build, so the Native AOT job turns warnings as errors off for it alone.

```bash
dotnet run -c Release -f net10.0 --project benchmarks/AmberIndex.Benchmarks -- --filter '*.ReadBenchmarks.*' --nativeaot
# Cold calls: add --strategy ColdStart --launchCount 3 --iterationCount 1 --warmupCount 0 (with or without --nativeaot)
```

| Method | Steady, Native AOT | Steady, JIT (from the table above) | Cold, Native AOT | Cold, JIT |
|---|---:|---:|---:|---:|
| DictionaryHit | 15.31 ns (44.58 ns) | 10.57 ns | 3,466.7 ns, 288 B | 222.7 us |
| HandleValue | 3.32 ns (3.53 ns) | 0.71 ns | 3,566.7 ns | 426.4 us |
| ApplyPendingChangesIdle | 2.74 ns (7.14 ns) | 3.30 ns | 333.3 ns | 579.0 us |
| GetSingleHit | 75.62 ns (139.74 ns) | 49.21 ns | 1,133.3 ns, 288 B | 144.3 us |
| GetSingleAliasHit | 78.58 ns (11.03 ns) | 48.21 ns | 900.0 ns | 159.9 us |
| GetSingleTokenPathHit | 78.94 ns (35.35 ns) | 48.15 ns | 4,100.0 ns, 288 B | 292.5 us |
| TryGetSingleMiss | 68.00 ns (124.89 ns) | 43.12 ns | 3,666.7 ns | 142.4 us |
| GetDimensionHit | 80.79 ns (47.75 ns) | 47.78 ns | 5,166.7 ns | 421.3 us |
| GetColorHit | 83.26 ns (83.34 ns) | 48.52 ns | 1,933.3 ns, 288 B | 448.9 us |

Steady-state reads allocate nothing under Native AOT either. A Native AOT read is about 1.5 times its JIT time in steady state (no dynamic profile-guided optimization), and its first call costs microseconds instead of the JIT's hundreds of microseconds (compiling the read and what it calls); the 288 bytes on some first calls are one-time runtime work (the dictionary baseline shows them too). The cold numbers are three launches each, so their error bars are wide. The browser-wasm numbers are in the next section.

### browser-wasm (T14.1.2)

The same reads on the same resolved 5,000-token set, against the same `Dictionary<string, double>` baseline, in a browser-wasm app run by Node.js (V8, the engine in Chrome and Edge): `benchmarks/AmberIndex.WasmBenchmarks`. It is a small `Stopwatch` harness rather than BenchmarkDotNet's WebAssembly toolchain, so it needs nothing beyond the SDK and Node.js. It is not in `AmberIndex.slnx` (like the browser-wasm smoke); CI publishes the interpreter build and starts it in the browser-wasm job, so it keeps building. Two builds: the interpreter, the default for a browser-wasm app (no workload), and WebAssembly AOT (`RunAOTCompilation`, which needs the `wasm-tools` workload: `dotnet workload install wasm-tools`, run elevated where the SDK is installed machine-wide).

```bash
dotnet publish benchmarks/AmberIndex.WasmBenchmarks -c Release -o artifacts/wasm-bench
dotnet publish benchmarks/AmberIndex.WasmBenchmarks -c Release -p:AmberIndexWasmAot=true -o artifacts/wasm-bench-aot
node artifacts/wasm-bench/wwwroot/main.mjs              # steady state, about 4 minutes (the AOT build: about 1)
node artifacts/wasm-bench/wwwroot/main.mjs --cold-all 3 # first calls, 3 fresh processes per read
```

Steady state: each read runs 5 unrecorded rounds and then 15 measured rounds of 1,000,000 calls (the interpreter's tiering and its jiterpreter settle in the warmup rounds); the table gives the median round per call minus the empty loop's, its ratio to `DictionaryHit`, and the bytes allocated per call (`GC.GetAllocatedBytesForCurrentThread`; the harness first checks that the counter sees an allocation, so a zero means zero). Cold: the first call of each read after the set is built (setup has already read a few of them once to check the set, as `ReadBenchmarks`' `GlobalSetup` does before the Native AOT cold numbers), timed in a fresh process, three processes per read.

2026-11-30, the machine above (AMD Ryzen 7 5800X, Windows 11 10.0.26300), .NET SDK 10.0.404 with `wasm-tools` 10.0.115, runtime `.NET 10.0.15, browser-wasm`, Node v22.22.1 (V8 12.4.254.21-node.35), `Stopwatch` at 1 ns resolution under Node. Each cell is the median per call in ns minus the empty loop (0.68 ns AOT, 3.12 ns interpreter), then the ratio to `DictionaryHit`; nothing allocated in steady state. A first run of each, while other work was running on the machine, was up to 1.6 times slower in absolute terms with similar ratios; compare ratios, not nanoseconds, across runs.

| Method | Steady, wasm AOT | Steady, interpreter | Cold, wasm AOT (mean of 3) | Cold, interpreter (mean of 3) |
|---|---:|---:|---:|---:|
| DictionaryHit | 69.29 ns, 1.00 | 372.30 ns, 1.00 | 20.0 us | 27.3 us |
| HandleValue | 12.01 ns, 0.17 | 10.97 ns, 0.03 | 1.6 us | 136.1 us |
| ApplyPendingChangesIdle | 31.51 ns, 0.45 | 60.03 ns, 0.16 | 707.8 us, 72 B | 541.4 us, 48 B |
| GetSingleHit | 247.19 ns, 3.57 | 1,486.04 ns, 3.99 | 28.5 us | 23.2 us |
| GetSingleAliasHit | 259.67 ns, 3.75 | 1,139.15 ns, 3.06 | 26.9 us | 26.1 us |
| GetSingleTokenPathHit | 219.48 ns, 3.17 | 1,218.42 ns, 3.27 | 74.9 us | 84.2 us |
| TryGetSingleMiss | 192.17 ns, 2.77 | 804.47 ns, 2.16 | 26.5 us | 33.9 us, 48 B |
| GetDimensionHit | 228.14 ns, 3.29 | 1,114.47 ns, 2.99 | 244.4 us, 160 B | 341.0 us, 176 B |
| GetColorHit | 322.61 ns, 4.66 | 1,455.83 ns, 3.91 | 584.3 us, 160 B | 206.6 us, 176 B |

Every per-frame read allocates nothing under browser-wasm, interpreted or AOT-compiled, as on the JIT and Native AOT. A handle read stays the cheap path: about 11 to 12 ns on both builds, a sixth of a dictionary lookup under AOT and a thirtieth under the interpreter (where the dictionary lookup itself is interpreted). A read by path costs 2 to 4.7 times a dictionary lookup, the same ratio as on the JIT, so the per-read budget question is unchanged by the platform; in absolute terms it is about 0.2 to 0.3 us with WebAssembly AOT and 0.8 to 1.5 us interpreted, four to thirty times the JIT's 48 ns, which is the browser cost of reading by path every frame and the reason a game loop should hold handles. First calls cost tens to hundreds of microseconds on both builds (Mono prepares a method on its first call even when it is AOT-compiled, and some code falls back to the interpreter), once per process; the cold columns are three launches each, so their spread is wide (for example 280 to 1,107 us for `GetColorHit` under AOT). The idle `ApplyPendingChanges` pays most on its first call (about 0.5 to 0.7 ms), likely because its idle check shares a method with the whole apply path, which is prepared on that first call; not investigated further. The few bytes on some first calls are one-time runtime work.
