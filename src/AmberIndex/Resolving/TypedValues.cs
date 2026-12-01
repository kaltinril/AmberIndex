using AmberIndex.Internal.Values;

namespace AmberIndex.Resolving;

/// <summary>
/// The official types Phase 10 resolves to typed values, their parsers, and what a parse failure is reported as
/// (plan/done/phase-10-more-value-types.md, Decisions, the <c>ValueParseError</c> mapping; project_decisions.md, Phase 10 typed
/// values). The full check replaced Phase 02's cheap checks, so each problem is reported once. Messages never quote the value (<see cref="TokenError.Message"/>).
/// </summary>
internal static class TypedValues
{
    /// <summary>Returns the value kind a type resolves to, or null when the type is kept raw or has its own path (number).</summary>
    public static TokenValueKind? KindOf(string? type) => type switch
    {
        "dimension" => TokenValueKind.Dimension,
        "duration" => TokenValueKind.Duration,
        "fontWeight" => TokenValueKind.FontWeight,
        "fontFamily" => TokenValueKind.FontFamily,
        "color" => TokenValueKind.Color,
        "cubicBezier" => TokenValueKind.CubicBezier,
        "strokeStyle" => TokenValueKind.StrokeStyle,
        "border" => TokenValueKind.Border,
        "transition" => TokenValueKind.Transition,
        "shadow" => TokenValueKind.Shadow,
        "gradient" => TokenValueKind.Gradient,
        "typography" => TokenValueKind.Typography,
        _ => null,
    };

    /// <summary>Parses a value of a type <see cref="KindOf"/> resolves; the boxed typed value, or null on failure.</summary>
    public static bool TryParse(TokenValueKind kind, RawTokenValue raw, out object? value, out ValueParseError error)
    {
        value = null;
        switch (kind)
        {
            case TokenValueKind.Dimension:
                if (TokenValueParsers.TryParseDimension(raw, out var dimension, out error))
                {
                    value = dimension;
                    return true;
                }

                return false;
            case TokenValueKind.Duration:
                if (TokenValueParsers.TryParseDuration(raw, out var duration, out error))
                {
                    value = duration;
                    return true;
                }

                return false;
            case TokenValueKind.FontWeight:
                if (TokenValueParsers.TryParseFontWeight(raw, out var fontWeight, out error))
                {
                    value = fontWeight;
                    return true;
                }

                return false;
            case TokenValueKind.FontFamily:
                if (TokenValueParsers.TryParseFontFamily(raw, out var fontFamily, out error))
                {
                    value = fontFamily;
                    return true;
                }

                return false;
            case TokenValueKind.Color:
                if (TokenValueParsers.TryParseColor(raw, out var color, out error))
                {
                    value = color;
                    return true;
                }

                return false;
            case TokenValueKind.CubicBezier:
                if (TokenValueParsers.TryParseCubicBezier(raw, out var cubicBezier, out error))
                {
                    value = cubicBezier;
                    return true;
                }

                return false;
            case TokenValueKind.StrokeStyle:
                if (TokenValueParsers.TryParseStrokeStyle(raw, out var strokeStyle, out error, out _))
                {
                    value = strokeStyle;
                    return true;
                }

                return false;
            case TokenValueKind.Border:
                if (TokenValueParsers.TryParseBorder(raw, out var border, out error, out _))
                {
                    value = border;
                    return true;
                }

                return false;
            case TokenValueKind.Transition:
                if (TokenValueParsers.TryParseTransition(raw, out var transition, out error, out _))
                {
                    value = transition;
                    return true;
                }

                return false;
            case TokenValueKind.Shadow:
                if (TokenValueParsers.TryParseShadow(raw, out var shadow, out error, out _))
                {
                    value = shadow;
                    return true;
                }

                return false;
            case TokenValueKind.Gradient:
                if (TokenValueParsers.TryParseGradient(raw, out var gradient, out error, out _))
                {
                    value = gradient;
                    return true;
                }

                return false;
            case TokenValueKind.Typography:
                if (TokenValueParsers.TryParseTypography(raw, out var typography, out error, out _))
                {
                    value = typography;
                    return true;
                }

                return false;
            default:
                error = ValueParseError.MalformedJson;
                return false;
        }
    }

    /// <summary>Gets whether a failure leaves the token its raw value with a Violation (a later spec may allow it).</summary>
    public static bool KeepsRaw(ValueParseError error) => error is ValueParseError.UnknownUnit or ValueParseError.UnknownColorSpace;

    /// <summary>Returns the kind a failure is reported as.</summary>
    public static TokenErrorKind ErrorKind(ValueParseError error) => error switch
    {
        ValueParseError.NumberOutOfRange => TokenErrorKind.NumberOutOfRange,
        ValueParseError.UnknownUnit => TokenErrorKind.UnknownUnit,
        ValueParseError.UnknownColorSpace => TokenErrorKind.UnknownColorSpace,
        ValueParseError.InvalidHex => TokenErrorKind.InvalidColorHex,
        ValueParseError.LegacyStringForm => TokenErrorKind.LegacyValueForm,
        ValueParseError.UnknownMember => TokenErrorKind.InvalidMember,
        _ => TokenErrorKind.TypeMismatch,
    };

