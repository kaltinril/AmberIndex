using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using AmberIndex;
using AmberIndex.Benchmarks.Support;

namespace AmberIndex.WasmBenchmarks;

/// <summary>
/// T14.1.2: the per-frame reads of <c>ReadBenchmarks</c> (the BenchmarkDotNet project) timed under browser-wasm, on the
/// same resolved 5,000-token set, against the same <see cref="Dictionary{TKey, TValue}"/> baseline.
/// <para>
/// No arguments: steady state. Each read runs in a loop of <see cref="Iterations"/> calls, first for
/// <see cref="WarmupRounds"/> unrecorded rounds (the interpreter's tiering and the jiterpreter settle there), then for
/// <see cref="MeasuredRounds"/> rounds; the table gives the median and the fastest round per call, the median minus the
/// empty loop's median, the ratio to <c>DictionaryHit</c> and the bytes allocated per call.
/// </para>
/// <para>
/// <c>--cold Name</c>: the first call of one read after the set is built, in a fresh process (main.mjs starts one per
/// read and launch with <c>--cold-all N</c>). <c>--list</c> prints the read names.
/// </para>
/// </summary>
internal static class Program
{
    private const int Iterations = 1_000_000;
    private const int WarmupRounds = 5;
    private const int MeasuredRounds = 15;

    private static readonly string[] Names =
    [
        "EmptyLoop",
        "DictionaryHit",
        "HandleValue",
        "ApplyPendingChangesIdle",
        "GetSingleHit",
        "GetSingleAliasHit",
        "GetSingleTokenPathHit",
        "TryGetSingleMiss",
        "GetDimensionHit",
        "GetColorHit",
    ];

    private static readonly Dictionary<string, double> Dictionary = new(StringComparer.Ordinal);
    private static readonly TokenSet Tokens = new();
    private static string _number = string.Empty;
    private static string _alias = string.Empty;
    private static string _dimension = string.Empty;
    private static string _color = string.Empty;
    private static TokenPath _numberPath;
    private static SingleTokenHandle _handle = null!;

    // Every loop adds its results here, so no build can drop the reads as dead code.
    private static double _sink;

    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--list")
        {
            // EmptyLoop is the loop's own cost; it has no first call worth timing.
            for (var i = 1; i < Names.Length; i++)
            {
                Console.WriteLine(Names[i]);
            }

            return 0;
        }

