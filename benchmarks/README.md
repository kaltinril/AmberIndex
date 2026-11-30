# AmberIndex benchmarks

BenchmarkDotNet (MIT) harness for Phase 14 ([plan/phase-14-benchmarks-performance.md](../plan/phase-14-benchmarks-performance.md)). The project is never packed and is not a test project: it is in `AmberIndex.slnx` so the normal build keeps it compiling, and `dotnet test` skips it.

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
| `LoadBenchmarks` | `TokenDocument.Load` from a span, a `MemoryStream` and a string, lenient and `Strict`, over synthetic files of 100, 5,000 and 50,000 tokens (`Support/SyntheticTokenFile.cs`, seeded SplitMix64), the 5,000-token file with a comment and a trailing comma per ten tokens (`Trivia5000`, the trivia path), and the GitHub Primer fixture (165 KB); load only until resolution is on main |

Scenarios that wait for library code are listed in `AmberIndex.Benchmarks/PendingScenarios.cs` (TODO T14.1.1). `LoadBenchmarks` checks the synthetic generator in its `[GlobalSetup]` (a golden 12-token file, determinism, valid JSON, exact token count, aliases only to earlier tokens) and that every entry point loads its input with no errors (lenient), the expected `StrictJsonViolation` count (`Strict`) and the exact input bytes, and fails the run otherwise.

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

The remaining allocation is the result string (a 28 B string is the `Short` mix's average) and, in the `Long` mix, the `BigInteger` fallback: lexemes of more than 19 significant digits or decimal exponents outside -27 to 19 in the parser, and in the formatter doubles below about 2^-70 or above about 2^115 (the `Long` mix's `1.7976931348623157e308`, `4.9e-324`, `2.2250738585072014e-308`, `-1.2345678901234567e-89`) and floats below about 2^-99, where the 128-bit integers would overflow.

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

The number benchmarks on the `netstandard2.0` asset (same machine and date, same before and after):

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
- **Stream loads allocate 3.2 to 4.2 times the file size** (1.43 MB for the 381 KB file, 12.2 MB for 3.8 MB, 32 KB for 8 KB): a growing `MemoryStream`, its `ToArray` copy and the 16 KB read chunk. Pre-sizing from a seekable stream's remaining length would bring that close to the span path.
- **`Strict` has no cost this run can resolve when there are no violations**, and costs about 89 bytes per reported violation (`Trivia5000`: 1,000 comments and 1,000 trailing commas add 89 KB). On `Trivia5000` it takes 1.3 to 1.6 times the lenient load on `net10.0` (about 1.1 on `net48`), for collecting, sorting and positioning 2,000 `TokenError`s. Lenient loads of `Trivia5000` cost the same as `Tokens5000`.
- On `net48` the `JsonDocument` baseline allocates 14.7 MB at 50,000 tokens, most likely because its buffers for a 3.8 MB file exceed the largest array the .NET Framework `ArrayPool.Shared` pools (1 MB), so each rent allocates. `net48` allocation figures come from AppDomain monitoring and are coarse (some baseline rows read 0 B).
