using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace AmberIndex.Tests.Support;

/// <summary>
/// The inputs the robustness tests mutate: every embedded fixture (the vendored DTCG suite, the Terrazzo files and the
/// hand-made shapes), cut into the pieces each parser reads, plus hand-written synthetic seeds for shapes the corpus
/// lacks (huge numbers, deep nesting, non-ASCII names, every reference form). Built once, read-only afterwards.
/// </summary>
/// <remarks>
/// <see cref="Files"/> is the whole-file corpus the document loader's mutation test (T13.3.1) feeds to
/// <c>TokenDocument.Load</c> once the loader exists; today the <see cref="RawTokenValue"/> tests slice it.
/// </remarks>
internal static class MutationCorpus
{
    private static readonly JsonReaderOptions LenientReader = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly Lazy<IReadOnlyList<NamedBytes>> LazyFiles = new(LoadFiles);
    private static readonly Lazy<IReadOnlyList<ValueSeed>> LazyValues = new(LoadValues);
    private static readonly Lazy<IReadOnlyList<byte[]>> LazyNumbers = new(LoadNumbers);
    private static readonly Lazy<IReadOnlyList<string>> LazyTexts = new(LoadTexts);

    // Values of every type each parser reads, in the shapes the fixtures rarely or never have.
    private static readonly (string? Type, string Json)[] SyntheticValues =
    [
        ("dimension", "{\"value\": 16, \"unit\": \"px\"}"),
        ("dimension", "{\"value\": -0, \"unit\": \"rem\", \"extra\": [1, {\"a\": null}]}"),
        ("dimension", "{ /* lenient */ \"unit\": \"px\", \"value\": 1.50, }"),
        ("dimension", "\"16px\""),
        ("dimension", "\"1e3rem\""),
        ("dimension", "{\"value\": 1e999, \"unit\": \"px\"}"),
        ("dimension", "\"{size.base}\""),
        ("dimension", "{\"$ref\": \"#/size/base/$value\"}"),
        ("duration", "{\"value\": 200, \"unit\": \"ms\"}"),
        ("duration", "{\"value\": 0.5, \"unit\": \"s\"}"),
        ("duration", "\"200ms\""),
        ("color", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0.5], \"alpha\": 0.25, \"hex\": \"#ff0080\"}"),
        ("color", "{\"colorSpace\": \"hsl\", \"components\": [\"none\", 0, 100]}"),
        ("color", "{\"colorSpace\": \"oklch\", \"components\": [0.5, 0.1, {\"$ref\": \"#/h/$value\"}]}"),
        ("color", "\"#fff\""),
        ("color", "\"#ff000080\""),
        ("fontWeight", "700"),
        ("fontWeight", "\"semi-bold\""),
        ("fontWeight", "1000"),
        ("fontFamily", "[\"Helvetica Neue\", \"\\u00e9l\\u00e8ve\", \"sans-serif\"]"),
        ("fontFamily", "\"\\ud83d\\ude00 Emoji\""),
        ("cubicBezier", "[0.42, 0, 0.58, 1]"),
        ("cubicBezier", "[0, -1e300, 1, 1e300]"),
        ("strokeStyle", "\"dashed\""),
        ("strokeStyle", "{\"dashArray\": [{\"value\": 0.5, \"unit\": \"rem\"}, \"{dash.gap}\"], \"lineCap\": \"round\"}"),
        ("border", "{\"color\": \"{color.border}\", \"width\": {\"value\": 1, \"unit\": \"px\"}, \"style\": {\"dashArray\": [\"2px\"], \"lineCap\": \"butt\"}}"),
        ("transition", "{\"duration\": \"200ms\", \"delay\": {\"value\": 0, \"unit\": \"ms\"}, \"timingFunction\": [0.5, 0, 1, 1]}"),
        ("shadow", "{\"color\": \"#00000080\", \"offsetX\": \"0px\", \"offsetY\": \"4px\", \"blur\": \"8px\", \"spread\": \"0px\", \"inset\": true}"),
        ("shadow", "[\"{shadow.base}\", {\"$ref\": \"#/shadow/other/$value\"}]"),
        ("gradient", "[{\"color\": \"#ff0000\", \"position\": 0}, {\"color\": \"{color.end}\", \"position\": 1.5}]"),
        ("typography", "{\"fontFamily\": [\"Roboto\"], \"fontSize\": \"42px\", \"fontWeight\": \"bold\", \"letterSpacing\": {\"value\": 0.1, \"unit\": \"px\"}, \"lineHeight\": 1.2}"),
        ("number", "-0"),
        ("number", "1e3"),
        ("number", "0.000000000000000000000000000000000000000000001"),
        (null, "[" + new string('[', 62) + new string(']', 62) + "]"),
        (null, "\"" + new string('x', 20_000) + "\""),
    ];

    // Paths, names, aliases and pointers, including the forms the conformance matrix rules on (A06, A16) and long ones.
    private static readonly string[] SyntheticTexts =
    [
        "", "a", "a.b.c", "color.accent.$root", "$root", "a.$root.b", "a..b", ".a", "a.", "a b.c d", "$value", "a.$type",
        "色.アクセント", "\U0001F600.ü", "{a.b}", "{color.accent.$root}", "{a b.c d}", "{}",
        "{a{b}", "{a}{b}", " {a.b}", "{a.b}px", "{.}", "{$root}", "#/a/b", "#/a/b/$value", "#/a/b/$value/components/0",
        "#/a~1b/~0c", "#/~01", "#/", "#", "#a", "/a", "other.tokens.json#/a", "https://example.com/t.json#/a", "#/a/$root",
        "#/a/$root/b", "#/$type", "#/a/$type", "#/a//b", "#/a~2", "#/a~", "#/a.b/c", "#/{a}/b", "#/$value",
        string.Join(".", Enumerable.Repeat("seg", 2000)),
        "#/" + string.Join("/", Enumerable.Repeat("t~1o~0k", 2000)),
        "{" + string.Join(".", Enumerable.Repeat("x", 5000)) + "}",
    ];

    private static readonly string[] SyntheticNumbers =
    [
        "0", "-0", "1", "-1", "1e3", "1E3", "1e+3", "1e-3", "1.50", "-0.0", "0.1", "0.30000000000000004", "123456789",
        "9007199254740992", "9007199254740993", "18446744073709551616", "5e-324", "2.4703282292062327e-324",
        "2.4703282292062328e-324", "4.9406564584124654e-324", "2.2250738585072014e-308", "1.7976931348623157e308",
        "1.7976931348623158e308", "1.7976931348623159e308", "3.4028234663852886e38", "3.4028235677973366e38",
        "1.401298464324817e-45", "7.006492321624085e-46", "1e400", "-1e400", "1e-400", "1e99999999999999999999",
        "0." + new string('0', 1000) + "1e1001", "1" + new string('0', 1000), "1." + new string('9', 900),
        "1" + new string('0', 30) + "e-30", "1e-27", "1e-28", "9999999999999999999e19", "99999999999999999999e-1",
    ];

    /// <summary>Gets every embedded <c>.json</c> fixture's exact bytes, in ordinal name order.</summary>
    public static IReadOnlyList<NamedBytes> Files => LazyFiles.Value;

    /// <summary>Gets every token <c>$value</c> in the fixtures, in place in its file, then the synthetic values.</summary>
    public static IReadOnlyList<ValueSeed> Values => LazyValues.Value;

    /// <summary>Gets every distinct number lexeme in the fixtures, then the synthetic edge cases.</summary>
    public static IReadOnlyList<byte[]> NumberLexemes => LazyNumbers.Value;

    /// <summary>
    /// Gets every distinct member name, string value and token path in the fixtures, then synthetic paths, aliases and
    /// pointers. One pool feeds every string parser: a path is as good an input to the pointer parser as a pointer is.
    /// </summary>
    public static IReadOnlyList<string> Texts => LazyTexts.Value;

    private static List<NamedBytes> LoadFiles() =>
        Fixture.Names
            .Where(name => name.EndsWith(".json", StringComparison.Ordinal))
            .Select(name => new NamedBytes(name, Fixture.ReadBytes(name)))
            .ToList();

    private static List<ValueSeed> LoadValues()
    {
        var values = new List<ValueSeed>();
        foreach (var file in Files)
        {
            foreach (var value in RawValues.FromFixture(file.Name))
            {
                values.Add(new ValueSeed(file.Name + "#" + value.Path, value.Type, file.Bytes, IndexOfSlice(value.Raw), value.Raw.Utf8.Length));
            }
        }

        foreach (var (type, json) in SyntheticValues)
        {
            var prefix = "{\"t\": {\"$type\": \"" + (type ?? "x") + "\", \"$value\": ";
            var file = Encoding.UTF8.GetBytes(prefix + json + "}}");
            values.Add(new ValueSeed("synthetic " + (type ?? "untyped"), type, file, Encoding.UTF8.GetByteCount(prefix), Encoding.UTF8.GetByteCount(json)));
        }

        return values;
    }

    // The value is a view over the fixture's own buffer; its offset there is the segment's.
    private static int IndexOfSlice(RawTokenValue raw) =>
        MemoryMarshal.TryGetArray(raw.Utf8, out var segment)
            ? segment.Offset
            : throw new InvalidOperationException("A fixture value is not a view over an array.");

    private static List<byte[]> LoadNumbers()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var numbers = new List<byte[]>();
        foreach (var file in Files)
        {
            var reader = new Utf8JsonReader(file.Bytes.AsSpan(RawValues.BomLength(file.Bytes)), LenientReader);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.Number && seen.Add(Encoding.UTF8.GetString(reader.ValueSpan.ToArray())))
                {
                    numbers.Add(reader.ValueSpan.ToArray());
                }
            }
        }

        foreach (var number in SyntheticNumbers)
        {
            if (seen.Add(number))
            {
                numbers.Add(Encoding.UTF8.GetBytes(number));
            }
        }

        return numbers;
    }

    private static List<string> LoadTexts()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var texts = new List<string>();
        foreach (var file in Files)
        {
            var reader = new Utf8JsonReader(file.Bytes.AsSpan(RawValues.BomLength(file.Bytes)), LenientReader);
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName && seen.Add(reader.GetString()!))
                {
                    texts.Add(reader.GetString()!);
                }
            }

            foreach (var value in RawValues.FromFixture(file.Name))
            {
                if (seen.Add(value.Path))
                {
                    texts.Add(value.Path);
                }
            }
        }

        foreach (var text in SyntheticTexts)
        {
            if (seen.Add(text))
            {
                texts.Add(text);
            }
        }

        return texts;
    }
}

