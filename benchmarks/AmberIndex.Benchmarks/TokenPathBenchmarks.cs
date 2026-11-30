using System;
using System.Collections.Generic;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>The path a <see cref="TokenPathBenchmarks"/> run uses.</summary>
public enum TokenPathLength
{
    /// <summary>Two segments, as hand-written files mostly use (<c>color.accent</c>).</summary>
    Short,

    /// <summary>Eight segments, as deep design-system files use.</summary>
    Long,
}

/// <summary>
/// <see cref="TokenPath"/>: parsing a dotted path and a curly alias, walking its segments, and the equality and
/// hash code every internal dictionary keyed by a path uses.
/// </summary>
[MemoryDiagnoser]
public class TokenPathBenchmarks
{
    private string _dotted = string.Empty;
    private string _alias = string.Empty;
    private TokenPath _path;
    private TokenPath _equalPath;

    [ParamsAllValues]
    public TokenPathLength Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _dotted = Length switch
        {
            TokenPathLength.Short => "color.accent",
            TokenPathLength.Long => "base.color.neutral.emphasis.plus.button.hover.background",
            _ => throw new ArgumentOutOfRangeException(nameof(Length), Length, null),
        };
        _alias = "{" + _dotted + "}";

        // A separate string instance, so equality compares characters instead of stopping at reference equality.
        if (!TokenPath.TryParse(_dotted, out _path) || !TokenPath.TryParse(new string(_dotted.ToCharArray()), out _equalPath))
        {
            throw new InvalidOperationException($"'{_dotted}' is not a valid path.");
        }
    }

    [Benchmark]
    public bool TryParse() => TokenPath.TryParse(_dotted, out _);

    [Benchmark]
    public bool TryParseAlias() => TokenPath.TryParseAlias(_alias, out _);

    [Benchmark]
    public int EnumerateSegments()
    {
        var length = 0;
        foreach (var segment in _path.Segments)
        {
            length += segment.Length;
        }

        return length;
    }

    [Benchmark]
    public bool OrdinalComparerEquals() => TokenPath.OrdinalComparer.Equals(_path, _equalPath);

    [Benchmark]
    public int OrdinalComparerGetHashCode() => TokenPath.OrdinalComparer.GetHashCode(_path);
}

/// <summary>
/// A hit lookup in a <see cref="Dictionary{TKey, TValue}"/> of 5,000 paths keyed with
/// <see cref="TokenPath.OrdinalComparer"/>, per lookup, against the same lookup keyed by plain strings.
/// The paths are the synthetic generator's (<see cref="SyntheticTokenFile.PathOf"/>).
/// </summary>
[MemoryDiagnoser]
public class TokenPathLookupBenchmarks
{
    private const int EntryCount = 5_000;

    private readonly Dictionary<TokenPath, int> _byPath = new(EntryCount, TokenPath.OrdinalComparer);
    private readonly Dictionary<string, int> _byString = new(EntryCount, StringComparer.Ordinal);
    private TokenPath[] _pathKeys = [];
    private string[] _stringKeys = [];

    [GlobalSetup]
    public void Setup()
    {
        _pathKeys = new TokenPath[EntryCount];
        _stringKeys = new string[EntryCount];
        for (var i = 0; i < EntryCount; i++)
        {
            var text = SyntheticTokenFile.PathOf(i);
            if (!TokenPath.TryParse(text, out var path))
            {
                throw new InvalidOperationException($"'{text}' is not a valid path.");
            }

            _byPath.Add(path, i);
            _byString.Add(text, i);

            // Lookup keys are separate string instances, as a consumer's path strings would be.
            var copy = new string(text.ToCharArray());
            TokenPath.TryParse(copy, out _pathKeys[i]);
            _stringKeys[i] = copy;
        }
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = EntryCount)]
    public int StringDictionaryLookup()
    {
        var sum = 0;
        foreach (var key in _stringKeys)
        {
            sum += _byString[key];
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = EntryCount)]
    public int TokenPathDictionaryLookup()
    {
        var sum = 0;
        foreach (var key in _pathKeys)
        {
            sum += _byPath[key];
        }

        return sum;
    }
}
