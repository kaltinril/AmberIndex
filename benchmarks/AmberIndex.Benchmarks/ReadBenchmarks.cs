using System;
using System.Collections.Generic;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>
/// The per-frame reads on a resolved 5,000-token set: a handle's value, <see cref="TokenSet.ApplyPendingChanges"/> with
/// nothing pending, <see cref="TokenSet.GetSingle(string)"/> on a hit (a literal and an
/// alias), <see cref="TokenSet.TryGetSingle(string, out float)"/> on a miss, the typed reads
/// <see cref="TokenSet.GetDimension(string)"/> and <see cref="TokenSet.GetColor(string)"/>, and the
/// <see cref="TokenPath"/> overload. The baseline is a <see cref="Dictionary{TKey, TValue}"/> lookup by the same path,
/// the cost the Phase 14 open question measures reads against.
/// </summary>
[MemoryDiagnoser]
public class ReadBenchmarks
{
    private readonly Dictionary<string, double> _dictionary = new(StringComparer.Ordinal);
    private TokenSet _tokens = new();
    private string _number = string.Empty;
    private string _alias = string.Empty;
    private string _dimension = string.Empty;
    private string _color = string.Empty;
    private TokenPath _numberPath;
    private SingleTokenHandle _handle = null!;

    [GlobalSetup]
    public void Setup()
    {
        var bytes = SyntheticTokenFile.Generate(5_000);
        _tokens.AddLayer(TokenDocument.Load(bytes));
        if (_tokens.Errors.Count != 0)
        {
            throw new InvalidOperationException($"The read set resolved with {_tokens.Errors.Count} errors.");
        }

        // Tokens from the middle of the file, each kind found by what the generator wrote there.
        _number = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.Number);
        _alias = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.NumberAlias);
        _dimension = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.Dimension);
        _color = SyntheticTokenFile.FindFrom(bytes, 2_500, SyntheticTokenKind.Color);
        TokenPath.TryParse(_number, out _numberPath);
        _handle = _tokens.Single(_number);
        foreach (var info in _tokens.GetTokens("number"))
        {
            _dictionary[info.Path] = _tokens.GetDouble(info.Path);
        }

        if (TryGetSingleMiss() || GetSingleHit() != (float)_dictionary[_number] || GetSingleAliasHit() == 0f)
        {
            throw new InvalidOperationException("The read set does not hold what the benchmarks read.");
        }
    }

    [Benchmark(Baseline = true)]
    public double DictionaryHit() => _dictionary[_number];

    [Benchmark]
    public float HandleValue() => _handle.Value;

    [Benchmark]
    public void ApplyPendingChangesIdle() => _tokens.ApplyPendingChanges();

    [Benchmark]
    public float GetSingleHit() => _tokens.GetSingle(_number);

    [Benchmark]
    public float GetSingleAliasHit() => _tokens.GetSingle(_alias);

    [Benchmark]
    public float GetSingleTokenPathHit() => _tokens.GetSingle(_numberPath);

    [Benchmark]
    public bool TryGetSingleMiss() => _tokens.TryGetSingle("g24.s9.missing", out _);

    [Benchmark]
    public double GetDimensionHit() => _tokens.GetDimension(_dimension).Value;

    [Benchmark]
    public double GetColorHit() => _tokens.GetColor(_color).Alpha;
}
