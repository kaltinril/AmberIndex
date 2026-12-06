namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Collections.Generic;

/// <summary>
/// The named font weights of spec 8.4 as the editor offers them, and the library's keyword weights. A keyword
/// <see cref="TokenFontWeight"/> has no public constructor, so the keyword values are read once through the library from a
/// token file naming each of them, the same route a loaded file takes.
/// </summary>
internal static class FontWeightNames
{
    /// <summary>The weights the drop-down offers, each with its spec name and a caption.</summary>
    public static readonly (double Value, string Keyword, string Caption)[] Standard =
    [
        (100, "thin", "100  Thin"),
        (200, "extra-light", "200  Extra light"),
        (300, "light", "300  Light"),
        (400, "normal", "400  Normal"),
        (500, "medium", "500  Medium"),
        (600, "semi-bold", "600  Semi bold"),
        (700, "bold", "700  Bold"),
        (800, "extra-bold", "800  Extra bold"),
        (900, "black", "900  Black"),
        (950, "extra-black", "950  Extra black"),
    ];

    private static readonly Lazy<Dictionary<string, TokenFontWeight>> Keywords = new(Load);

    /// <summary>Returns the index in <see cref="Standard"/> of <paramref name="value"/>, or -1.</summary>
    public static int IndexOf(double value) => Array.FindIndex(Standard, s => s.Value.Equals(value));

    /// <summary>Returns the keyword weight for <paramref name="keyword"/>, or a numeric weight when the library has no such name.</summary>
    public static TokenFontWeight Keyword(string keyword, double value) =>
        Keywords.Value.TryGetValue(keyword, out var weight) ? weight : new TokenFontWeight(value);

    private static Dictionary<string, TokenFontWeight> Load()
    {
        var json = new System.Text.StringBuilder("{\"w\":{\"$type\":\"fontWeight\"");
        foreach (var (_, keyword, _) in Standard)
        {
            json.Append(",\"").Append(keyword).Append("\":{\"$value\":\"").Append(keyword).Append("\"}");
        }

        json.Append("}}");
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(json.ToString()));
        var weights = new Dictionary<string, TokenFontWeight>(StringComparer.Ordinal);
        foreach (var (_, keyword, _) in Standard)
        {
            if (set.TryGetFontWeight("w." + keyword, out var weight) && weight.Keyword == keyword)
            {
                weights[keyword] = weight;
            }
        }

        return weights;
    }
}
