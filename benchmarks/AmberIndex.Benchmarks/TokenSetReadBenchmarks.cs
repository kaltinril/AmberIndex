using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>
/// The per-frame reads of a <see cref="TokenSet"/> (T07.1.2, T14.1.1): a handle's value, a <c>GetSingle</c> by path on a
/// hit, and a <c>TryGetSingle</c> on a miss, over a three-level path.
/// </summary>
[MemoryDiagnoser]
public class TokenSetReadBenchmarks
{
    private TokenSet _tokens = new();
    private SingleTokenHandle _handle = null!;

    [GlobalSetup]
    public void Setup()
    {
        _tokens = new TokenSet();
        _tokens.AddLayer(TokenDocument.Load("{\"Enemy\": {\"Boss\": {\"$type\": \"number\", \"Speed\": {\"$value\": 120}, \"Spread\": {\"$value\": 1.5}}}}"));
        _handle = _tokens.Single("Enemy.Boss.Speed");
    }

    [Benchmark(Baseline = true)]
    public float HandleValue() => _handle.Value;

    [Benchmark]
    public float GetSingleHit() => _tokens.GetSingle("Enemy.Boss.Speed");

    [Benchmark]
    public bool TryGetSingleMiss() => _tokens.TryGetSingle("Enemy.Boss.Sped", out _);
}
