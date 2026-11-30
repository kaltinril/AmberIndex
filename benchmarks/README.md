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
- **Ratio** compares with the `Baseline = true` method of the same class. `LoadBenchmarks` uses a plain `JsonDocument` parse of the same bytes as its baseline, the floor AmberIndex's load is measured against.
- A number means nothing without its machine: record every result with the BenchmarkDotNet header (CPU, OS, runtime, JIT) and the date, as below.

## Scenarios

| Class | Measures |
|---|---|
| `JsonNumberParseBenchmarks` | D-08 `TryParseDouble`/`TryParseSingle` over three mixes: short decimals, long and hard cases, every number in the GitHub Primer fixture |
| `JsonNumberFormatBenchmarks` | D-08 `FormatDouble`/`FormatSingle` over the same mixes |
| `RawTokenValueBenchmarks` | `RawTokenValue` construction (classifying and known-kind), `Kind`, `GetRawText`, for a number, an alias and a color object |
| `LoadBenchmarks` | Synthetic files of 100, 5,000 and 50,000 tokens (`Support/SyntheticTokenFile.cs`, seeded SplitMix64); only the `JsonDocument` reference until the reader is on main |

Scenarios that wait for library code are listed in `AmberIndex.Benchmarks/PendingScenarios.cs` (TODO T14.1.1, TODO F14.1). `LoadBenchmarks` checks the synthetic generator in its `[GlobalSetup]` (a golden 12-token file, determinism, valid JSON, exact token count, aliases only to earlier tokens) and fails the run if it changed.

## Baseline (AMD Ryzen 7 5800X, 2026-11-29)

Number benchmarks only, `--job short` (3 warmup and 3 measured iterations), so treat the Error column seriously; this proves the harness works rather than fixing a regression baseline.

```
BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.9974)
AMD Ryzen 7 5800X 3.80GHz, 1 CPU, 16 logical and 8 physical cores
.NET SDK 10.0.404
  [Host]   : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1  WarmupCount=3
```

| Method         | Mix    | Mean      | Error     | StdDev    | Gen0   | Allocated |
|--------------- |------- |----------:|----------:|----------:|-------:|----------:|
| TryParseDouble | Short  |  83.40 ns |  17.58 ns |  0.964 ns | 0.0021 |      36 B |
| TryParseSingle | Short  |  68.10 ns |  64.78 ns |  3.551 ns |      - |         - |
| TryParseDouble | Long   | 481.74 ns | 540.90 ns | 29.648 ns | 0.0229 |     387 B |
| TryParseSingle | Long   | 441.69 ns | 208.56 ns | 11.432 ns | 0.0167 |     282 B |
| TryParseDouble | Primer | 254.44 ns | 453.21 ns | 24.842 ns | 0.0119 |     201 B |
| TryParseSingle | Primer | 288.06 ns | 212.33 ns | 11.638 ns | 0.0093 |     156 B |

| Method       | Mix    | Mean       | Error      | StdDev    | Gen0   | Allocated |
|------------- |------- |-----------:|-----------:|----------:|-------:|----------:|
| FormatDouble | Short  |   393.3 ns |   315.8 ns |  17.31 ns | 0.0277 |     464 B |
| FormatSingle | Short  |   119.9 ns |   362.1 ns |  19.85 ns | 0.0097 |     164 B |
| FormatDouble | Long   | 2,277.5 ns | 2,542.1 ns | 139.34 ns | 0.2518 |    4272 B |
| FormatSingle | Long   |   549.4 ns |   675.5 ns |  37.03 ns | 0.0439 |     744 B |
| FormatDouble | Primer | 1,180.5 ns |   898.0 ns |  49.22 ns | 0.1011 |    1716 B |
| FormatSingle | Primer |   236.4 ns |   344.4 ns |  18.88 ns | 0.0122 |     206 B |

The same benchmarks on the `netstandard2.0` asset (same machine and date):

```
  [Host]   : .NET Framework 4.8 (4.8.10008.0), X64 RyuJIT VectorSize=256
  ShortRun : .NET Framework 4.8 (4.8.10008.0), X64 RyuJIT VectorSize=256
```

| Method         | Mix    | Mean       | Error      | StdDev   | Gen0   | Allocated |
|--------------- |------- |-----------:|-----------:|---------:|-------:|----------:|
| TryParseDouble | Short  |   293.8 ns |   140.8 ns |  7.72 ns | 0.0281 |     177 B |
| TryParseSingle | Short  |   237.6 ns |   234.7 ns | 12.86 ns | 0.0231 |     146 B |
| TryParseDouble | Long   | 1,392.5 ns | 1,248.7 ns | 68.45 ns | 0.1602 |    1020 B |
| TryParseSingle | Long   | 1,125.3 ns | 1,491.1 ns | 81.73 ns | 0.1392 |     881 B |
| TryParseDouble | Primer |   683.5 ns |   767.7 ns | 42.08 ns | 0.0792 |     499 B |
| TryParseSingle | Primer |   708.3 ns |   882.8 ns | 48.39 ns | 0.0763 |     480 B |

| Method       | Mix    | Mean       | Error       | StdDev    | Gen0   | Allocated |
|------------- |------- |-----------:|------------:|----------:|-------:|----------:|
| FormatDouble | Short  |   957.3 ns |    297.8 ns |  16.32 ns | 0.0935 |     594 B |
| FormatSingle | Short  |   592.4 ns |    698.3 ns |  38.28 ns | 0.0353 |     227 B |
| FormatDouble | Long   | 5,723.4 ns | 11,617.6 ns | 636.80 ns | 0.7248 |    4567 B |
| FormatSingle | Long   | 1,565.4 ns |    768.7 ns |  42.13 ns | 0.1373 |     875 B |
| FormatDouble | Primer | 4,339.8 ns |  9,659.6 ns | 529.47 ns | 0.3090 |    1966 B |
| FormatSingle | Primer | 1,506.5 ns |  2,436.3 ns | 133.54 ns | 0.0439 |     282 B |