        if (args.Length == 2 && args[0] == "--cold")
        {
            var index = Array.IndexOf(Names, args[1]);
            if (index < 1)
            {
                Console.Error.WriteLine("Unknown read: " + args[1]);
                return 2;
            }

            Setup();

            // Run the dispatch and the timing calls once first, so the timed call pays only for the read and what it
            // calls, not for compiling the switch around it.
            _sink += ColdCall(0);
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var result = ColdCall(index);
            var elapsed = Stopwatch.GetTimestamp() - start;
            var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            _sink += result;

            // One machine-readable line; main.mjs averages the launches.
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"COLD {Names[index]} {elapsed * 1e9 / Stopwatch.Frequency:F1} {allocated}"));
            return 0;
        }

        if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: (no arguments) | --list | --cold <read>");
            return 2;
        }

        PrintEnvironment();
        Setup();
        if (!AllocationCounterWorks())
        {
            Console.Error.WriteLine("GC.GetAllocatedBytesForCurrentThread does not count allocations on this runtime; the Allocated column would be meaningless.");
            return 1;
        }

        var medians = new double[Names.Length];
        var fastest = new double[Names.Length];
        var allocatedPerCall = new double[Names.Length];
        var rounds = new double[MeasuredRounds];
        for (var index = 0; index < Names.Length; index++)
        {
            for (var round = 0; round < WarmupRounds; round++)
            {
                Run(index, Iterations);
            }

            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var round = 0; round < MeasuredRounds; round++)
            {
                var start = Stopwatch.GetTimestamp();
                Run(index, Iterations);
                rounds[round] = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / Iterations;
            }

            allocatedPerCall[index] = (double)(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / ((long)MeasuredRounds * Iterations);
            Array.Sort(rounds);
            medians[index] = rounds[MeasuredRounds / 2];
            fastest[index] = rounds[0];
        }

        var loop = medians[0];
        var dictionary = medians[1] - loop;
        Console.WriteLine();
        Console.WriteLine("| Method | Median ns/call | Fastest round | Median minus empty loop | Ratio to DictionaryHit | Allocated B/call |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|");
        for (var index = 0; index < Names.Length; index++)
        {
            var net = medians[index] - loop;
            var ratio = index == 0 ? "-" : (net / dictionary).ToString("F2", CultureInfo.InvariantCulture);
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {Names[index]} | {medians[index]:F2} | {fastest[index]:F2} | {(index == 0 ? "-" : net.ToString("F2", CultureInfo.InvariantCulture))} | {ratio} | {allocatedPerCall[index]:0.###} |"));
        }

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"(sink {_sink:E3})"));
        return 0;
    }

    private static void PrintEnvironment()
    {
#if AMBERINDEX_WASM_AOT
        const string Mode = "WebAssembly AOT (RunAOTCompilation)";
#else
        const string Mode = "interpreter (no WebAssembly AOT)";
#endif
        Console.WriteLine("AmberIndex browser-wasm per-frame reads (T14.1.2)");
        Console.WriteLine("Runtime:   " + RuntimeInformation.FrameworkDescription + ", " + RuntimeInformation.RuntimeIdentifier + ", " + Mode);
        Console.WriteLine("OS:        " + RuntimeInformation.OSDescription + ", " + RuntimeInformation.ProcessArchitecture);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Stopwatch: high resolution {Stopwatch.IsHighResolution}, frequency {Stopwatch.Frequency}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Loops:     {WarmupRounds} warmup and {MeasuredRounds} measured rounds of {Iterations:N0} calls per read"));
    }

    // The same set and the same tokens as ReadBenchmarks.Setup, with the same checks.
    private static void Setup()
    {
        var bytes = SyntheticTokenFile.Generate(5_000);
        Tokens.AddLayer(TokenDocument.Load(bytes));
        if (Tokens.Errors.Count != 0)
        {
            throw new InvalidOperationException($"The read set resolved with {Tokens.Errors.Count} errors.");
        }

        _number = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.Number);
        _alias = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.NumberAlias);
        _dimension = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.Dimension);
        _color = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.Color);
        if (!TokenPath.TryParse(_number, out _numberPath))
        {
            throw new InvalidOperationException("The number token's path does not parse.");
        }

        _handle = Tokens.Single(_number);
        foreach (var info in Tokens.GetTokens("number"))
        {
            Dictionary[info.Path] = Tokens.GetDouble(info.Path);
        }

        if (Tokens.TryGetSingle("g24.s9.missing", out _)
            || Tokens.GetSingle(_number) != (float)Dictionary[_number]
            || Tokens.GetSingle(_alias) == 0f
            || _handle.Value != Tokens.GetSingle(_number))
        {
            throw new InvalidOperationException("The read set does not hold what the benchmarks read.");
        }
    }

    // The counter must see an allocation, or a zero in the Allocated column proves nothing.
    private static bool AllocationCounterWorks()
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var keep = new object[64];
        for (var i = 0; i < keep.Length; i++)
        {
            keep[i] = new byte[32];
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(keep);
        return allocated >= 64 * 32;
    }

    // The first call of one read, each in its own small method so that only it is compiled on the timed call.
    private static double ColdCall(int index) => index switch
    {
        0 => Stopwatch.GetTimestamp() + GC.GetAllocatedBytesForCurrentThread(),
        1 => ColdDictionaryHit(),
        2 => ColdHandleValue(),
        3 => ColdApplyPendingChangesIdle(),
        4 => ColdGetSingleHit(),
        5 => ColdGetSingleAliasHit(),
        6 => ColdGetSingleTokenPathHit(),
        7 => ColdTryGetSingleMiss(),
        8 => ColdGetDimensionHit(),
        9 => ColdGetColorHit(),
        _ => throw new ArgumentOutOfRangeException(nameof(index), index, "No such read."),
    };

    private static double ColdDictionaryHit() => Dictionary[_number];

    private static double ColdHandleValue() => _handle.Value;

    private static double ColdApplyPendingChangesIdle()
    {
        Tokens.ApplyPendingChanges();
        return 1;
    }

    private static double ColdGetSingleHit() => Tokens.GetSingle(_number);

    private static double ColdGetSingleAliasHit() => Tokens.GetSingle(_alias);

    private static double ColdGetSingleTokenPathHit() => Tokens.GetSingle(_numberPath);

    private static double ColdTryGetSingleMiss() => Tokens.TryGetSingle("g24.s9.missing", out var value) ? value : 1;

    private static double ColdGetDimensionHit() => Tokens.GetDimension(_dimension).Value;

    private static double ColdGetColorHit() => Tokens.GetColor(_color).Alpha;

    // One loop per read, so the measured loop holds the read and nothing else (no delegate call).
    private static void Run(int index, int iterations)
    {
        double sum = 0;
        switch (index)
        {
            case 0:
                for (var i = 0; i < iterations; i++)
                {
                    sum += i;
                }

                break;
            case 1:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Dictionary[_number];
                }

                break;
            case 2:
                for (var i = 0; i < iterations; i++)
                {
                    sum += _handle.Value;
                }

                break;
            case 3:
                for (var i = 0; i < iterations; i++)
                {
                    Tokens.ApplyPendingChanges();
                    sum += i;
                }

                break;
            case 4:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Tokens.GetSingle(_number);
                }

                break;
            case 5:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Tokens.GetSingle(_alias);
                }

                break;
            case 6:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Tokens.GetSingle(_numberPath);
                }

                break;
            case 7:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Tokens.TryGetSingle("g24.s9.missing", out var value) ? value : i;
                }

                break;
            case 8:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Tokens.GetDimension(_dimension).Value;
                }

                break;
            case 9:
                for (var i = 0; i < iterations; i++)
                {
                    sum += Tokens.GetColor(_color).Alpha;
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(index), index, "No such read.");
        }

        _sink += sum;
    }
}
