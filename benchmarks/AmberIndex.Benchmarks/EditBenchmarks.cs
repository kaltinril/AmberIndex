using System;
using System.IO;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>
/// Value edits and save on a large document: <see cref="TokenDocument.SetValue(string, double)"/> from one number to
/// another, <see cref="TokenDocument.SetRawValue(string, string)"/> of a <c>color</c>, and
/// <see cref="TokenDocument.Save(Stream)"/>. Each edit alternates between two values, so every call applies and the
/// document keeps its size.
/// </summary>
[MemoryDiagnoser]
public class EditBenchmarks
{
    private const string Red = "{ \"colorSpace\": \"srgb\", \"components\": [1, 0, 0] }";
    private const string Blue = "{ \"colorSpace\": \"srgb\", \"components\": [0, 0, 1] }";

    private TokenDocument _document = TokenDocument.Create();
    private string _number = string.Empty;
    private string _color = string.Empty;
    private bool _flip;

    [Params(LoadInput.Tokens5000, LoadInput.Tokens50000)]
    public LoadInput Input { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var bytes = SyntheticTokenFile.Generate(Input == LoadInput.Tokens5000 ? 5_000 : 50_000);
        var middle = Input == LoadInput.Tokens5000 ? 2_500 : 25_000;
        _document = TokenDocument.Load(bytes);
        _number = SyntheticTokenFile.FindFrom(bytes, middle, SyntheticTokenKind.Number);
        _color = SyntheticTokenFile.FindFrom(bytes, middle, SyntheticTokenKind.Color);
        if (!SetValue().Applied || !SetValue().Applied || !SetRawValue().Applied || !SetRawValue().Applied)
        {
            throw new InvalidOperationException("An edit the benchmarks repeat was refused.");
        }
    }

    [Benchmark]
    public TokenEditResult SetValue()
    {
        _flip = !_flip;
        return _document.SetValue(_number, _flip ? 1.5 : 2.5);
    }

    [Benchmark]
    public TokenEditResult SetRawValue()
    {
        _flip = !_flip;
        return _document.SetRawValue(_color, _flip ? Red : Blue);
    }

    [Benchmark]
    public void Save() => _document.Save(Stream.Null);
}
