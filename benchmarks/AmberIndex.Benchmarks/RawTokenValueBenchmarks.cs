using System;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>The kind of value a <see cref="RawTokenValueBenchmarks"/> run views.</summary>
public enum RawValueShape
{
    /// <summary>A short number lexeme.</summary>
    Number,

    /// <summary>A curly-brace alias string.</summary>
    Alias,

    /// <summary>A color object as the Primer fixture writes it.</summary>
    Color,
}

/// <summary>
/// <see cref="RawTokenValue"/>: building the view (with and without classifying its kind), reading
/// <see cref="RawTokenValue.Kind"/>, and copying the text out with <see cref="RawTokenValue.GetRawText"/>.
/// </summary>
[MemoryDiagnoser]
public class RawTokenValueBenchmarks
{
    private const string ColorText =
        "{ \"colorSpace\": \"srgb\", \"components\": [0.12156862745098039, 0.13725490196078433, 0.1568627450980392], \"alpha\": 1, \"hex\": \"#1f2328\" }";

    private static readonly byte[] Source = Encoding.UTF8.GetBytes(
        "{ \"n\": { \"$type\": \"number\", \"$value\": 1.5 },"
        + " \"a\": { \"$type\": \"color\", \"$value\": \"{base.color.black}\" },"
        + " \"c\": { \"$type\": \"color\", \"$value\": " + ColorText + " } }");

    private int _start;
    private int _length;
    private RawValueKind _kind;
    private string _type = string.Empty;
    private RawTokenValue _value;

    [ParamsAllValues]
    public RawValueShape Shape { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var (text, kind, type) = Shape switch
        {
            RawValueShape.Number => ("1.5", RawValueKind.Number, "number"),
            RawValueShape.Alias => ("\"{base.color.black}\"", RawValueKind.String, "color"),
            RawValueShape.Color => (ColorText, RawValueKind.Object, "color"),
            _ => throw new ArgumentOutOfRangeException(nameof(Shape), Shape, null),
        };

        _start = IndexOf(Source, Encoding.UTF8.GetBytes(text));
        _length = Encoding.UTF8.GetByteCount(text);
        _kind = kind;
        _type = type;
        _value = new RawTokenValue(Source, _start, _length, _kind, _type);
        if (_value.GetRawText() != text || new RawTokenValue(Source, _start, _length, _type).Kind != kind)
        {
            throw new InvalidOperationException($"The {Shape} slice does not view '{text}'.");
        }
    }

    /// <summary>The checked constructor that classifies the kind from the first byte.</summary>
    [Benchmark]
    public RawTokenValue ConstructClassifying() => new(Source, _start, _length, _type);

    /// <summary>The tree builder's constructor, which is given the kind.</summary>
    [Benchmark]
    public RawTokenValue ConstructKnownKind() => new(Source, _start, _length, _kind, _type);

    [Benchmark]
    public RawValueKind Kind() => _value.Kind;

    [Benchmark]
    public string GetRawText() => _value.GetRawText();

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        var index = haystack.AsSpan().IndexOf(needle);
        return index >= 0 ? index : throw new InvalidOperationException("Sample value not found in the source buffer.");
    }
}
