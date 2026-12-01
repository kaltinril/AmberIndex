using System;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>
/// Load plus resolve: <see cref="TokenSet.AddLayer"/> on a freshly loaded document (a document joins one set, so each
/// operation loads its own), and the token listing a picker reads, over the synthetic files and the Primer fixture.
/// The baseline is the load alone, so the ratio shows what resolution adds.
/// </summary>
[MemoryDiagnoser]
public class ResolveBenchmarks
{
    private byte[] _bytes = [];

    [Params(LoadInput.Tokens100, LoadInput.Tokens5000, LoadInput.Tokens50000, LoadInput.Primer)]
    public LoadInput Input { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _bytes = Input switch
        {
            LoadInput.Tokens100 => SyntheticTokenFile.Generate(100),
            LoadInput.Tokens5000 => SyntheticTokenFile.Generate(5_000),
            LoadInput.Tokens50000 => SyntheticTokenFile.Generate(50_000),
            _ => EmbeddedFixture.ReadBytes(EmbeddedFixture.Primer),
        };

        var tokens = LoadAndResolve();
        if (Input != LoadInput.Primer && tokens.Errors.Count != 0)
        {
            throw new InvalidOperationException($"{Input} resolved with {tokens.Errors.Count} errors. First: {tokens.Errors[0].Message}");
        }
    }

    [Benchmark(Baseline = true)]
    public TokenDocument LoadOnly() => TokenDocument.Load(_bytes.AsSpan());

    [Benchmark]
    public TokenSet LoadAndResolve()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(_bytes.AsSpan()));
        return tokens;
    }

    [Benchmark]
    public int LoadResolveAndList() => LoadAndResolve().GetTokens().Count;
}
