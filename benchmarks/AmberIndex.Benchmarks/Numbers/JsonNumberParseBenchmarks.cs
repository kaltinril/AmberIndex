using AmberIndex.Internal.Numbers;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks.Numbers;

/// <summary>D-08 number parsing, per lexeme: the cost every number value pays on load and on GetSingle/GetDouble.</summary>
[MemoryDiagnoser]
public class JsonNumberParseBenchmarks
{
    private byte[][] _lexemes = [];

    [ParamsAllValues]
    public NumberMix Mix { get; set; }

    [GlobalSetup]
    public void Setup() => _lexemes = NumberMixes.Lexemes(Mix);

    [Benchmark(OperationsPerInvoke = NumberMixes.Count)]
    public double TryParseDouble()
    {
        var sum = 0.0;
        foreach (var lexeme in _lexemes)
        {
            if (JsonNumber.TryParseDouble(lexeme, out var value))
            {
                sum += value;
            }
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = NumberMixes.Count)]
    public float TryParseSingle()
    {
        var sum = 0f;
        foreach (var lexeme in _lexemes)
        {
            if (JsonNumber.TryParseSingle(lexeme, out var value))
            {
                sum += value;
            }
        }

        return sum;
    }
}
