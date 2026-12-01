using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Internal.Values;

/// <summary>
/// Parses the exact raw text of a value into its typed value: the single-value types (spec 8.1 to 8.6) here, the
/// composite types (9.3 to 9.8) in <c>TokenValueParsers.Composites.cs</c>. Comments and trailing commas are accepted
/// (D-03); numbers go through <see cref="JsonNumber"/> (D-08). Parsers never throw: a problem is a
/// <see cref="ValueParseError"/>, and on failure <c>value</c> is <c>default</c>. A successful parse may still carry a
/// warning (<see cref="ValueParseError.LegacyStringForm"/>, <see cref="ValueParseError.InvalidHex"/>,
/// <see cref="ValueParseError.UnknownMember"/>).
/// </summary>
/// <remarks>
/// References are not followed here. A whole-value alias or a <c>$ref</c> object (one member, a string <c>$ref</c>;
/// matrix A07) gives <see cref="ValueParseError.UnresolvedReference"/>, so the resolver substitutes it first, unless
/// something else is wrong, which ranks above it; a curly-brace string at an inner position of a single-value type
/// gives <see cref="ValueParseError.ReferenceNotAllowed"/> (matrix A18).
/// Members other than a single-value type's own are ignored; they stay in the raw text. The composite parsers also
/// list each reference they find as a <see cref="ValueReference"/>, and warn about members their type does not define.
/// </remarks>
internal static partial class TokenValueParsers
{
    // MaxDepth stays the reader default (64), which must match the depth limit the document loader reads with: a
    // value nested deeper than this parser allows, inside a file the loader accepted, would come back MalformedJson.
    private static readonly JsonReaderOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // Spec 8.4's table, in the spec's order. The strings double as TokenFontWeight.Keyword, so no parse allocates one.
    private static readonly (string Name, double Value)[] FontWeightNames =
    [
        ("thin", 100), ("hairline", 100),
        ("extra-light", 200), ("ultra-light", 200),
        ("light", 300),
        ("normal", 400), ("regular", 400), ("book", 400),
        ("medium", 500),
        ("semi-bold", 600), ("demi-bold", 600),
        ("bold", 700),
        ("extra-bold", 800), ("ultra-bold", 800),
        ("black", 900), ("heavy", 900),
        ("extra-black", 950), ("ultra-black", 950),
    ];

