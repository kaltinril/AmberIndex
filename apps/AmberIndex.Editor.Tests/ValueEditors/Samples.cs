using System.Collections.Generic;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>
/// One typed value per official type, read through the library from a token file, exactly as the integrator gets them:
/// keyword font weights, rem and seconds units, an srgb color with a hex fallback, a non-srgb color, both stroke style
/// forms, a two-layer shadow.
/// </summary>
internal static class Samples
{
    public const string Json = """
        {
          "number": { "$type": "number", "$value": 12.5 },
          "dimension": { "$type": "dimension", "$value": { "value": 16, "unit": "px" } },
          "dimensionRem": { "$type": "dimension", "$value": { "value": 1.5, "unit": "rem" } },
          "duration": { "$type": "duration", "$value": { "value": 200, "unit": "ms" } },
          "color": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0], "hex": "#ff8000" } },
          "colorAlpha": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [0, 0.4, 0.8], "alpha": 0.5 } },
          "colorOklch": { "$type": "color", "$value": { "colorSpace": "oklch", "components": [0.7, 0.15, 40] } },
          "colorNone": { "$type": "color", "$value": { "colorSpace": "hsl", "components": ["none", 0, 100] } },
          "fontFamily": { "$type": "fontFamily", "$value": ["Inter", "Helvetica", "sans-serif"] },
          "fontFamilyOne": { "$type": "fontFamily", "$value": "Inter" },
          "fontWeight": { "$type": "fontWeight", "$value": "bold" },
          "fontWeightNumber": { "$type": "fontWeight", "$value": 450 },
          "cubicBezier": { "$type": "cubicBezier", "$value": [0.42, 0, 0.58, 1] },
          "cubicBezierCustom": { "$type": "cubicBezier", "$value": [0.3, -0.4, 0.7, 1.4] },
          "strokeStyle": { "$type": "strokeStyle", "$value": "dashed" },
          "strokeStyleDashes": { "$type": "strokeStyle", "$value": { "dashArray": [{ "value": 4, "unit": "px" }, { "value": 2, "unit": "px" }], "lineCap": "round" } },
          "border": { "$type": "border", "$value": {
            "color": { "colorSpace": "srgb", "components": [0.2, 0.2, 0.2] },
            "width": { "value": 2, "unit": "px" },
            "style": "solid" } },
          "shadow": { "$type": "shadow", "$value": [
            { "color": { "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.25 }, "offsetX": { "value": 0, "unit": "px" }, "offsetY": { "value": 4, "unit": "px" }, "blur": { "value": 12, "unit": "px" }, "spread": { "value": 0, "unit": "px" } },
            { "color": { "colorSpace": "srgb", "components": [1, 1, 1], "alpha": 0.5 }, "offsetX": { "value": 0, "unit": "px" }, "offsetY": { "value": 1, "unit": "px" }, "blur": { "value": 0, "unit": "px" }, "spread": { "value": 0, "unit": "px" }, "inset": true } ] },
          "gradient": { "$type": "gradient", "$value": [
            { "color": { "colorSpace": "srgb", "components": [1, 0.5, 0] }, "position": 0 },
            { "color": { "colorSpace": "srgb", "components": [0.2, 0.1, 0.6] }, "position": 1 } ] },
          "transition": { "$type": "transition", "$value": {
            "duration": { "value": 200, "unit": "ms" },
            "delay": { "value": 0, "unit": "ms" },
            "timingFunction": [0.25, 0.1, 0.25, 1] } },
          "typography": { "$type": "typography", "$value": {
            "fontFamily": ["Inter", "sans-serif"],
            "fontSize": { "value": 16, "unit": "px" },
            "fontWeight": 600,
            "letterSpacing": { "value": 0, "unit": "px" },
            "lineHeight": 1.4 } }
        }
        """;

    private static readonly TokenSet Set = Load();

    /// <summary>The official types, each with the sample token of that name.</summary>
    public static IEnumerable<string> Types =>
        ["number", "dimension", "duration", "color", "fontFamily", "fontWeight", "cubicBezier", "strokeStyle", "border", "shadow", "gradient", "transition", "typography"];

    /// <summary>Returns the typed value of the sample token at <paramref name="path"/>, as the library resolves it.</summary>
    public static object Get(string path)
    {
        var info = Set.TryGetInfo(path, out var found) ? found : throw new KeyNotFoundException(path);
        object? value = info.Type switch
        {
            "number" => Set.TryGetDouble(path, out var v) ? v : null,
            "dimension" => Set.TryGetDimension(path, out var v) ? v : null,
            "duration" => Set.TryGetDuration(path, out var v) ? v : null,
            "color" => Set.TryGetColor(path, out var v) ? v : null,
            "fontFamily" => Set.TryGetFontFamily(path, out var v) ? v : null,
            "fontWeight" => Set.TryGetFontWeight(path, out var v) ? v : null,
            "cubicBezier" => Set.TryGetCubicBezier(path, out var v) ? v : null,
            "strokeStyle" => Set.TryGetStrokeStyle(path, out var v) ? v : null,
            "border" => Set.TryGetBorder(path, out var v) ? v : null,
            "shadow" => Set.TryGetShadow(path, out var v) ? v : null,
            "gradient" => Set.TryGetGradient(path, out var v) ? v : null,
            "transition" => Set.TryGetTransition(path, out var v) ? v : null,
            "typography" => Set.TryGetTypography(path, out var v) ? v : null,
            _ => null,
        };
        return value ?? throw new KeyNotFoundException($"{path} did not resolve: {string.Join("; ", Set.Errors)}");
    }

    public static T Get<T>(string path) => (T)Get(path);

    public static TokenDimension Px(double value) => new(value, TokenDimensionUnit.Px);

    public static TokenColor Srgb(double red, double green, double blue, double alpha = 1) => new(TokenColorSpace.Srgb, red, green, blue, alpha);

    private static TokenSet Load()
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(Json));
        return set;
    }
}
