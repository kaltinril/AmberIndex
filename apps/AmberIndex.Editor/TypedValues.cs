namespace AmberIndex.Editor;

using System;
using System.Text.Json;
using AmberIndex.Editor.ValueEditors;

/// <summary>
/// Typed values for the add dialog's form editors: a default value for each official type, reading JSON as the library
/// resolves it, and writing a typed value as the JSON the library's own writer makes, so the editor never formats a value
/// itself.
/// </summary>
internal static class TypedValues
{
    private const string Path = "t";
    private const string Black = """{ "colorSpace": "srgb", "components": [0, 0, 0] }""";
    private const string Shadow = """{ "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.25 }""";
    private const string Ease = "[0.25, 0.1, 0.25, 1]";

    /// <summary>Returns the default <c>$value</c> of a new token of an official type, or null for a type with no form editor.</summary>
    public static string? DefaultJson(string? type) => type switch
    {
        "number" => "0",
        "dimension" => """{ "value": 0, "unit": "px" }""",
        "duration" => """{ "value": 0, "unit": "ms" }""",
        "color" => Black,
        "fontFamily" => "\"Inter\"",
        "fontWeight" => "400",
        "cubicBezier" => Ease,
        "strokeStyle" => "\"solid\"",
        "border" => $$"""{ "color": {{Black}}, "width": { "value": 1, "unit": "px" }, "style": "solid" }""",
        "shadow" => $$"""{ "color": {{Shadow}}, "offsetX": { "value": 0, "unit": "px" }, "offsetY": { "value": 4, "unit": "px" }, "blur": { "value": 8, "unit": "px" }, "spread": { "value": 0, "unit": "px" } }""",
        "gradient" => $$"""[{ "color": {{Black}}, "position": 0 }, { "color": { "colorSpace": "srgb", "components": [1, 1, 1] }, "position": 1 }]""",
        "transition" => $$"""{ "duration": { "value": 200, "unit": "ms" }, "delay": { "value": 0, "unit": "ms" }, "timingFunction": {{Ease}} }""",
        "typography" => """{ "fontFamily": "Inter", "fontSize": { "value": 16, "unit": "px" }, "fontWeight": 400, "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.5 }""",
        _ => null,
    };

    /// <summary>
    /// Reads <paramref name="json"/> as a <c>$value</c> of <paramref name="type"/>, as the library resolves it: a
    /// <see cref="double"/> for <c>number</c>, otherwise the library's struct. Null for a type with no form editor or a
    /// value the type does not take.
    /// </summary>
    public static object? Read(string? type, string json)
    {
        if (!ValueEditorFactory.IsSupported(type))
        {
            return null;
        }

        var set = new TokenSet();
        try
        {
            set.AddLayer(TokenDocument.Load("{\"" + Path + "\":{\"$type\":" + JsonSerializerString(type!) + ",\"$value\":" + json + "}}"));
        }
        catch (ArgumentException)
        {
            return null;
        }

        return type switch
        {
            "number" when set.TryGetDouble(Path, out var value) => value,
            "dimension" when set.TryGetDimension(Path, out var value) => value,
            "duration" when set.TryGetDuration(Path, out var value) => value,
            "color" when set.TryGetColor(Path, out var value) => value,
            "fontFamily" when set.TryGetFontFamily(Path, out var value) => value,
            "fontWeight" when set.TryGetFontWeight(Path, out var value) => value,
            "cubicBezier" when set.TryGetCubicBezier(Path, out var value) => value,
            "strokeStyle" when set.TryGetStrokeStyle(Path, out var value) => value,
            "border" when set.TryGetBorder(Path, out var value) => value,
            "shadow" when set.TryGetShadow(Path, out var value) => value,
            "gradient" when set.TryGetGradient(Path, out var value) => value,
            "transition" when set.TryGetTransition(Path, out var value) => value,
            "typography" when set.TryGetTypography(Path, out var value) => value,
            _ => null,
        };
    }

    /// <summary>Writes a typed value (a number or one of the library's structs) as the JSON the library's builder writes.</summary>
    /// <exception cref="ArgumentException">The value is not a token value.</exception>
    public static string ToJson(object typed)
    {
        var builder = new TokenDocumentBuilder();
        _ = typed switch
        {
            double value => builder.Token(Path, value),
            TokenDimension value => builder.Token(Path, value),
            TokenDuration value => builder.Token(Path, value),
            TokenColor value => builder.Token(Path, value),
            TokenFontFamily value => builder.Token(Path, value),
            TokenFontWeight value => builder.Token(Path, value),
            TokenCubicBezier value => builder.Token(Path, value),
            TokenStrokeStyle value => builder.Token(Path, value),
            TokenBorder value => builder.Token(Path, value),
            TokenShadow value => builder.Token(Path, value),
            TokenGradient value => builder.Token(Path, value),
            TokenTransition value => builder.Token(Path, value),
            TokenTypography value => builder.Token(Path, value),
            _ => throw new ArgumentException("A " + typed.GetType().Name + " is not a token value.", nameof(typed)),
        };

        var set = new TokenSet();
        set.AddLayer(builder.Build());
        return set.TryGetInfo(Path, out var info) && info?.WrittenValue is { } written
            ? written.GetRawText()
            : throw new ArgumentException("The library wrote no value for this " + typed.GetType().Name + ".", nameof(typed));
    }

    private static string JsonSerializerString(string text)
    {
        using var stream = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStringValue(text);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

}
