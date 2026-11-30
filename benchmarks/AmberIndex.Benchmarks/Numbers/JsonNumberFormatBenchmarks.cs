using AmberIndex.Internal.Numbers;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks.Numbers;

/// <summary>D-08 shortest round-trip formatting, per value: the cost of writing a number in SetValue.</summary>
[MemoryDiagnoser]
public class JsonNumberFormatBenchmarks
{
    private double[] _doubles = [];
    private float[] _singles = [];

    [ParamsAllValues]
    public NumberMix Mix { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _doubles = NumberMixes.Doubles(Mix);
        _singles = NumberMixes.Singles(Mix);
    }

    [Benchmark(OperationsPerInvoke = NumberMixes.Count)]
    public int FormatDouble()
    {
        var length = 0;
        foreach (var value in _doubles)
        {
            length += JsonNumber.FormatDouble(value).Length;
        }

        return length;
    }

    [Benchmark(OperationsPerInvoke = NumberMixes.Count)]
    public int FormatSingle()
    {
        var length = 0;
        foreach (var value in _singles)
        {
            length += JsonNumber.FormatSingle(value).Length;
        }

        return length;
    }
}
