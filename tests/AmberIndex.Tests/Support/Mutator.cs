using System;
using System.Collections.Generic;
using System.Text;

namespace AmberIndex.Tests.Support;

/// <summary>One way <see cref="Mutator"/> changes its input.</summary>
internal enum MutationKind
{
    /// <summary>Flips one bit of one element.</summary>
    FlipBit,

    /// <summary>Replaces one element with a random one.</summary>
    SetRandom,

    /// <summary>Replaces one element with a structurally interesting one (a quote, a brace, a UTF-8 lead byte, a surrogate).</summary>
    SetInteresting,

    /// <summary>Inserts one to four interesting elements.</summary>
    InsertInteresting,

    /// <summary>Deletes one element.</summary>
    DeleteOne,

    /// <summary>Deletes a span.</summary>
    DeleteSpan,

    /// <summary>Cuts the input short.</summary>
    Truncate,

    /// <summary>Copies a span to another place, sometimes many times over.</summary>
    DuplicateSpan,

    /// <summary>Inserts a dictionary token (<c>{</c>, <c>"$ref"</c>, <c>"\ud800"</c>, <c>{a.b}</c>, <c>~1</c>, a comment).</summary>
    InsertToken,

    /// <summary>Replaces a short span with a dictionary token.</summary>
    ReplaceWithToken,

    /// <summary>Replaces a JSON string literal with a number lexeme.</summary>
    StringToNumber,

    /// <summary>Replaces a run of number characters with a JSON string literal.</summary>
    NumberToString,

    /// <summary>Inserts deep nesting around the reader's depth limit of 64, closed or not.</summary>
    DeepNesting,

    /// <summary>Inserts or substitutes a number with a huge exponent or a very long mantissa.</summary>
    HugeNumber,

    /// <summary>Inserts a byte sequence that is not UTF-8, or (for text) a lone surrogate.</summary>
    InvalidEncoding,
}

/// <summary>
/// The mutation engine for the robustness tests (F13.3): from a seed and a source, it produces byte flips, insertions,
/// deletions, truncations, duplicated or removed spans, and token-level mutations. Bytes and UTF-16 text share one
/// engine, so the same mutations reach the reader-facing parsers (UTF-8 bytes) and the string-facing ones (token paths,
/// aliases, pointers). Deterministic: the same seed and source always give the same output on every target, because the
/// only source of randomness is the in-repo <see cref="SplitMix64"/>, never <see cref="Random"/>.
/// </summary>
/// <remarks>
/// The source is never modified. Output is capped at <see cref="MaxLength"/> elements so one case stays cheap; deep
/// nesting, huge exponents and repeated spans still reach well past every limit the parsers have (64 levels, 800 kept
/// digits, decimal magnitude 400).
/// </remarks>
internal sealed class Mutator
{
    /// <summary>The longest output, in bytes or UTF-16 code units.</summary>
    public const int MaxLength = 64 * 1024;

    private static readonly MutationKind[] AllKinds = (MutationKind[])Enum.GetValues(typeof(MutationKind));

