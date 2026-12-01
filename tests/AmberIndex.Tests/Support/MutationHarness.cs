using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Xunit;

namespace AmberIndex.Tests.Support;

/// <summary>
/// Runs a property over many mutated inputs (F13.3): draws each case from its own seed, runs the check, and collects
/// every failure (an exception from the code under test, a broken property, or a case over its work budget) with the
/// seed, the case index and the input, so one run reports all it found and any case can be replayed alone.
/// </summary>
/// <remarks>
/// <para>
/// The normal suite runs <see cref="Seeds"/> with a small case count per property test. A long run sets
/// <see cref="IterationsVariable"/> to the number of cases per property test (spread over the seeds), and optionally
/// <see cref="SeedVariable"/> to explore cases no earlier run drew. The commands are in <c>CLAUDE.md</c>, Build and Test.
/// </para>
/// <para>
/// Bounded work is checked by counting, not timing: on net10.0 the bytes a case allocates must stay under
/// <see cref="AllocationBudget"/>, which is linear in the input, so quadratic work over a 64 KiB mutant (gigabytes) fails
/// however busy the machine is; net48 runs the same code. A test whose check does several passes per case may give its
/// cases a larger budget (<see cref="MutationCase{T}.AllocationBudget"/>), still linear, with the measurement that
/// justifies it. Wall time only catches a hang: every case must finish within
/// <see cref="CaseTimeBudget"/>, thousands of times the normal cost of a case (microseconds to a few milliseconds), so a
/// parallel full suite on a loaded machine never trips it. A case over it is re-run once on the same input and fails
/// only if the re-run is over it too. The allocation is measured on the first run only.
/// </para>
/// </remarks>
internal static class MutationHarness
{
    /// <summary>The environment variable that sets the cases per property test for a long run.</summary>
    public const string IterationsVariable = "AMBERINDEX_MUTATION_ITERATIONS";

    /// <summary>The environment variable whose value (decimal or 0x hex) is mixed into every seed, to explore new cases.</summary>
    public const string SeedVariable = "AMBERINDEX_MUTATION_SEED";

    /// <summary>The wall-clock limit for one case, a hang guard only (work is bounded by allocation); see the remarks.</summary>
    public static readonly TimeSpan CaseTimeBudget = TimeSpan.FromSeconds(30);

    private const int MaxReportedFailures = 10;
    private const int MaxShownLength = 2000;

    /// <summary>The fixed seed list every property test runs in the normal suite.</summary>
    public static IReadOnlyList<ulong> Seeds { get; } = [0xA11CE5EED, 0xB0B5EED, 0xC0FFEE5EED, 0xD15EA5E5EED];

    /// <summary>Gets <see cref="Seeds"/> as theory data, so a failure names its seed.</summary>
    public static TheoryData<ulong> SeedData
    {
        get
        {
            var data = new TheoryData<ulong>();
            foreach (var seed in Seeds)
            {
                data.Add(seed);
            }

            return data;
        }
    }

    /// <summary>Returns the cases each seed runs: <paramref name="normal"/>, or the long-run count split over the seeds.</summary>
    /// <exception cref="InvalidOperationException">The variable is set but is not a positive integer.</exception>
    public static int CasesPerSeed(int normal) => CasesPerSeed(normal, Environment.GetEnvironmentVariable(IterationsVariable));

