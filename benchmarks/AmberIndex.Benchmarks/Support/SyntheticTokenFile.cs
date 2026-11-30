using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Benchmarks.Support;

/// <summary>
/// Generates a DTCG token file with exactly N tokens, the same bytes for a given N and seed on every target.
/// Token i lives at <c>g{i/100}.s{(i/10)%10}.t{i%10}</c>. About 40% are <c>number</c>, 25% <c>dimension</c>,
/// 15% <c>color</c> and 20% aliases to an earlier token (so chains occur and cycles cannot), written one token per
/// line with two-space indentation and LF line endings.
/// </summary>
internal static class SyntheticTokenFile
{
    public const ulong DefaultSeed = 0xA3BE41DE7C0FFEE5UL;

    // Locks the output across targets and runtimes: number text comes from the D-08 formatter and the random
    // source is SplitMix64, so this must match byte for byte on net10.0 and net48 alike.
    private const string GoldenTwelveTokens =
        "{\n"
        + "  \"g0\": {\n"
        + "    \"s0\": {\n"
        + "      \"t0\": { \"$type\": \"number\", \"$value\": 8.3 },\n"
        + "      \"t1\": { \"$type\": \"number\", \"$value\": 0.6862745098039216 },\n"
        + "      \"t2\": { \"$value\": \"{g0.s0.t0}\" },\n"
        + "      \"t3\": { \"$type\": \"dimension\", \"$value\": { \"value\": 72.5, \"unit\": \"px\" } },\n"
        + "      \"t4\": { \"$type\": \"dimension\", \"$value\": { \"value\": 177.5, \"unit\": \"px\" } },\n"
        + "      \"t5\": { \"$value\": \"{g0.s0.t1}\" },\n"
        + "      \"t6\": { \"$type\": \"dimension\", \"$value\": { \"value\": 90.5, \"unit\": \"rem\" } },\n"
        + "      \"t7\": { \"$type\": \"dimension\", \"$value\": { \"value\": 134.75, \"unit\": \"px\" } },\n"
        + "      \"t8\": { \"$value\": \"{g0.s0.t0}\" },\n"
        + "      \"t9\": { \"$type\": \"dimension\", \"$value\": { \"value\": 54.5, \"unit\": \"rem\" } }\n"
        + "    },\n"
        + "    \"s1\": {\n"
        + "      \"t0\": { \"$type\": \"number\", \"$value\": 0.8431372549019608 },\n"
        + "      \"t1\": { \"$type\": \"number\", \"$value\": 8.83 }\n"
        + "    }\n"
        + "  }\n"
        + "}\n";

    /// <summary>
    /// Generates the file. With <paramref name="trivia"/>, every group of ten tokens also gets a <c>//</c> comment
    /// line before it and a trailing comma after its last token: the same tokens, so a lenient load succeeds and a
    /// Strict load reports two violations per group (<see cref="TriviaViolationCount"/>).
    /// </summary>
    public static byte[] Generate(int tokenCount, ulong seed = DefaultSeed, bool trivia = false)
    {
        if (tokenCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(tokenCount), tokenCount, "A token file needs at least one token.");
        }

        var random = new SplitMix64(seed);
        var text = new StringBuilder(tokenCount * 96);
        text.Append("{\n");
        for (var i = 0; i < tokenCount; i++)
        {
            if (i % 100 == 0)
            {
                text.Append("  \"g").Append(Index(i / 100)).Append("\": {\n");
            }

            if (i % 10 == 0)
            {
                if (trivia)
                {
                    text.Append("    // g").Append(Index(i / 100)).Append(".s").Append(Index(i / 10 % 10)).Append('\n');
                }

                text.Append("    \"s").Append(Index(i / 10 % 10)).Append("\": {\n");
            }

            text.Append("      \"t").Append(Index(i % 10)).Append("\": { ");
            AppendToken(text, random, i);
            text.Append(" }");

            var last = i == tokenCount - 1;
            text.Append(!trivia && (last || (i + 1) % 10 == 0) ? "\n" : ",\n");
            if (last || (i + 1) % 10 == 0)
            {
                text.Append(last || (i + 1) % 100 == 0 ? "    }\n" : "    },\n");
            }

            if (last || (i + 1) % 100 == 0)
            {
                text.Append(last ? "  }\n" : "  },\n");
            }
        }

        text.Append("}\n");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    /// <summary>The comments plus trailing commas in a trivia file of <paramref name="tokenCount"/> tokens.</summary>
    public static int TriviaViolationCount(int tokenCount) => 2 * ((tokenCount + 9) / 10);

