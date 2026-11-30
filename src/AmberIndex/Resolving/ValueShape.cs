using System;
using System.Text.Json;
using AmberIndex.Internal.Values;

namespace AmberIndex.Resolving;

/// <summary>
/// The checks on official types kept raw that are cheap before Phase 10 resolves them (T02.7.3; owner question 26;
/// project_decisions.md, Diagnostics and Strict): the JSON kind each type requires, the members a measure needs, and the
/// enumerated keywords, compared case-sensitively. A type Phase 10 resolves has its full check instead
/// (<see cref="TypedValues"/>) and is not listed here. A <c>{"$ref"}</c> object stands for a value anywhere (spec 7.3), so one in a measure's member is accepted;
/// any other object there is reported.
/// </summary>
internal static class ValueShape
{
    private static readonly JsonReaderOptions Reading = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Returns why a value does not have its official type's shape, or null when it does or the type has no check.</summary>
    /// <remarks>Messages never quote the value (<see cref="TokenError.Message"/>).</remarks>
    public static string? Check(string type, ReadOnlySpan<byte> utf8, RawValueKind kind) => type switch
    {
        "color" => kind switch
        {
            RawValueKind.Object => null,
            RawValueKind.String => OlderStringForm(type),
            _ => Kind(type, "an object", "8.1"),
        },
        "fontFamily" => kind is RawValueKind.String or RawValueKind.Array ? null : Kind(type, "a string or an array of strings", "8.3"),
        "fontWeight" => kind switch
        {
            RawValueKind.Number => null,
            RawValueKind.String => TryReadString(utf8, out var name) && !TokenValueParsers.IsFontWeightName(name)
                ? "This fontWeight is a string that is not one of the names spec 8.4 lists (compared case-sensitively); it is kept as written."
                : null,
            _ => Kind(type, "a number or one of the names spec 8.4 lists", "8.4"),
        },
        "duration" => Measure(utf8, kind, type, "ms or s", "8.5"),
        "cubicBezier" => kind == RawValueKind.Array ? null : Kind(type, "an array", "8.6"),
        "strokeStyle" => kind switch
        {
            RawValueKind.Object => null,
            RawValueKind.String => TryReadString(utf8, out var keyword) && !TokenValueParsers.IsStrokeStyleKeyword(keyword)
                ? "This strokeStyle is a string that is not one of the keywords spec 9.3 lists (compared case-sensitively); it is kept as written."
                : null,
            _ => Kind(type, "one of the keywords spec 9.3 lists or an object", "9.3"),
        },
        "border" => kind == RawValueKind.Object ? null : Kind(type, "an object", "9.4"),
        "transition" => kind == RawValueKind.Object ? null : Kind(type, "an object", "9.5"),
        "shadow" => kind is RawValueKind.Object or RawValueKind.Array ? null : Kind(type, "an object or an array", "9.6"),
        "gradient" => kind == RawValueKind.Array ? null : Kind(type, "an array", "9.7"),
        "typography" => kind == RawValueKind.Object ? null : Kind(type, "an object", "9.8"),
        _ => null,
    };

    private static string Kind(string type, string expected, string section) =>
        $"A {type} value must be {expected} (spec {section}); this one is kept as written.";

    /// <summary>
    /// Spec 6.8, matrix A27: before the 2025.10 format <c>color</c>, <c>dimension</c> and <c>duration</c> were written as
    /// strings (<c>"#ff0000"</c>, <c>"16px"</c>, <c>"200ms"</c>). Until the LegacyValueForm reading is taken up, a warning
    /// the author can act on, and the token is kept raw; the typed check reports that form with the same message.
    /// </summary>
    public static string OlderStringForm(string type) =>
        $"A {type} value must be an object (spec {Section(type)}); this one is a string, like the form used before the 2025.10 format (spec 6.8), which is not read yet, so the token is kept as written.";

    private static string Section(string type) => type switch
    {
        "color" => "8.1",
        "dimension" => "8.2",
        _ => "8.5",
    };

    // A dimension or duration: an object whose value is a number and whose unit is one of the spec's units, the last of
    // each name read (D-07).
    private static string? Measure(ReadOnlySpan<byte> utf8, RawValueKind kind, string type, string units, string section)
    {
        if (kind != RawValueKind.Object)
        {
            return kind == RawValueKind.String ? OlderStringForm(type) : Kind(type, "an object with a value and a unit", section);
        }

        JsonTokenType? value = null;
        JsonTokenType? unit = null;
        var unitKnown = false;
        var valueIsRef = false;
        var unitIsRef = false;
        var reader = new Utf8JsonReader(utf8, Reading);
        try
        {
            reader.Read();
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isValue = reader.ValueTextEquals("value"u8);
                var isUnit = reader.ValueTextEquals("unit"u8);
                reader.Read();
                if (isValue)
                {
                    value = reader.TokenType;
                    valueIsRef = IsRefObject(reader);
                }
                else if (isUnit)
                {
                    unit = reader.TokenType;
                    unitKnown = reader.TokenType == JsonTokenType.String && IsUnit(ref reader, type);
                    unitIsRef = IsRefObject(reader);
                }

                reader.Skip();
            }
        }
        catch (InvalidOperationException)
        {
            // An escaped unpaired surrogate, reported at load; nothing more is said about this value.
            return null;
        }

        if (value != JsonTokenType.Number && !valueIsRef)
        {
            return $"A {type} value must have a number value (spec {section}); this one is kept as written.";
        }

        return unit switch
        {
            null => $"A {type} value must have a unit, {units} (spec {section}); this one is kept as written.",
            _ when unitKnown || unitIsRef => null,
            _ => $"A {type} value's unit must be {units} (spec {section}, compared case-sensitively); this one is kept as written.",
        };
    }

    // A {"$ref": "..."} object, whose one member is a string $ref (matrix A07 (2)), read from a copy of the reader.
    private static bool IsRefObject(Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.StartObject
        && reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals("$ref"u8)
        && reader.Read() && reader.TokenType == JsonTokenType.String
        && reader.Read() && reader.TokenType == JsonTokenType.EndObject;

    private static bool IsUnit(ref Utf8JsonReader reader, string type) => type == "duration"
        ? reader.ValueTextEquals("ms"u8) || reader.ValueTextEquals("s"u8)
        : reader.ValueTextEquals("px"u8) || reader.ValueTextEquals("rem"u8);

    // The loader has already read the string; only an escaped unpaired surrogate fails here, and nothing is said then.
    private static bool TryReadString(ReadOnlySpan<byte> utf8, out string text)
    {
        var reader = new Utf8JsonReader(utf8, Reading);
        try
        {
            reader.Read();
            text = reader.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            text = string.Empty;
            return false;
        }
    }
}