    /// <summary>Returns the cases each seed runs when <see cref="IterationsVariable"/> holds <paramref name="text"/>.</summary>
    /// <exception cref="InvalidOperationException"><paramref name="text"/> is set but is not a positive integer.</exception>
    internal static int CasesPerSeed(int normal, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return normal;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var total) || total <= 0)
        {
            throw new InvalidOperationException($"{IterationsVariable} must be a positive integer, but is '{text}'.");
        }

        return Math.Max(1, total / Seeds.Count);
    }

    /// <summary>Returns the bytes a case over an input of <paramref name="size"/> elements may allocate.</summary>
    public static long AllocationBudget(int size) => (16L << 20) + (1024L * size);

    /// <summary>
    /// Runs <paramref name="check"/> on <paramref name="cases"/> inputs drawn by <paramref name="draw"/>, each from its
    /// own case seed, and fails with every problem found. <paramref name="check"/> throws to report a broken property
    /// and returns whether the code under test accepted the input, so the caller can prove the run was not vacuous.
    /// </summary>
    public static MutationResult Run<T>(ulong seed, int cases, Func<Mutator, MutationCase<T>> draw, Func<T, bool> check) =>
        Run(seed, cases, draw, check, StartStopwatch);

    /// <summary>
    /// Runs like <see cref="Run{T}(ulong, int, Func{Mutator, MutationCase{T}}, Func{T, bool})"/>, timing each run of
    /// <paramref name="check"/> with <paramref name="startClock"/>, which starts a clock and returns its elapsed-time reader.
    /// </summary>
    internal static MutationResult Run<T>(
        ulong seed, int cases, Func<Mutator, MutationCase<T>> draw, Func<T, bool> check, Func<Func<TimeSpan>> startClock)
    {
        var runSeed = seed ^ ExtraSeed();
        var failures = new List<string>();
        var failureCount = 0;
        var accepted = 0;
        var slowest = TimeSpan.Zero;
        var slowestCase = -1;
        for (var index = 0; index < cases; index++)
        {
            var caseSeed = Mutator.CaseSeed(runSeed, index);
            var drawn = draw(new Mutator(caseSeed));
            string? problem = null;
            var allocatedBefore = AllocatedBytes();
            var elapsed = startClock();
            try
            {
                if (check(drawn.Input))
                {
                    accepted++;
                }
            }
            catch (Exception exception)
            {
                problem = Describe(exception);
            }

            var took = elapsed();
            var allocated = AllocatedBytes() - allocatedBefore;
            if (problem is null && took > CaseTimeBudget)
            {
                var firstTook = took;
                var rerun = startClock();
                try
                {
                    check(drawn.Input);
                }
                catch (Exception exception)
                {
                    problem = $"re-run after taking {firstTook.TotalMilliseconds:F0} ms threw " + Describe(exception);
                }

                took = rerun();
                if (problem is null && took > CaseTimeBudget)
                {
                    problem = $"took {firstTook.TotalMilliseconds:F0} ms, then {took.TotalMilliseconds:F0} ms on a re-run, "
                        + $"both over the {CaseTimeBudget.TotalMilliseconds:F0} ms budget";
                }
            }

            if (problem is null && allocated > drawn.AllocationBudget)
            {
                problem = $"allocated {allocated} bytes, over the budget of {drawn.AllocationBudget} for {drawn.Size} elements";
            }

            if (took > slowest)
            {
                slowest = took;
                slowestCase = index;
            }

            if (problem is not null)
            {
                failureCount++;
                if (failures.Count < MaxReportedFailures)
                {
                    failures.Add(
                        $"seed 0x{runSeed:X} case {index} (case seed 0x{caseSeed:X}), from {drawn.Origin}, mutations [{drawn.Mutations}]:"
                        + Environment.NewLine + "  input (" + drawn.Size + "): " + Truncate(drawn.Show(drawn.Input))
                        + Environment.NewLine + "  " + problem);
                }
            }
        }

        var result = new MutationResult(cases, accepted, slowest, slowestCase);
        TestContext.Current.TestOutputHelper?.WriteLine($"seed 0x{runSeed:X}: {result}");
        if (failureCount > 0)
        {
            Assert.Fail(
                $"{failureCount} of {cases} mutated inputs failed (showing {failures.Count}). Replay a case with "
                + "new Mutator(case seed) and the test's draw function." + Environment.NewLine
                + string.Join(Environment.NewLine + Environment.NewLine, failures));
        }

        return result;
    }

    /// <summary>Shows bytes as text: printable ASCII as itself, anything else as <c>\xHH</c>.</summary>
    public static string ShowBytes(byte[] bytes)
    {
        var text = new StringBuilder(bytes.Length);
        foreach (var b in bytes)
        {
            if (b is >= 0x20 and < 0x7F && b != (byte)'\\')
            {
                text.Append((char)b);
            }
            else
            {
                text.Append("\\x").Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return text.ToString();
    }

    /// <summary>Shows a string with every non-printable-ASCII code unit as <c>\uXXXX</c>.</summary>
    public static string ShowText(string value)
    {
        var text = new StringBuilder(value.Length + 2).Append('"');
        foreach (var c in value)
        {
            if (c is >= ' ' and < '\u007F' && c != '\\' && c != '"')
            {
                text.Append(c);
            }
            else
            {
                text.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return text.Append('"').ToString();
    }

    private static Func<TimeSpan> StartStopwatch()
    {
        var stopwatch = Stopwatch.StartNew();
        return () => stopwatch.Elapsed;
    }

    private static string Truncate(string shown) =>
        shown.Length <= MaxShownLength ? shown : shown.Substring(0, MaxShownLength) + $"... ({shown.Length} characters shown in full by a replay)";

    private static string Describe(Exception exception) =>
        exception.GetType().FullName + ": " + exception.Message + Environment.NewLine + FirstFrames(exception);

    private static string FirstFrames(Exception exception)
    {
        var stack = exception.StackTrace ?? string.Empty;
        var lines = stack.Split('\n');
        return "  " + string.Join("\n  ", lines, 0, Math.Min(lines.Length, 6)).TrimEnd();
    }

    private static ulong ExtraSeed()
    {
        var text = Environment.GetEnvironmentVariable(SeedVariable);
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        var parsed = text!.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(text.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            : ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        return parsed
            ? new SplitMix64(value).NextUInt64()
            : throw new InvalidOperationException($"{SeedVariable} must be an unsigned integer (decimal or 0x hex), but is '{text}'.");
    }

    private static long AllocatedBytes()
    {
#if NET
        return GC.GetAllocatedBytesForCurrentThread();
#else
        // .NET Framework 4.8 has no per-thread allocation counter; the wall-clock guard still applies there.
        return 0;
#endif
    }
}

/// <summary>One drawn input, with what a failure message needs to show and replay it.</summary>
internal sealed class MutationCase<T>
{
    public MutationCase(T input, int size, string origin, IEnumerable<MutationKind> mutations, Func<T, string> show, long? allocationBudget = null)
    {
        Input = input;
        Size = size;
        Origin = origin;
        Mutations = string.Join(", ", mutations);
        Show = show;
        AllocationBudget = allocationBudget ?? MutationHarness.AllocationBudget(size);
    }

    public T Input { get; }

    /// <summary>The input's length in bytes or UTF-16 code units, which sets its allocation budget.</summary>
    public int Size { get; }

    /// <summary>The bytes the check may allocate on this input: <see cref="MutationHarness.AllocationBudget"/> of its size unless the test sets its own.</summary>
    public long AllocationBudget { get; }

    /// <summary>The seed input the mutant came from.</summary>
    public string Origin { get; }

    public string Mutations { get; }

    public Func<T, string> Show { get; }
}

/// <summary>The totals of one <see cref="MutationHarness.Run"/>.</summary>
internal sealed class MutationResult
{
    public MutationResult(int cases, int accepted, TimeSpan slowest, int slowestCase)
    {
        Cases = cases;
        Accepted = accepted;
        Slowest = slowest;
        SlowestCase = slowestCase;
    }

    public int Cases { get; }

    /// <summary>The cases the code under test accepted (parsed successfully).</summary>
    public int Accepted { get; }

    /// <summary>The cases it rejected.</summary>
    public int Rejected => Cases - Accepted;

    public TimeSpan Slowest { get; }

    public int SlowestCase { get; }

    public override string ToString() =>
        $"{Cases} cases, {Accepted} accepted, {Rejected} rejected, slowest {Slowest.TotalMilliseconds:F2} ms (case {SlowestCase})";
}