    // Whether a string is one of spec 8.4's fontWeight names, compared case-sensitively.
    internal static bool IsFontWeightName(string name)
    {
        foreach (var (known, _) in FontWeightNames)
        {
            if (string.Equals(known, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Parses a <c>dimension</c> (spec 8.2), or its legacy string form (<c>"16px"</c>) with a warning.</summary>
    public static bool TryParseDimension(RawTokenValue raw, out TokenDimension value, out ValueParseError error)
    {
        try
        {
            return ParseDimension(raw.Utf8.Span, out value, out error);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }
    }

    private static bool ParseDimension(ReadOnlySpan<byte> utf8, out TokenDimension value, out ValueParseError error)
    {
        value = default;
        if (!TryStart(utf8, out var reader, out error) || !TryReadMeasure(ref reader, isDuration: false, out var amount, out var unit, out error))
        {
            return false;
        }

        value = new TokenDimension(amount, unit == 0 ? TokenDimensionUnit.Px : TokenDimensionUnit.Rem);
        return true;
    }

    /// <summary>Parses a <c>duration</c> (spec 8.5), or its legacy string form (<c>"200ms"</c>) with a warning.</summary>
    public static bool TryParseDuration(RawTokenValue raw, out TokenDuration value, out ValueParseError error)
    {
        try
        {
            return ParseDuration(raw.Utf8.Span, out value, out error);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }
    }

    private static bool ParseDuration(ReadOnlySpan<byte> utf8, out TokenDuration value, out ValueParseError error)
    {
        value = default;
        if (!TryStart(utf8, out var reader, out error) || !TryReadMeasure(ref reader, isDuration: true, out var amount, out var unit, out error))
        {
            return false;
        }

        value = new TokenDuration(amount, unit == 0 ? TokenDurationUnit.Milliseconds : TokenDurationUnit.Seconds);
        return true;
    }

    /// <summary>
    /// Parses a <c>color</c> (spec 8.1, Color Module 4), or a legacy CSS hex string (<c>"#ff0000"</c>) with a warning.
    /// A bad <c>hex</c> fallback does not stop the color: it parses with <see cref="TokenColor.Hex"/> null and the
    /// <see cref="ValueParseError.InvalidHex"/> warning.
    /// </summary>
    public static bool TryParseColor(RawTokenValue raw, out TokenColor value, out ValueParseError error)
    {
        try
        {
            return ParseColor(raw.Utf8.Span, out value, out error);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }
    }

    private static bool ParseColor(ReadOnlySpan<byte> utf8, out TokenColor value, out ValueParseError error)
    {
        value = default;
        if (!TryStart(utf8, out var reader, out error))
        {
            return false;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            return TryReadLegacyColor(ref reader, out value, out error);
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return Fail(ValueParseError.WrongJsonKind, out error);
        }

        var probe = reader;
        if (IsRefObject(ref probe))
        {
            return Fail(ValueParseError.UnresolvedReference, out error);
        }

        var space = TokenColorSpace.Srgb;
        var spaceError = ValueParseError.MissingProperty;
        double? c0 = null, c1 = null, c2 = null;
        var componentCount = 0;
        var componentsError = ValueParseError.MissingProperty;
        var alpha = 1d;
        var alphaError = ValueParseError.None;
        string? hex = null;
        var hexError = ValueParseError.None;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("colorSpace"u8))
            {
                reader.Read();
                spaceError = ReadColorSpace(ref reader, out space);
            }
            else if (reader.ValueTextEquals("components"u8))
            {
                reader.Read();
                componentsError = ReadComponents(ref reader, out c0, out c1, out c2, out componentCount);
            }
            else if (reader.ValueTextEquals("alpha"u8))
            {
                reader.Read();
                alphaError = ReadNumber(ref reader, out alpha);
                if (alphaError == ValueParseError.None && !TokenColor.IsAlphaInRange(alpha))
                {
                    alphaError = ValueParseError.OutOfRange;
                }
            }
            else if (reader.ValueTextEquals("hex"u8))
            {
                reader.Read();
                hexError = ReadHex(ref reader, out hex);
            }
            else
            {
                reader.Read();
                reader.Skip();
            }
        }

        // The component count and ranges depend on the space, so an unknown space (cmyk has four) skips them. They are
        // checked beside a $ref component, which a substitution cannot make right, but not when the components value is
        // itself a $ref (componentCount -1). The hex fallback is never used by AmberIndex, so a bad one is only a
        // warning on an otherwise good color.
        error = Worse(Worse(spaceError, componentsError), alphaError);
        if (spaceError == ValueParseError.None && componentCount >= 0 && componentsError is (ValueParseError.None or ValueParseError.UnresolvedReference))
        {
            error = Worse(error, componentCount != 3 ? ValueParseError.WrongArrayLength : ComponentRangeError(space, c0, c1, c2));
        }

        if (hexError == ValueParseError.UnresolvedReference)
        {
            error = Worse(error, hexError);
        }

        if (error != ValueParseError.None)
        {
            return false;
        }

        value = new TokenColor(space, c0, c1, c2, alpha, hexError == ValueParseError.None ? hex : null);
        error = hexError;
        return true;
    }

    /// <summary>Parses a <c>fontWeight</c> (spec 8.4): a number in [1, 1000] or a name from the spec's table, case-sensitive.</summary>
    public static bool TryParseFontWeight(RawTokenValue raw, out TokenFontWeight value, out ValueParseError error)
    {
        try
        {
            return ParseFontWeight(raw.Utf8.Span, out value, out error);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }
    }

    private static bool ParseFontWeight(ReadOnlySpan<byte> utf8, out TokenFontWeight value, out ValueParseError error)
    {
        value = default;
        if (!TryStart(utf8, out var reader, out error))
        {
            return false;
        }

        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                if (!JsonNumber.TryParseDouble(reader.ValueSpan, out var number))
                {
                    return Fail(ValueParseError.NumberOutOfRange, out error);
                }

                if (!TokenFontWeight.IsInRange(number))
                {
                    return Fail(ValueParseError.OutOfRange, out error);
                }

                value = new TokenFontWeight(number);
                return true;
            case JsonTokenType.String:
                foreach (var (name, weight) in FontWeightNames)
                {
                    if (reader.ValueTextEquals(name))
                    {
                        value = new TokenFontWeight(weight, name);
                        return true;
                    }
                }

                return Fail(IsAlias(ref reader) ? ValueParseError.UnresolvedReference : ValueParseError.InvalidKeyword, out error);
            case JsonTokenType.StartObject:
                return Fail(IsRefObject(ref reader) ? ValueParseError.UnresolvedReference : ValueParseError.WrongJsonKind, out error);
            default:
                return Fail(ValueParseError.WrongJsonKind, out error);
        }
    }

    /// <summary>Parses a <c>fontFamily</c> (spec 8.3): one name, or a non-empty array of names.</summary>
    public static bool TryParseFontFamily(RawTokenValue raw, out TokenFontFamily value, out ValueParseError error)
    {
        try
        {
            return ParseFontFamily(raw.Utf8.Span, out value, out error);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }
    }

    private static bool ParseFontFamily(ReadOnlySpan<byte> utf8, out TokenFontFamily value, out ValueParseError error)
    {
        value = default;
        if (!TryStart(utf8, out var reader, out error))
        {
            return false;
        }

        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                if (IsAlias(ref reader))
                {
                    return Fail(ValueParseError.UnresolvedReference, out error);
                }

                value = new TokenFontFamily(reader.GetString()!);
                return true;
            case JsonTokenType.StartObject:
                return Fail(IsRefObject(ref reader) ? ValueParseError.UnresolvedReference : ValueParseError.WrongJsonKind, out error);
            case JsonTokenType.StartArray:
                break;
            default:
                return Fail(ValueParseError.WrongJsonKind, out error);
        }

        var names = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.String when IsAlias(ref reader):
                    error = Worse(error, ValueParseError.ReferenceNotAllowed);
                    break;
                case JsonTokenType.String:
                    names.Add(reader.GetString()!);
                    break;
                default:
                    error = Worse(error, NotExpectedKind(ref reader));
                    break;
            }
        }

        if (error == ValueParseError.None && names.Count == 0)
        {
            error = ValueParseError.WrongArrayLength;
        }

        if (error != ValueParseError.None)
        {
            return false;
        }

        value = new TokenFontFamily(names.ToArray());
        return true;
    }

    /// <summary>Parses a <c>cubicBezier</c> (spec 8.6): four numbers, the x coordinates (first and third) in [0, 1].</summary>
    public static bool TryParseCubicBezier(RawTokenValue raw, out TokenCubicBezier value, out ValueParseError error)
    {
        try
        {
            return ParseCubicBezier(raw.Utf8.Span, out value, out error);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }
    }

    private static bool ParseCubicBezier(ReadOnlySpan<byte> utf8, out TokenCubicBezier value, out ValueParseError error)
    {
        value = default;
        if (!TryStart(utf8, out var reader, out error))
        {
            return false;
        }

        switch (reader.TokenType)
        {
            case JsonTokenType.StartArray:
                break;
            case JsonTokenType.String:
                return Fail(IsAlias(ref reader) ? ValueParseError.UnresolvedReference : ValueParseError.WrongJsonKind, out error);
            case JsonTokenType.StartObject:
                return Fail(IsRefObject(ref reader) ? ValueParseError.UnresolvedReference : ValueParseError.WrongJsonKind, out error);
            default:
                return Fail(ValueParseError.WrongJsonKind, out error);
        }

        Span<double> points = stackalloc double[4];
        var count = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (count == 4)
            {
                // A fifth element: the length is wrong whatever follows, and the value was checked well-formed.
                count++;
                break;
            }

            error = Worse(error, ReadNumber(ref reader, out points[count]));
            count++;
        }

        // A $ref element is substituted by one number, so the length and the x ranges are checked beside it (its
        // placeholder 0 is in range).
        if (IsOpen(error) && count != 4)
        {
            error = ValueParseError.WrongArrayLength;
        }

        if (IsOpen(error) && !(TokenCubicBezier.IsXInRange(points[0]) && TokenCubicBezier.IsXInRange(points[2])))
        {
            error = ValueParseError.OutOfRange;
        }

        if (error != ValueParseError.None)
        {
            return false;
        }

        value = new TokenCubicBezier(points[0], points[1], points[2], points[3]);
        return true;
    }

    // Checks the whole value first, so every later read is of well-formed JSON whose strings all decode, and a problem
    // gives one answer however far into the value it lies. Leaves the reader on the value's first token.
    private static bool TryStart(ReadOnlySpan<byte> utf8, out Utf8JsonReader reader, out ValueParseError error)
    {
        reader = new Utf8JsonReader(utf8, Lenient);
        error = utf8.IsEmpty ? ValueParseError.MalformedJson : CheckValue(utf8);
        if (error != ValueParseError.None)
        {
            return false;
        }

        reader.Read();
        return true;
    }

    // MalformedJson unless the bytes are exactly one JSON value; then InvalidString if any string or member name
    // cannot be decoded (an escaped lone surrogate, or bytes that are not UTF-8), which Utf8JsonReader only finds
    // when a string is read and reports by throwing InvalidOperationException.
    private static ValueParseError CheckValue(ReadOnlySpan<byte> utf8)
    {
        var result = ValueParseError.None;
        try
        {
            var check = new Utf8JsonReader(utf8, Lenient);
            if (!check.Read())
            {
                return ValueParseError.MalformedJson;
            }

            do
            {
                if (check.TokenType is JsonTokenType.String or JsonTokenType.PropertyName && !CanDecode(ref check))
                {
                    result = ValueParseError.InvalidString;
                }
            }
            while (check.Read());
        }
        catch (JsonException)
        {
            return ValueParseError.MalformedJson;
        }

        return result;
    }

    private static bool CanDecode(ref Utf8JsonReader reader)
    {
        if (reader.ValueIsEscaped && !reader.HasValueSequence && JsonStrings.HasUnpairedSurrogate(reader.ValueSpan))
        {
            return false;
        }

        // A decoded string never has more UTF-16 code units than its source has bytes.
        var length = reader.HasValueSequence ? checked((int)reader.ValueSequence.Length) : reader.ValueSpan.Length;
        char[]? rented = null;
        var buffer = length <= 256 ? stackalloc char[256] : (rented = ArrayPool<char>.Shared.Rent(length));
        try
        {
            reader.CopyString(buffer);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    // A dimension or duration: {"value": <number>, "unit": <string>} or the legacy "<number><unit>" string.
    // unit is 0 for px or ms and 1 for rem or s.
    private static bool TryReadMeasure(ref Utf8JsonReader reader, bool isDuration, out double amount, out int unit, out ValueParseError error)
    {
        amount = 0;
        unit = 0;
        if (reader.TokenType == JsonTokenType.String)
        {
            return TryReadLegacyMeasure(ref reader, isDuration, out amount, out unit, out error);
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return Fail(ValueParseError.WrongJsonKind, out error);
        }

        var amountError = ValueParseError.MissingProperty;
        var unitError = ValueParseError.MissingProperty;
        var probe = reader;
        if (IsRefObject(ref probe))
        {
            return Fail(ValueParseError.UnresolvedReference, out error);
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("value"u8))
            {
                reader.Read();
                amountError = ReadNumber(ref reader, out amount);
            }
            else if (reader.ValueTextEquals("unit"u8))
            {
                reader.Read();
                unitError = ReadUnit(ref reader, isDuration, out unit);
            }
            else
            {
                reader.Read();
                reader.Skip();
            }
        }

        error = Worse(amountError, unitError);
        return error == ValueParseError.None;
    }

    private static ValueParseError ReadUnit(ref Utf8JsonReader reader, bool isDuration, out int unit)
    {
        unit = 0;
        if (reader.TokenType != JsonTokenType.String)
        {
            return NotExpectedKind(ref reader);
        }

        if (reader.ValueTextEquals(isDuration ? "ms"u8 : "px"u8))
        {
            return ValueParseError.None;
        }

        if (reader.ValueTextEquals(isDuration ? "s"u8 : "rem"u8))
        {
            unit = 1;
            return ValueParseError.None;
        }

        return IsAlias(ref reader) ? ValueParseError.ReferenceNotAllowed : ValueParseError.UnknownUnit;
    }

    // Pre-2025.10 drafts wrote these types as one string: a number immediately followed by the unit.
    private static bool TryReadLegacyMeasure(ref Utf8JsonReader reader, bool isDuration, out double amount, out int unit, out ValueParseError error)
    {
        amount = 0;
        unit = 0;
        var text = reader.GetString()!;
        if (IsAlias(text))
        {
            return Fail(ValueParseError.UnresolvedReference, out error);
        }

        // "ms" is tried before "s" so that "200ms" is not read as "200m" seconds.
        var (first, second) = isDuration ? ("ms", "s") : ("px", "rem");
        string suffix;
        if (text.EndsWith(first, StringComparison.Ordinal))
        {
            suffix = first;
        }
        else if (text.EndsWith(second, StringComparison.Ordinal))
        {
            suffix = second;
            unit = 1;
        }
        else
        {
            return Fail(ValueParseError.WrongJsonKind, out error);
        }

        var lexeme = Encoding.UTF8.GetBytes(text.Substring(0, text.Length - suffix.Length));
        if (!IsNumberLexeme(lexeme))
        {
            return Fail(ValueParseError.WrongJsonKind, out error);
        }

        if (!JsonNumber.TryParseDouble(lexeme, out amount))
        {
            return Fail(ValueParseError.NumberOutOfRange, out error);
        }

        error = ValueParseError.LegacyStringForm;
        return true;
    }

    // Pre-2025.10 drafts wrote colors as a CSS hex string; #rgb, #rgba, #rrggbb and #rrggbbaa are read as srgb.
    private static bool TryReadLegacyColor(ref Utf8JsonReader reader, out TokenColor value, out ValueParseError error)
    {
        value = default;
        var text = reader.GetString()!;
        if (IsAlias(text))
        {
            return Fail(ValueParseError.UnresolvedReference, out error);
        }

        var digits = text.Length - 1;
        if (text.Length == 0 || text[0] != '#' || digits is not (3 or 4 or 6 or 8))
        {
            return Fail(ValueParseError.WrongJsonKind, out error);
        }

        var perChannel = digits <= 4 ? 1 : 2;
        Span<double> channels = stackalloc double[4];
        channels[3] = 1;
        for (var channel = 0; channel < digits / perChannel; channel++)
        {
            var high = TokenColor.HexDigit(text[1 + (channel * perChannel)]);
            var low = perChannel == 1 ? high : TokenColor.HexDigit(text[2 + (channel * perChannel)]);
            if (high < 0 || low < 0)
            {
                return Fail(ValueParseError.WrongJsonKind, out error);
            }

            channels[channel] = ((high * 16) + low) / 255d;
        }

        value = new TokenColor(TokenColorSpace.Srgb, channels[0], channels[1], channels[2], channels[3]);
        error = ValueParseError.LegacyStringForm;
        return true;
    }

    private static ValueParseError ReadColorSpace(ref Utf8JsonReader reader, out TokenColorSpace space)
    {
        space = TokenColorSpace.Srgb;
        if (reader.TokenType != JsonTokenType.String)
        {
            return NotExpectedKind(ref reader);
        }

        for (var candidate = TokenColorSpace.Srgb; candidate <= TokenColorSpace.XyzD50; candidate++)
        {
            if (reader.ValueTextEquals(TokenColor.SpaceName(candidate)))
            {
                space = candidate;
                return ValueParseError.None;
            }
        }

        return IsAlias(ref reader) ? ValueParseError.ReferenceNotAllowed : ValueParseError.UnknownColorSpace;
    }

    // count is -1 when components is not an array, so its length is unknown.
    private static ValueParseError ReadComponents(ref Utf8JsonReader reader, out double? c0, out double? c1, out double? c2, out int count)
    {
        c0 = c1 = c2 = null;
        count = -1;
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return NotExpectedKind(ref reader);
        }

        count = 0;
        var error = ValueParseError.None;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            error = Worse(error, ReadComponent(ref reader, out var component));
            switch (count++)
            {
                case 0:
                    c0 = component;
                    break;
                case 1:
                    c1 = component;
                    break;
                case 2:
                    c2 = component;
                    break;
            }
        }

        return error;
    }

    private static ValueParseError ReadComponent(ref Utf8JsonReader reader, out double? component)
    {
        component = null;
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.ValueTextEquals("none"u8) ? ValueParseError.None
                : IsAlias(ref reader) ? ValueParseError.ReferenceNotAllowed
                : ValueParseError.InvalidKeyword;
        }

        var error = ReadNumber(ref reader, out var number);
        if (error == ValueParseError.None)
        {
            component = number;
        }

        return error;
    }

    private static ValueParseError ComponentRangeError(TokenColorSpace space, double? c0, double? c1, double? c2) =>
        (c0 is { } v0 && !TokenColor.IsComponentInRange(space, 0, v0))
        || (c1 is { } v1 && !TokenColor.IsComponentInRange(space, 1, v1))
        || (c2 is { } v2 && !TokenColor.IsComponentInRange(space, 2, v2))
            ? ValueParseError.OutOfRange
            : ValueParseError.None;

    // Any hex that is not "#" and six hex digits, whatever its JSON kind, is InvalidHex; a $ref object still goes to
    // the resolver.
    private static ValueParseError ReadHex(ref Utf8JsonReader reader, out string? hex)
    {
        hex = null;
        if (reader.TokenType != JsonTokenType.String)
        {
            return NotExpectedKind(ref reader) == ValueParseError.UnresolvedReference ? ValueParseError.UnresolvedReference : ValueParseError.InvalidHex;
        }

        var text = reader.GetString()!;
        if (!TokenColor.IsHex6(text))
        {
            return ValueParseError.InvalidHex;
        }

        hex = text;
        return ValueParseError.None;
    }

    // A number at a position that allows only a number. Leaves the reader on the value's last token.
    private static ValueParseError ReadNumber(ref Utf8JsonReader reader, out double number)
    {
        number = 0;
        if (reader.TokenType == JsonTokenType.Number)
        {
            return JsonNumber.TryParseDouble(reader.ValueSpan, out number) ? ValueParseError.None : ValueParseError.NumberOutOfRange;
        }

        return reader.TokenType == JsonTokenType.String && IsAlias(ref reader) ? ValueParseError.ReferenceNotAllowed : NotExpectedKind(ref reader);
    }

    // The inner value at the reader has the wrong JSON kind, unless it is a $ref object (spec 7.3), which the resolver
    // substitutes. Leaves the reader on the value's last token.
    private static ValueParseError NotExpectedKind(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            return IsRefObject(ref reader) ? ValueParseError.UnresolvedReference : ValueParseError.WrongJsonKind;
        }

        reader.Skip();
        return ValueParseError.WrongJsonKind;
    }

    // Reads to the end of the object at the reader and returns whether it is a reference (spec 7.3): its one member is
    // "$ref" with a string value (object model section 3, ReferenceSite; matrix A07). With siblings, or a value that is
    // not a string, "$ref" is ordinary content.
    private static bool IsRefObject(ref Utf8JsonReader reader)
    {
        var members = 0;
        var isRef = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var named = reader.ValueTextEquals("$ref"u8);
            reader.Read();
            isRef = named && reader.TokenType == JsonTokenType.String;
            members++;
            reader.Skip();
        }

        return members == 1 && isRef;
    }

    private static bool IsAlias(ref Utf8JsonReader reader) => IsAlias(reader.GetString()!);

    // RFC 8259 section 6: -? (0 | [1-9][0-9]*) (. [0-9]+)? ([eE] [+-]? [0-9]+)?
    private static bool IsNumberLexeme(ReadOnlySpan<byte> text)
    {
        var i = 0;
        if (i < text.Length && text[i] == (byte)'-')
        {
            i++;
        }

        if (i < text.Length && text[i] == (byte)'0')
        {
            i++;
        }
        else if (!SkipDigits(text, ref i))
        {
            return false;
        }

        if (i < text.Length && text[i] == (byte)'.')
        {
            i++;
            if (!SkipDigits(text, ref i))
            {
                return false;
            }
        }

        if (i < text.Length && text[i] is (byte)'e' or (byte)'E')
        {
            i++;
            if (i < text.Length && text[i] is (byte)'+' or (byte)'-')
            {
                i++;
            }

            if (!SkipDigits(text, ref i))
            {
                return false;
            }
        }

        return i == text.Length;
    }

    // Skips one or more ASCII digits; false when there is none.
    private static bool SkipDigits(ReadOnlySpan<byte> text, ref int i)
    {
        var start = i;
        while (i < text.Length && text[i] is >= (byte)'0' and <= (byte)'9')
        {
            i++;
        }

        return i > start;
    }

    // Object model section 3: a string is alias text when it starts with '{', ends with '}' and is longer than 2.
    private static bool IsAlias(string text) => text.Length > 2 && text[0] == '{' && text[text.Length - 1] == '}';

    private static bool IsViolation(ValueParseError error) => error is ValueParseError.UnknownUnit or ValueParseError.UnknownColorSpace;

    // Keeps the first failure, except that UnresolvedReference yields to any other failure (a substitution cannot repair
    // another member) and an error-class failure replaces a Violation-class one.
    private static ValueParseError Worse(ValueParseError current, ValueParseError next)
    {
        if (next == ValueParseError.None || next == ValueParseError.UnresolvedReference)
        {
            return current == ValueParseError.None ? next : current;
        }

        return current is ValueParseError.None or ValueParseError.UnresolvedReference || (IsViolation(current) && !IsViolation(next)) ? next : current;
    }

    // No failure yet except references to substitute, so checks that a substitution cannot change still apply.
    private static bool IsOpen(ValueParseError error) => error is ValueParseError.None or ValueParseError.UnresolvedReference;

    private static bool Fail(ValueParseError reason, out ValueParseError error)
    {
        error = reason;
        return false;
    }
}