    private static readonly string[] Tokens =
    [
        "{", "}", "[", "]", ",", ":", "\"", "\\", "/", "{}", "[]", "\"\"", ",,", "null", "true", "false",
        "\"\\ud800\"", "\\ud800", "\\udc00", "\\udbff\\udfff", "\\u0000", "\\u", "\\x", "\\\"",
        "\"$ref\"", "{\"$ref\": \"#/a/b\"}", "{\"$ref\": \"#/a/$value/0\"}", "{\"$ref\": 1}", "{\"$ref\": \"#\"}",
        "\"{a.b}\"", "\"{}\"", "\"{a..b}\"", "\"{a{b}\"", "\"{$root}\"", "{a.b}", "$root", ".$root", "$value", "$type",
        "/$value", "#/", "#", "~", "~0", "~1", "~2", "~~", "..", ".", "%2F",
        "-0", "0", "1e3", "1.50", "-0.0e-0", "1E+2", "0.1", "5e-324", "1e999", "1e-999", "2.4703282292062328e-324",
        "1.7976931348623157e308", "1.7976931348623158e308", "01", "1.", ".5", "1e", "+1", "--1", "0x10",
        "/*x*/", "//x\n", "/*", "*/", " ", "\t", "\r\n", "\uFEFF", "\u00E9", "\U0001F600", "\u2028",
        "\"value\"", "\"unit\"", "\"px\"", "\"rem\"", "\"ms\"", "\"s\"", "\"16px\"", "\"200ms\"", "\"#ff0000\"", "\"#fff\"",
        "\"colorSpace\"", "\"srgb\"", "\"hsl\"", "\"components\"", "\"none\"", "\"alpha\"", "\"hex\"",
        "\"dashArray\"", "\"lineCap\"", "\"round\"", "\"solid\"", "\"inset\"", "\"position\"", "\"color\"", "\"width\"",
        "\"style\"", "\"duration\"", "\"delay\"", "\"timingFunction\"", "\"offsetX\"", "\"blur\"", "\"spread\"",
        "\"fontFamily\"", "\"fontSize\"", "\"fontWeight\"", "\"letterSpacing\"", "\"lineHeight\"", "\"bold\"",
        "{\"value\": 1, \"unit\": \"px\"}", "{\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}", "[0, 0, 1, 1]",
    ];

    private static readonly string[] NumberLexemes =
    [
        "0", "-0", "1", "1e3", "1.50", "0.1", "-1.5e-7", "1e21", "5e-324", "9007199254740993", "3.4028235e38",
        "1e400", "1e-400", "123456789012345678901234567890", "0.000000000000000000000000001",
    ];

    private static readonly string[] StringLiterals =
    [
        "\"x\"", "\"\"", "\"16px\"", "\"{a.b}\"", "\"\\ud800\"", "\"none\"", "\"#000\"", "\"1e3ms\"", "\"bold\"",
    ];

    private static readonly byte[] InterestingBytes =
    [
        0x00, 0x09, 0x0A, 0x0D, 0x20, (byte)'"', (byte)'\\', (byte)'/', (byte)'*', (byte)'{', (byte)'}', (byte)'[',
        (byte)']', (byte)',', (byte)':', (byte)'.', (byte)'-', (byte)'+', (byte)'0', (byte)'1', (byte)'9', (byte)'e',
        (byte)'E', (byte)'$', (byte)'~', (byte)'#', (byte)'u', 0x7F, 0x80, 0xBF, 0xC0, 0xC2, 0xE0, 0xED, 0xEF, 0xF0,
        0xF4, 0xF5, 0xFF,
    ];

    private static readonly char[] InterestingChars =
    [
        '\0', '\t', '\n', '\r', ' ', '"', '\\', '/', '{', '}', '[', ']', ',', ':', '.', '-', '+', '0', '1', '9', 'e',
        '$', '~', '#', 'u', '\u007F', '\u0080', '\u00A0', '\u00E9', '\uFEFF', '\uD800', '\uDBFF', '\uDC00', '\uDFFF',
        '\uFFFD', '\uFFFF', '\u2028',
    ];

    // Not UTF-8: a stray continuation byte, overlong forms, an encoded surrogate, a code point above U+10FFFF, truncated
    // sequences and bytes that never appear.
    private static readonly byte[][] InvalidUtf8 =
    [
        [0xFF], [0x80], [0xC2], [0xC0, 0x80], [0xC1, 0xBF], [0xE0, 0x80, 0x80], [0xED, 0xA0, 0x80], [0xED, 0xBF, 0xBF],
        [0xF4, 0x90, 0x80, 0x80], [0xF5, 0x80, 0x80, 0x80], [0xE2, 0x82], [0xF0, 0x9F, 0x98], [0xF8, 0x88, 0x80, 0x80, 0x80],
    ];

    private static readonly string[] LoneSurrogates = ["\uD800", "\uDBFF", "\uDC00", "\uDFFF", "\uDC00\uD800"];

    private readonly SplitMix64 _random;