    public static string PathOf(int index) => $"g{Index(index / 100)}.s{Index(index / 10 % 10)}.t{Index(index % 10)}";

    /// <summary>
    /// Throws unless the generator is deterministic and its output for <paramref name="tokenCount"/> is valid JSON
    /// holding exactly that many tokens, every alias naming an earlier token.
    /// </summary>
    public static void SelfCheck(int tokenCount)
    {
        var golden = Encoding.UTF8.GetString(Generate(12));
        if (golden != GoldenTwelveTokens)
        {
            throw new InvalidOperationException($"SyntheticTokenFile output changed. Expected:\n{GoldenTwelveTokens}\nActual:\n{golden}");
        }

        var bytes = Generate(tokenCount);
        if (!bytes.AsSpan().SequenceEqual(Generate(tokenCount)))
        {
            throw new InvalidOperationException("SyntheticTokenFile is not deterministic for one seed.");
        }

        var paths = new Dictionary<string, int>(StringComparer.Ordinal);
        var aliases = new List<(int Index, string Target)>();
        using (var document = JsonDocument.Parse(bytes))
        {
            Collect(document.RootElement, string.Empty, paths, aliases);
        }

        if (paths.Count != tokenCount)
        {
            throw new InvalidOperationException($"SyntheticTokenFile wrote {paths.Count} tokens, expected {tokenCount}.");
        }

        for (var i = 0; i < tokenCount; i++)
        {
            if (!paths.TryGetValue(PathOf(i), out var index) || index != i)
            {
                throw new InvalidOperationException($"Token {i} is not at {PathOf(i)}.");
            }
        }

        foreach (var (index, target) in aliases)
        {
            if (!paths.TryGetValue(target, out var targetIndex) || targetIndex >= index)
            {
                throw new InvalidOperationException($"The alias at {PathOf(index)} names '{target}', which is not an earlier token.");
            }
        }
    }

    private static void AppendToken(StringBuilder text, SplitMix64 random, int index)
    {
        var roll = random.Next(100);
        if (index > 0 && roll < 20)
        {
            text.Append("\"$value\": \"{").Append(PathOf(random.Next(index))).Append("}\"");
        }
        else if (roll < 60)
        {
            text.Append("\"$type\": \"number\", \"$value\": ").Append(NumberLexeme(random));
        }
        else if (roll < 85)
        {
            text.Append("\"$type\": \"dimension\", \"$value\": { \"value\": ")
                .Append(JsonNumber.FormatDouble(random.Next(1000) / 4.0))
                .Append(", \"unit\": \"").Append(random.Next(2) == 0 ? "px" : "rem").Append("\" }");
        }
        else
        {
            text.Append("\"$type\": \"color\", \"$value\": { \"colorSpace\": \"srgb\", \"components\": [")
                .Append(ColorComponent(random)).Append(", ")
                .Append(ColorComponent(random)).Append(", ")
                .Append(ColorComponent(random)).Append("], \"alpha\": ")
                .Append(JsonNumber.FormatDouble(random.Next(101) / 100.0)).Append(" }");
        }
    }

    // Integers, one and two decimals, and long 255ths like the Primer file's color components.
    private static string NumberLexeme(SplitMix64 random) => random.Next(4) switch
    {
        0 => JsonNumber.FormatDouble(random.Next(1000)),
        1 => JsonNumber.FormatDouble(random.Next(1000) / 10.0),
        2 => JsonNumber.FormatDouble(random.Next(1000) / 100.0),
        _ => ColorComponent(random),
    };

    private static string ColorComponent(SplitMix64 random) => JsonNumber.FormatDouble(random.Next(256) / 255.0);

    private static string Index(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Collect(JsonElement group, string prefix, Dictionary<string, int> paths, List<(int Index, string Target)> aliases)
    {
        foreach (var member in group.EnumerateObject())
        {
            var path = prefix.Length == 0 ? member.Name : prefix + "." + member.Name;
            if (member.Value.TryGetProperty("$value", out var value))
            {
                var index = paths.Count;
                paths.Add(path, index);
                if (value.ValueKind == JsonValueKind.String)
                {
                    var alias = value.GetString()!;
                    aliases.Add((index, alias.Substring(1, alias.Length - 2)));
                }
            }
            else
            {
                Collect(member.Value, path, paths, aliases);
            }
        }
    }
}
