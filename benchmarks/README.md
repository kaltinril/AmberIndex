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

`--filter` takes globs over `Namespace.Class.Method`. Results (Markdown, CSV, HTML) go to `BenchmarkDotNet.Artifacts/results/` under the working directory, which git ignores. `net48` is built only on Windows unless `AmberIndexNetFrameworkHost=true` is set, as for the test project. Close other heavy programs while measuring, and keep the laptop on mains power.

## Reading the results

- **Mean** is the time per operation. The number benchmarks run over 4,096 inputs per call with `OperationsPerInvoke`, so their Mean is the time per number; the mixes are described in `Numbers/NumberMixes.cs`.
- **Error** is half the 99.9% confidence interval and **StdDev** the spread. With `--job short` (3 iterations) Error is often larger than the differences you care about; use the default job for numbers you record or compare.
- **Allocated** is managed bytes allocated per operation (`MemoryDiagnoser` is on for every class); `-` means zero. **Gen0** is collections per 1,000 operations.
- **Ratio** compares with the `Baseline = true` method of the same class. `TokenPathLookupBenchmarks` uses the same lookup keyed by plain strings; `LoadBenchmarks` uses a plain `JsonDocument` parse of the same bytes as its baseline, the floor AmberIndex's load is measured against.
- A number means nothing without its machine: record every result with the BenchmarkDotNet header (CPU, OS, runtime, JIT) and the date, as below.

## Scenarios

| Class | Measures |
|---|---|
| `JsonNumberParseBenchmarks` | D-08 `TryParseDouble`/`TryParseSingle` over three mixes: short decimals, long and hard cases, every number in the GitHub Primer fixture |
| `JsonNumberFormatBenchmarks` | D-08 `FormatDouble`/`FormatSingle` over the same mixes |
| `RawTokenValueBenchmarks` | `RawTokenValue` construction (classifying and known-kind), `Kind`, `GetRawText`, for a number, an alias and a color object |
| `TokenPathBenchmarks` | `TokenPath.TryParse` and `TryParseAlias` (2 and 8 segments), segment enumeration, `OrdinalComparer` equality and hash code |
| `TokenPathLookupBenchmarks` | A hit lookup in a 5,000-entry `Dictionary<TokenPath, int>` (`OrdinalComparer`, the synthetic generator's paths), against a `Dictionary<string, int>` baseline |
| `LoadBenchmarks` | Synthetic files of 100, 5,000 and 50,000 tokens (`Support/SyntheticTokenFile.cs`, seeded SplitMix64); only the `JsonDocument` reference until the reader is on main |

Scenarios that wait for library code are listed in `AmberIndex.Benchmarks/PendingScenarios.cs` (TODO T14.1.1). `LoadBenchmarks` checks the synthetic generator in its `[GlobalSetup]` (a golden 12-token file, determinism, valid JSON, exact token count, aliases only to earlier tokens) and fails the run if it changed.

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
