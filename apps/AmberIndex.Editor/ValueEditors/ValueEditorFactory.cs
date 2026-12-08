namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>Creates the form editor for a token's official DTCG type.</summary>
public static class ValueEditorFactory
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 64 };

    /// <summary>Gets the types that have a form editor: the official DTCG types the library resolves.</summary>
    public static IReadOnlyList<string> SupportedTypes { get; } =
        ["number", "dimension", "duration", "color", "fontFamily", "fontWeight", "cubicBezier", "strokeStyle", "border", "shadow", "gradient", "transition", "typography"];

    /// <summary>Returns whether <paramref name="resolvedType"/> has a form editor.</summary>
    public static bool IsSupported(string? resolvedType) => resolvedType is not null && ((IList<string>)SupportedTypes).Contains(resolvedType);

    /// <summary>Creates the editor for a token; see <see cref="Create(string?, object?, string?)"/>.</summary>
    public static ValueEditor? Create(string? resolvedType, object? currentTypedValue) => Create(resolvedType, currentTypedValue, null);

    /// <summary>
    /// Creates the editor for a token of type <paramref name="resolvedType"/> showing <paramref name="currentTypedValue"/>
    /// (a <see cref="double"/> for <c>number</c>, otherwise the library's struct, as <c>TokenSet.TryGet...</c> returns it).
    /// </summary>
    /// <param name="resolvedType">The token's resolved <c>$type</c>.</param>
    /// <param name="currentTypedValue">The resolved typed value; null when the token has none (in error).</param>
    /// <param name="writtenJson">
    /// The token's <c>$value</c> as written in the file (raw JSON). Pass it: a value whose written form holds an alias
    /// (<c>"{a.b}"</c>) or a <c>$ref</c> anywhere inside has no form editor, because the typed value is the resolved one
    /// and writing it back would replace the reference with its target's value.
    /// </param>
    /// <returns>
    /// The editor, or null when there is none and the raw JSON box should stay: an unofficial or missing type, no typed
    /// value or one of another type, or a written value with a reference inside or that does not parse.
    /// </returns>
    public static ValueEditor? Create(string? resolvedType, object? currentTypedValue, string? writtenJson)
    {
        if (!IsSupported(resolvedType) || currentTypedValue is null || (writtenJson is not null && !IsPlainValue(writtenJson)))
        {
            return null;
        }

        return (resolvedType, currentTypedValue) switch
        {
            ("number", _) when AsDouble(currentTypedValue) is { } number && double.IsFinite(number) => new NumberEditor(number),
            ("dimension", TokenDimension v) => new DimensionEditor(v),
            ("duration", TokenDuration v) => new DurationEditor(v),
            ("color", TokenColor v) => new ColorEditor(v) { WrittenAsHex = IsHexString(writtenJson) },
            ("fontFamily", TokenFontFamily v) when v.Names.Count > 0 => new FontFamilyEditor(v),
            ("fontWeight", TokenFontWeight v) when v.Value is >= 1 and <= 1000 => new FontWeightEditor(v),
            ("cubicBezier", TokenCubicBezier v) => new CubicBezierEditor(v),
            ("strokeStyle", TokenStrokeStyle v) => new StrokeStyleEditor(v),
            ("border", TokenBorder v) => new BorderEditor(v),
            ("shadow", TokenShadow v) when v.Shadows.Count > 0 => new ShadowEditor(v),
            ("gradient", TokenGradient v) when v.Stops.Count > 0 => new GradientEditor(v),
            ("transition", TokenTransition v) => new TransitionEditor(v),
            ("typography", TokenTypography v) when v.FontFamily.Names.Count > 0 && v.FontWeight.Value is >= 1 and <= 1000 => new TypographyEditor(v),
            _ => null,
        };
    }

    private static double? AsDouble(object value) => value switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        decimal m => (double)m,
        _ => null,
    };

    /// <summary>Returns whether the written value is a JSON string starting with <c>#</c>: a color written as a hex string.</summary>
    internal static bool IsHexString(string? writtenJson) => writtenJson is not null && writtenJson.TrimStart().StartsWith("\"#", StringComparison.Ordinal);

    /// <summary>Returns whether the written value parses and holds no alias string and no <c>$ref</c> member at any depth.</summary>
    internal static bool IsPlainValue(string writtenJson)
    {
        try
        {
            using var document = JsonDocument.Parse(writtenJson, Lenient);
            return IsPlain(document.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsPlain(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var text = element.GetString() ?? string.Empty;
                return !(text.Length >= 3 && text[0] == '{' && text[^1] == '}');
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (!IsPlain(item))
                    {
                        return false;
                    }
                }

                return true;
            case JsonValueKind.Object:
                foreach (var member in element.EnumerateObject())
                {
                    if (member.NameEquals("$ref") || !IsPlain(member.Value))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return true;
        }
    }
}