    /// <summary>Returns the message for a failure of a value of <paramref name="type"/>.</summary>
    public static string Message(string type, ValueParseError error, RawValueKind kind)
    {
        var (shape, section, units) = type switch
        {
            "color" => ("an object with a colorSpace and three components, each a number in its space's range or \"none\", and an optional alpha from 0 to 1 (Color Module 4)", "8.1", string.Empty),
            "cubicBezier" => ("an array of four numbers, the first and third from 0 to 1", "8.6", string.Empty),
            "strokeStyle" => ("one of the keywords spec 9.3 lists (compared case-sensitively), or an object with a non-empty dashArray of dimensions and a lineCap", "9.3", string.Empty),
            "border" => ("an object with a color, a width dimension and a style", "9.4", string.Empty),
            "transition" => ("an object with a duration, a delay and a timingFunction", "9.5", string.Empty),
            "shadow" => ("a shadow object (color, offsetX, offsetY, blur, spread and an optional boolean inset), or a non-empty array of them", "9.6", string.Empty),
            "gradient" => ("a non-empty array of stops, each with a color and a number position", "9.7", string.Empty),
            "typography" => ("an object with a fontFamily, fontSize, fontWeight, letterSpacing and a number lineHeight", "9.8", string.Empty),
            "dimension" => ("an object with a number value and a unit, px or rem", "8.2", "px or rem"),
            "duration" => ("an object with a number value and a unit, ms or s", "8.5", "ms or s"),
            "fontFamily" => ("a string or a non-empty array of strings", "8.3", string.Empty),
            "fontWeight" => ("a number from 1 to 1000 or one of the names its table lists (compared case-sensitively)", "8.4", string.Empty),
            _ => ("a value of its type", "8", string.Empty),
        };

        return error switch
        {
            ValueParseError.NumberOutOfRange => $"This {type} value holds a number with no finite double value; its text is kept as written (spec {section}).",
            ValueParseError.UnknownColorSpace => $"A {type} value's colorSpace must be one the Color Module lists (spec {section}, Color Module 4.2, compared case-sensitively); this one is another, so the token is kept as written.",
            ValueParseError.InvalidHex => $"A {type} value's hex fallback must be # and six hex digits (Color Module 4.1); this one is not, so it is not used and the color is read from its components.",
            ValueParseError.LegacyStringForm when kind == RawValueKind.String => $"A {type} value is written as a string, the form used before the 2025.10 format (spec 6.8); it is read, but the format now writes it as an object (spec {section}).",
            ValueParseError.LegacyStringForm => $"A {type} value holds a sub-value written as a string, the form used before the 2025.10 format (spec 6.8); it is read, but the format now writes it as an object.",
            ValueParseError.UnknownMember => $"A {type} value has a member its type does not define (spec {section}, 9.2); it is kept as written, and the value is read without it.",
            ValueParseError.UnknownUnit => $"A {type} value's unit must be {units} (spec {section}, compared case-sensitively); this one is another unit, so the token is kept as written.",
            ValueParseError.WrongJsonKind when !Takes(type, kind) => $"A {type} value must be {shape} (spec {section}); this one is {KindName(kind)}, which this type does not take, so the token has no value.",
            _ => $"A {type} value must be {shape} (spec {section}); this one {Reason(error)}, so the token has no value.",
        };
    }

    // The JSON kinds a type's value may be at the top (spec 8.1 to 8.6); a string for a color, dimension or duration that
    // the pre-2025.10 form does not read is reported by ValueShape instead.
    private static bool Takes(string type, RawValueKind kind) => type switch
    {
        "fontWeight" => kind is RawValueKind.Number or RawValueKind.String,
        "fontFamily" => kind is RawValueKind.String or RawValueKind.Array,
        "cubicBezier" or "gradient" => kind == RawValueKind.Array,
        "strokeStyle" => kind is RawValueKind.String or RawValueKind.Object,
        "shadow" => kind is RawValueKind.Object or RawValueKind.Array,
        _ => kind == RawValueKind.Object,
    };

    private static string KindName(RawValueKind kind) => kind switch
    {
        RawValueKind.Object => "a JSON object",
        RawValueKind.Array => "a JSON array",
        RawValueKind.String => "a JSON string",
        RawValueKind.Number => "a JSON number",
        RawValueKind.True or RawValueKind.False => "a JSON boolean",
        _ => "JSON null",
    };

    private static string Reason(ValueParseError error) => error switch
    {
        ValueParseError.WrongJsonKind => "has a member or element of the wrong JSON kind",
        ValueParseError.MissingProperty => "lacks a required member",
        ValueParseError.InvalidKeyword => "holds a string that is not one of the allowed names (compared case-sensitively)",
        ValueParseError.OutOfRange => "holds a number outside the allowed range",
        ValueParseError.WrongArrayLength => "is an array of the wrong length",
        ValueParseError.ReferenceNotAllowed => "holds an alias in braces inside it, where only a {\"$ref\"} object may stand for a value (spec 7.3)",
        ValueParseError.InvalidString => "holds a string that cannot be decoded",
        _ => "cannot be read",
    };
}
