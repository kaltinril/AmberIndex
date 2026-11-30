using System.Text.Json;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>
/// Load plus resolve over synthetic files of 100, 5,000 and 50,000 tokens (<see cref="SyntheticTokenFile"/>).
/// Until the reader exists only the reference runs: a plain <see cref="JsonDocument"/> parse of the same bytes,
/// the floor AmberIndex's load is compared with.
/// </summary>
[MemoryDiagnoser]
public class LoadBenchmarks
{
    private byte[] _file = [];

    [Params(100, 5_000, 50_000)]
    public int TokenCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        SyntheticTokenFile.SelfCheck(TokenCount);
        _file = SyntheticTokenFile.Generate(TokenCount);
    }

    [Benchmark(Baseline = true)]
    public JsonValueKind JsonDocumentParse()
    {
        using var document = JsonDocument.Parse(_file);
        return document.RootElement.ValueKind;
    }

    // TODO T14.1.1: TokenDocument.Load(stream) plus resolve over _file, once the reader (Phase 02) is on main.
}
