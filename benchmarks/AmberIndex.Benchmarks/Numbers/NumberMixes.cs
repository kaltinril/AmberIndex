using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using AmberIndex.Benchmarks.Support;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Benchmarks.Numbers;

/// <summary>The number inputs a benchmark runs over.</summary>
public enum NumberMix
{
    /// <summary>Short decimals and integers, the bulk of hand-written token files (16, 1.5, 0.25).</summary>
    Short,

    /// <summary>Long and hard cases: 17-digit color components, halfway and boundary values, huge mantissas.</summary>
    Long,

    /// <summary>Every number in the GitHub Primer fixture, in file order (mostly 1, 0 and long color components).</summary>
    Primer,
}

/// <summary>
/// Builds each mix as exactly <see cref="Count"/> inputs, cycling through its source list, so a benchmark with
/// <c>OperationsPerInvoke = Count</c> reports the time per number and mixes compare directly.
/// </summary>
internal static class NumberMixes
{
    public const int Count = 4096;

    private static readonly string[] ShortLexemes =
    [
        "16", "1.5", "0.25", "0", "1", "12", "4", "0.5", "100", "8", "-2", "24", "2.5", "0.75", "1000", "32",
    ];

    private static readonly string[] LongLexemes =
    [
        "0.12156862745098039",
        "0.1568627450980392",
        "0.30000000000000004",
        "3.141592653589793",
        "1.7976931348623157e308",
        "4.9e-324",
        "2.2250738585072014e-308",
        "2.2250738585072011e-308",
        "9007199254740993",
        "1.00000000000000011102230246251565404236316680908203125",
        "123456789012345678901234567890",
        "1e21",
        "1.5e-7",
        "-0",
        "0.000001",
        "16777217",
        "7.038531e-26",
        "1.1754943508222875e-38",
        "3.4028234663852886e38",
        "-1.2345678901234567e-89",
    ];

    /// <summary>The mix as UTF-8 lexemes, the parser's input.</summary>
    public static byte[][] Lexemes(NumberMix mix) => Cycle(Source(mix));

    /// <summary>The mix as doubles (each lexeme parsed), the double formatter's input.</summary>
    public static double[] Doubles(NumberMix mix)
    {
        var values = new List<double>();
        foreach (var lexeme in Source(mix))
        {
            if (JsonNumber.TryParseDouble(lexeme, out var value))
            {
                values.Add(value);
            }
        }

        return Cycle(values);
    }

    /// <summary>
    /// The mix as floats (each lexeme parsed straight to float), the float formatter's input. Lexemes beyond the
    /// finite float range are left out, since the formatter refuses infinities.
    /// </summary>
    public static float[] Singles(NumberMix mix)
    {
        var values = new List<float>();
        foreach (var lexeme in Source(mix))
        {
            if (JsonNumber.TryParseSingle(lexeme, out var value))
            {
                values.Add(value);
            }
        }

        return Cycle(values);
    }

    private static List<byte[]> Source(NumberMix mix) => mix switch
    {
        NumberMix.Short => Utf8(ShortLexemes),
        NumberMix.Long => Utf8(LongLexemes),
        NumberMix.Primer => PrimerLexemes(),
        _ => throw new ArgumentOutOfRangeException(nameof(mix), mix, null),
    };

    private static List<byte[]> Utf8(string[] lexemes)
    {
        var list = new List<byte[]>(lexemes.Length);
        foreach (var lexeme in lexemes)
        {
            list.Add(Encoding.UTF8.GetBytes(lexeme));
        }

        return list;
    }

    private static List<byte[]> PrimerLexemes()
    {
        var lexemes = new List<byte[]>();
        var reader = new Utf8JsonReader(EmbeddedFixture.ReadBytes(EmbeddedFixture.Primer));
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.Number)
            {
                lexemes.Add(reader.ValueSpan.ToArray());
            }
        }

        return lexemes;
    }

    private static T[] Cycle<T>(List<T> source)
    {
        if (source.Count == 0)
        {
            throw new InvalidOperationException("A number mix has no inputs.");
        }

        var result = new T[Count];
        for (var i = 0; i < Count; i++)
        {
            result[i] = source[i % source.Count];
        }

        return result;
    }
}
