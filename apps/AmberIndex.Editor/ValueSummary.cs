namespace AmberIndex.Editor;

using System.Collections.Generic;
using System.Text;
using System.Text.Json;

/// <summary>
/// A token value in words for a read-only line (the alias chip, the alias picker, a value with no form editor): a
/// dimension as <c>4px</c>, a color as its hex, a string as its text, a list joined with commas; anything else as compact
/// JSON, shortened.
/// </summary>
internal static class ValueSummary
{
    private const int MaxLength = 120;
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 64 };

    /// <summary>Returns the value of a token of <paramref name="type"/> written as <paramref name="json"/>, in words.</summary>
    public static string Format(string? type, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "(no value)";
        }

        try
        {
            using var document = JsonDocument.Parse(json, Lenient);
            return Shorten(Describe(document.RootElement));
        }
        catch (JsonException)
        {
            return Shorten(json.Trim());
        }
    }

    private static string Describe(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return value.GetString() ?? string.Empty;
            case JsonValueKind.Array:
                var items = new List<string>();
                foreach (var item in value.EnumerateArray())
                {
                    items.Add(Describe(item));
                }

                return string.Join(", ", items);
            case JsonValueKind.Object:
                return DescribeObject(value);
            default:
                return value.GetRawText();
        }
    }

    private static string DescribeObject(JsonElement value)
    {
        if (value.TryGetProperty("value", out var amount) && value.TryGetProperty("unit", out var unit) && unit.ValueKind == JsonValueKind.String)
        {
            return amount.GetRawText() + unit.GetString();
        }

        if (value.TryGetProperty("colorSpace", out var space) && value.TryGetProperty("components", out var components))
        {
            if (value.TryGetProperty("hex", out var hex) && hex.ValueKind == JsonValueKind.String)
            {
                return hex.GetString() ?? string.Empty;
            }

            var text = space.GetString() + " " + Describe(components);
            return value.TryGetProperty("alpha", out var alpha) ? text + " / " + alpha.GetRawText() : text;
        }

        // A composite (border, shadow, typography): its parts in order, so a row reads "1px solid #000000".
        var parts = new StringBuilder();
        foreach (var member in value.EnumerateObject())
        {
            if (parts.Length > 0)
            {
                parts.Append(' ');
            }

            parts.Append(Describe(member.Value));
        }

        return parts.ToString();
    }

    private static string Shorten(string text)
    {
        var line = text.ReplaceLineEndings(" ");
        return line.Length <= MaxLength ? line : line[..(MaxLength - 3)] + "...";
    }
}