    /// <summary>Creates an engine whose every choice comes from <paramref name="seed"/>.</summary>
    public Mutator(ulong seed) => _random = new SplitMix64(seed);

    /// <summary>
    /// Returns the seed for one case of a run, so a failing case is replayed from its run seed and index alone, without
    /// replaying the cases before it.
    /// </summary>
    public static ulong CaseSeed(ulong runSeed, int index) =>
        new SplitMix64(runSeed ^ (0x9E3779B97F4A7C15UL * (ulong)(index + 1))).NextUInt64();

    /// <summary>Returns a uniformly drawn integer in [0, <paramref name="exclusiveMax"/>).</summary>
    public int Next(int exclusiveMax) => exclusiveMax <= 1 ? 0 : _random.Next(exclusiveMax);

    /// <summary>Returns true with probability 1 / <paramref name="n"/>.</summary>
    public bool OneIn(int n) => Next(n) == 0;

    /// <summary>Returns one item of <paramref name="items"/>.</summary>
    public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];

    /// <summary>
    /// Applies one to eight stacked mutations to a copy of <paramref name="source"/>; half the time exactly one, so most
    /// mutants stay close to the valid input and reach deep into the parser.
    /// </summary>
    /// <param name="source">The bytes to mutate; never modified.</param>
    /// <param name="applied">Receives the mutations applied, in order, for failure messages.</param>
    public byte[] Mutate(byte[] source, List<MutationKind> applied) => Mutate(source, applied, ByteAlphabet.Instance);

    /// <summary>The UTF-16 counterpart of <see cref="Mutate(byte[], List{MutationKind})"/>, for string inputs.</summary>
    public string Mutate(string source, List<MutationKind> applied) =>
        new(Mutate(source.ToCharArray(), applied, CharAlphabet.Instance));

    /// <summary>Applies exactly one mutation of <paramref name="kind"/> to a copy of <paramref name="source"/>.</summary>
    public byte[] MutateOnce(byte[] source, MutationKind kind) =>
        Cap(Apply(new List<byte>(source), kind, ByteAlphabet.Instance)).ToArray();

    /// <summary>Applies exactly one mutation of <paramref name="kind"/> to a copy of <paramref name="source"/>.</summary>
    public string MutateOnce(string source, MutationKind kind) =>
        new(Cap(Apply(new List<char>(source.ToCharArray()), kind, CharAlphabet.Instance)).ToArray());

    private T[] Mutate<T>(T[] source, List<MutationKind> applied, Alphabet<T> alphabet)
    {
        applied.Clear();
        var count = Next(2) == 0 ? 1 : Next(4) == 0 ? 3 + Next(6) : 2;
        var items = new List<T>(source);
        for (var i = 0; i < count; i++)
        {
            var kind = AllKinds[Next(AllKinds.Length)];
            applied.Add(kind);
            items = Cap(Apply(items, kind, alphabet));
        }

        return items.ToArray();
    }

    private static List<T> Cap<T>(List<T> items)
    {
        if (items.Count > MaxLength)
        {
            items.RemoveRange(MaxLength, items.Count - MaxLength);
        }

        return items;
    }

    private List<T> Apply<T>(List<T> items, MutationKind kind, Alphabet<T> alphabet)
    {
        var n = items.Count;
        switch (kind)
        {
            case MutationKind.FlipBit when n > 0:
                {
                    var at = Next(n);
                    items[at] = alphabet.FlipBit(items[at], Next(alphabet.Bits));
                    break;
                }

            case MutationKind.SetRandom when n > 0:
                items[Next(n)] = alphabet.Random(this);
                break;
            case MutationKind.SetInteresting when n > 0:
                items[Next(n)] = alphabet.Interesting(this);
                break;
            case MutationKind.InsertInteresting:
                {
                    var at = Next(n + 1);
                    for (var i = 1 + Next(4); i > 0; i--)
                    {
                        items.Insert(at, alphabet.Interesting(this));
                    }

                    break;
                }

            case MutationKind.DeleteOne when n > 0:
                items.RemoveAt(Next(n));
                break;
            case MutationKind.DeleteSpan when n > 0:
                {
                    var length = 1 + Next(Math.Max(1, n / 2));
                    items.RemoveRange(Next(n - length + 1), length);
                    break;
                }

            case MutationKind.Truncate when n > 0:
                {
                    var keep = Next(n);
                    items.RemoveRange(keep, n - keep);
                    break;
                }
            case MutationKind.DuplicateSpan when n > 0:
                {
                    var length = 1 + Next(Math.Min(n, 64));
                    var span = items.GetRange(Next(n - length + 1), length);
                    var copies = OneIn(8) ? 2 + Next(256) : 1;
                    var at = Next(n + 1);
                    for (var i = 0; i < copies && items.Count + length <= MaxLength; i++)
                    {
                        items.InsertRange(at, span);
                    }

                    break;
                }

            case MutationKind.InsertToken:
                items.InsertRange(Next(n + 1), alphabet.Encode(Pick(Tokens)));
                break;
            case MutationKind.ReplaceWithToken:
                {
                    var at = Next(n + 1);
                    items.RemoveRange(at, Math.Min(Next(9), n - at));
                    items.InsertRange(at, alphabet.Encode(Pick(Tokens)));
                    break;
                }

            case MutationKind.StringToNumber:
                ReplaceStringLiteral(items, alphabet, alphabet.Encode(Pick(NumberLexemes)));
                break;
            case MutationKind.NumberToString:
                ReplaceNumberRun(items, alphabet, alphabet.Encode(Pick(StringLiterals)));
                break;
            case MutationKind.DeepNesting:
                items.InsertRange(Next(n + 1), alphabet.Encode(DeepNesting()));
                break;
            case MutationKind.HugeNumber:
                {
                    var number = alphabet.Encode(HugeNumber());
                    if (!OneIn(3) || !ReplaceNumberRun(items, alphabet, number))
                    {
                        items.InsertRange(Next(n + 1), number);
                    }

                    break;
                }

            case MutationKind.InvalidEncoding:
                items.InsertRange(Next(n + 1), alphabet.InvalidSequence(this));
                break;
            default:
                // A kind that needs a non-empty input, on an empty one: grow it instead, so no draw is wasted.
                items.InsertRange(0, alphabet.Encode(Pick(Tokens)));
                break;
        }

        return items;
    }

    private string DeepNesting()
    {
        var depth = Pick(new[] { 63, 64, 65, 128, 1 + Next(400) });
        var opener = Pick(new[] { "[", "{\"a\":", "{\"$value\":", "[{\"$ref\":" });
        var closer = opener switch
        {
            "[" => "]",
            "[{\"$ref\":" => "}]",
            _ => "}",
        };
        var text = new StringBuilder(depth * (opener.Length + closer.Length) + 1);
        for (var i = 0; i < depth; i++)
        {
            text.Append(opener);
        }

        if (!OneIn(3))
        {
            text.Append(opener == "[" ? "0" : "\"x\"");
            for (var i = 0; i < depth; i++)
            {
                text.Append(closer);
            }
        }

        return text.ToString();
    }

    private string HugeNumber()
    {
        var text = new StringBuilder();
        if (OneIn(2))
        {
            text.Append('-');
        }

        switch (Next(4))
        {
            case 0:
                // A huge exponent: past every saturation point the parser has (int, long, its own 1e14 cap).
                text.Append('1').Append(Pick(new[] { "e", "E", "e+", "e-", "E-" }));
                text.Append('9', 1 + Next(40));
                break;
            case 1:
                // A mantissa longer than the 800 digits the parser keeps.
                text.Append('1');
                AppendDigits(text, 700 + Next(400));
                break;
            case 2:
                // Leading zeros of a tiny value, then an exponent that brings it back.
                text.Append("0.");
                text.Append('0', 300 + Next(800));
                text.Append("1e").Append(300 + Next(800));
                break;
            default:
                // A long mantissa with a large opposite exponent.
                AppendDigits(text, 1 + Next(3000));
                text.Append("e-").Append(Next(5000));
                break;
        }

        return text.ToString();
    }

    private void AppendDigits(StringBuilder text, int count)
    {
        text.Append((char)('1' + Next(9)));
        for (var i = 1; i < count; i++)
        {
            text.Append((char)('0' + Next(10)));
        }
    }

    // Replaces the string literal starting at a randomly chosen quote; false when the input has no closed literal.
    private bool ReplaceStringLiteral<T>(List<T> items, Alphabet<T> alphabet, T[] replacement)
    {
        var quotes = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            if (alphabet.Is(items[i], '"'))
            {
                quotes.Add(i);
            }
        }

        if (quotes.Count < 2)
        {
            items.InsertRange(Next(items.Count + 1), replacement);
            return false;
        }

        var first = Next(quotes.Count - 1);
        var start = quotes[first];
        var end = quotes[first + 1];
        items.RemoveRange(start, end - start + 1);
        items.InsertRange(start, replacement);
        return true;
    }

    // Replaces a maximal run of number characters containing a randomly chosen digit; false when there is no digit.
    private bool ReplaceNumberRun<T>(List<T> items, Alphabet<T> alphabet, T[] replacement)
    {
        var digits = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            if (alphabet.IsDigit(items[i]))
            {
                digits.Add(i);
            }
        }

        if (digits.Count == 0)
        {
            return false;
        }

        var start = Pick(digits);
        var end = start;
        while (start > 0 && alphabet.IsNumberPart(items[start - 1]))
        {
            start--;
        }

        while (end + 1 < items.Count && alphabet.IsNumberPart(items[end + 1]))
        {
            end++;
        }

        items.RemoveRange(start, end - start + 1);
        items.InsertRange(start, replacement);
        return true;
    }

    // What the engine needs to know about its element type.
    private abstract class Alphabet<T>
    {
        public abstract int Bits { get; }

        public abstract T FlipBit(T item, int bit);

        public abstract T Random(Mutator mutator);

        public abstract T Interesting(Mutator mutator);

        public abstract T[] Encode(string text);

        public abstract T[] InvalidSequence(Mutator mutator);

        public abstract bool Is(T item, char c);

        public bool IsDigit(T item) => IsBetween(item, '0', '9');

        public bool IsNumberPart(T item) => IsDigit(item) || Is(item, '-') || Is(item, '+') || Is(item, '.') || Is(item, 'e') || Is(item, 'E');

        protected abstract bool IsBetween(T item, char low, char high);
    }

    private sealed class ByteAlphabet : Alphabet<byte>
    {
        public static readonly ByteAlphabet Instance = new();

        public override int Bits => 8;

        public override byte FlipBit(byte item, int bit) => (byte)(item ^ (1 << bit));

        public override byte Random(Mutator mutator) => (byte)mutator.Next(256);

        public override byte Interesting(Mutator mutator) => mutator.Pick(InterestingBytes);

        public override byte[] Encode(string text) => Encoding.UTF8.GetBytes(text);

        public override byte[] InvalidSequence(Mutator mutator) => mutator.Pick(InvalidUtf8);

        public override bool Is(byte item, char c) => item == c;

        protected override bool IsBetween(byte item, char low, char high) => item >= low && item <= high;
    }

    private sealed class CharAlphabet : Alphabet<char>
    {
        public static readonly CharAlphabet Instance = new();

        public override int Bits => 16;

        public override char FlipBit(char item, int bit) => (char)(item ^ (1 << bit));

        public override char Random(Mutator mutator) =>
            mutator.OneIn(2) ? (char)(0x20 + mutator.Next(0x5F)) : (char)mutator.Next(0x10000);

        public override char Interesting(Mutator mutator) => mutator.Pick(InterestingChars);

        public override char[] Encode(string text) => text.ToCharArray();

        public override char[] InvalidSequence(Mutator mutator) => mutator.Pick(LoneSurrogates).ToCharArray();

        public override bool Is(char item, char c) => item == c;

        protected override bool IsBetween(char item, char low, char high) => item >= low && item <= high;
    }
}