/// <summary>A fixture's name and exact bytes.</summary>
internal sealed class NamedBytes
{
    public NamedBytes(string name, byte[] bytes)
    {
        Name = name;
        Bytes = bytes;
    }

    public string Name { get; }

    public byte[] Bytes { get; }

    public override string ToString() => Name;
}

/// <summary>
/// One value to mutate: its effective <c>$type</c> (null when it has none) and where its bytes sit in their file, so a
/// mutant can be parsed both alone and in place inside the file. The file buffer is shared, never written.
/// </summary>
internal sealed class ValueSeed
{
    private readonly byte[] _file;

    public ValueSeed(string origin, string? type, byte[] file, int start, int length)
    {
        Origin = origin;
        Type = type;
        _file = file;
        Start = start;
        Length = length;
    }

    /// <summary>The fixture and token path, or "synthetic" and the type.</summary>
    public string Origin { get; }

    public string? Type { get; }

    /// <summary>The value's offset in its file.</summary>
    public int Start { get; }

    /// <summary>The value's length in bytes.</summary>
    public int Length { get; }

    /// <summary>Returns a copy of the value's bytes.</summary>
    public byte[] CopyValue() => _file.AsSpan(Start, Length).ToArray();

    /// <summary>Returns a copy of the file with <paramref name="value"/> in place of the seed value.</summary>
    public byte[] FileWith(byte[] value)
    {
        var file = new byte[_file.Length - Length + value.Length];
        Buffer.BlockCopy(_file, 0, file, 0, Start);
        Buffer.BlockCopy(value, 0, file, Start, value.Length);
        Buffer.BlockCopy(_file, Start + Length, file, Start + value.Length, _file.Length - Start - Length);
        return file;
    }

    public override string ToString() => Origin;
}
