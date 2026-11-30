using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Internal.Values;

// The composite types (spec 9.3 to 9.8). Each value and sub-value is handed on as exactly its own bytes plus its
// offset in the top-level value, so a sub-value of a single-value type goes through that type's own parser, and every
// reference can be reported by position. Members are found first and then checked in the spec's order, so the reason
// a value fails does not depend on member order in the file (and the last of a duplicated member wins, D-07).
//
// References are reported, never followed. An alias where a token may stand (a composite sub-value, or an element of
// a shadow or gradient array, spec 9 and 9.1) and a $ref object anywhere (7.3) give UnresolvedReference with one
// ValueReference each, but only when nothing else is wrong: a substitution cannot supply a missing member or repair
// another one.
internal static partial class TokenValueParsers
{
    private static readonly IReadOnlyList<ValueReference> NoReferences = Array.Empty<ValueReference>();

    // Spec 9.3.1 and 9.3.2, in the order of TokenStrokeStyleKeyword and TokenLineCap.
    private static readonly string[] StrokeStyleKeywords = ["solid", "dashed", "dotted", "double", "groove", "ridge", "outset", "inset"];

    // Whether a string is one of spec 9.3's strokeStyle keywords, compared case-sensitively.
    internal static bool IsStrokeStyleKeyword(string name) => Array.IndexOf(StrokeStyleKeywords, name) >= 0;
    private static readonly string[] LineCaps = ["round", "butt", "square"];

    // Each composite's members, in the order its spec section lists them, which is the order they are checked in.
    private static readonly string[] StrokeStyleMembers = ["dashArray", "lineCap"];
    private static readonly string[] BorderMembers = ["color", "width", "style"];
    private static readonly string[] TransitionMembers = ["duration", "delay", "timingFunction"];
    private static readonly string[] ShadowMembers = ["color", "offsetX", "offsetY", "blur", "spread", "inset"];
    private static readonly string[] GradientStopMembers = ["color", "position"];
    private static readonly string[] TypographyMembers = ["fontFamily", "fontSize", "fontWeight", "letterSpacing", "lineHeight"];

    // Parses the sub-value that is the whole of utf8, which starts offset bytes into the top-level value.
    private delegate ValueParseError SubValueParser<T>(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out T value);

    private delegate bool SingleValueParser<T>(ReadOnlySpan<byte> utf8, out T value, out ValueParseError error);

    /// <summary>
    /// Parses a <c>strokeStyle</c> (spec 9.3): one of eight keywords, or an object with a non-empty <c>dashArray</c> of
    /// dimensions and a <c>lineCap</c>. Keywords and line caps are case-sensitive.
    /// </summary>
    public static bool TryParseStrokeStyle(RawTokenValue raw, out TokenStrokeStyle value, out ValueParseError error, out IReadOnlyList<ValueReference> references) =>
        TryParseComposite<TokenStrokeStyle>(raw, StrokeStyleAt, out value, out error, out references);

    /// <summary>Parses a <c>border</c> (spec 9.4): an object with a <c>color</c>, a <c>width</c> dimension and a <c>style</c> stroke style.</summary>
    public static bool TryParseBorder(RawTokenValue raw, out TokenBorder value, out ValueParseError error, out IReadOnlyList<ValueReference> references) =>
        TryParseComposite<TokenBorder>(raw, BorderAt, out value, out error, out references);

    /// <summary>Parses a <c>transition</c> (spec 9.5): an object with a <c>duration</c>, a <c>delay</c> and a <c>timingFunction</c>.</summary>
    public static bool TryParseTransition(RawTokenValue raw, out TokenTransition value, out ValueParseError error, out IReadOnlyList<ValueReference> references) =>
        TryParseComposite<TokenTransition>(raw, TransitionAt, out value, out error, out references);

    /// <summary>
    /// Parses a <c>shadow</c> (spec 9.6): one shadow object, or a non-empty array of shadow objects and shadow
    /// references, each with a <c>color</c>, four dimensions and an optional boolean <c>inset</c>.
    /// </summary>
    public static bool TryParseShadow(RawTokenValue raw, out TokenShadow value, out ValueParseError error, out IReadOnlyList<ValueReference> references) =>
        TryParseComposite<TokenShadow>(raw, ShadowAt, out value, out error, out references);

    /// <summary>
    /// Parses a <c>gradient</c> (spec 9.7): a non-empty array of stops and gradient references, each stop a
    /// <c>color</c> and a number <c>position</c>, clamped to [0, 1] without a warning.
    /// </summary>
    public static bool TryParseGradient(RawTokenValue raw, out TokenGradient value, out ValueParseError error, out IReadOnlyList<ValueReference> references) =>
        TryParseComposite<TokenGradient>(raw, GradientAt, out value, out error, out references);

    /// <summary>
    /// Parses a <c>typography</c> (spec 9.8): an object with a <c>fontFamily</c>, a <c>fontSize</c> dimension, a
    /// <c>fontWeight</c>, a <c>letterSpacing</c> dimension and a number <c>lineHeight</c>.
    /// </summary>
    public static bool TryParseTypography(RawTokenValue raw, out TokenTypography value, out ValueParseError error, out IReadOnlyList<ValueReference> references) =>
        TryParseComposite<TokenTypography>(raw, TypographyAt, out value, out error, out references);

    /// <summary>
    /// Returns every reference a composite type's parser meets at a position where the type allows one (matrix A18),
    /// whatever else is wrong with the value; empty for a type that is not composite. The writer's dangling-alias checks
    /// use it, since the <c>TryParse</c> methods list references only when they are the value's one problem.
    /// </summary>
    internal static IReadOnlyList<ValueReference> ReferencePositions(RawTokenValue raw, string type) => type switch
    {
        "strokeStyle" => Positions<TokenStrokeStyle>(raw, StrokeStyleAt),
        "border" => Positions<TokenBorder>(raw, BorderAt),
        "transition" => Positions<TokenTransition>(raw, TransitionAt),
        "shadow" => Positions<TokenShadow>(raw, ShadowAt),
        "gradient" => Positions<TokenGradient>(raw, GradientAt),
        "typography" => Positions<TokenTypography>(raw, TypographyAt),
        _ => NoReferences,
    };

    // Runs one composite parser for the references it meets; every sub-value is visited whatever the others hold.
    private static IReadOnlyList<ValueReference> Positions<T>(RawTokenValue raw, SubValueParser<T> parse)
        where T : struct
    {
        List<ValueReference>? found = null;
        try
        {
            var utf8 = raw.Utf8.Span;
            if (TryStart(utf8, out var reader, out _))
            {
                var start = (int)reader.TokenStartIndex;
                reader.Skip();
                parse(utf8.Slice(start, (int)reader.BytesConsumed - start), start, Position.Root, ref found, out _);
            }
        }
        catch (InvalidOperationException)
        {
            // An undecodable string ends the parse; the references met before it are kept.
        }

        return found ?? NoReferences;
    }

    // The never-throw shell every composite shares. references is non-empty exactly when error is UnresolvedReference.
    private static bool TryParseComposite<T>(RawTokenValue raw, SubValueParser<T> parse, out T value, out ValueParseError error, out IReadOnlyList<ValueReference> references)
        where T : struct
    {
        value = default;
        references = NoReferences;
        List<ValueReference>? found = null;
        try
        {
            var utf8 = raw.Utf8.Span;
            if (!TryStart(utf8, out var reader, out error))
            {
                return false;
            }

            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            error = parse(utf8.Slice(start, (int)reader.BytesConsumed - start), start, Position.Root, ref found, out value);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return Fail(ValueParseError.InvalidString, out error);
        }

        if (!IsFailure(error))
        {
            return true;
        }

        value = default;
        if (error == ValueParseError.UnresolvedReference && found is not null)
        {
            references = found;
        }

        return false;
    }

    private static ValueParseError StrokeStyleAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenStrokeStyle value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "strokeStyle", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        if (reader.TokenType == JsonTokenType.String)
        {
            for (var i = 0; i < StrokeStyleKeywords.Length; i++)
            {
                if (reader.ValueTextEquals(StrokeStyleKeywords[i]))
                {
                    value = new TokenStrokeStyle((TokenStrokeStyleKeyword)i);
                    return ValueParseError.None;
                }
            }

            return ValueParseError.InvalidKeyword;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return ValueParseError.WrongJsonKind;
        }

        Span<int> spans = stackalloc int[2 * 2];
        var hasUnknown = ScanMembers(utf8, StrokeStyleMembers, spans);
        var outcome = default(Outcome);
        outcome.Add(Member<ReadOnlyCollection<TokenDimension>?>(utf8, offset, spans, StrokeStyleMembers, 0, position, DashArrayAt, ref references, out var dashes));
        outcome.Add(Member<TokenLineCap>(utf8, offset, spans, StrokeStyleMembers, 1, position, LineCapAt, ref references, out var lineCap));
        outcome.AddUnknownMember(hasUnknown);
        if (!outcome.Failed)
        {
            value = TokenStrokeStyle.FromParsed(dashes!, lineCap);
        }

        return outcome.Error;
    }

    private static ValueParseError DashArrayAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out ReadOnlyCollection<TokenDimension>? value)
    {
        value = null;
        var reference = CheckReference(utf8, offset, position, null, ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return ValueParseError.WrongJsonKind;
        }

        var dashes = new List<TokenDimension>();
        var outcome = default(Outcome);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            outcome.Add(DimensionAt(utf8.Slice(start, (int)reader.BytesConsumed - start), offset + start, position.Child(dashes.Count), ref references, out var dash));
            dashes.Add(dash);
        }

        // The spec only says "an array"; the DTCG suite rejects an empty one, which describes no dash pattern.
        if (dashes.Count == 0)
        {
            outcome.Add(ValueParseError.WrongArrayLength);
        }

        if (!outcome.Failed)
        {
            value = new ReadOnlyCollection<TokenDimension>(dashes);
        }

        return outcome.Error;
    }

    private static ValueParseError LineCapAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenLineCap value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, null, ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        if (reader.TokenType != JsonTokenType.String)
        {
            return ValueParseError.WrongJsonKind;
        }

        for (var i = 0; i < LineCaps.Length; i++)
        {
            if (reader.ValueTextEquals(LineCaps[i]))
            {
                value = (TokenLineCap)i;
                return ValueParseError.None;
            }
        }

        return ValueParseError.InvalidKeyword;
    }

    private static ValueParseError BorderAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenBorder value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "border", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        if (FirstToken(utf8) != JsonTokenType.StartObject)
        {
            return ValueParseError.WrongJsonKind;
        }

        Span<int> spans = stackalloc int[2 * 3];
        var hasUnknown = ScanMembers(utf8, BorderMembers, spans);
        var outcome = default(Outcome);
        outcome.Add(Member<TokenColor>(utf8, offset, spans, BorderMembers, 0, position, ColorAt, ref references, out var color));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, BorderMembers, 1, position, DimensionAt, ref references, out var width));
        outcome.Add(Member<TokenStrokeStyle>(utf8, offset, spans, BorderMembers, 2, position, StrokeStyleAt, ref references, out var style));
        outcome.AddUnknownMember(hasUnknown);
        if (!outcome.Failed)
        {
            value = new TokenBorder(color, width, style);
        }

        return outcome.Error;
    }

    private static ValueParseError TransitionAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenTransition value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "transition", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        if (FirstToken(utf8) != JsonTokenType.StartObject)
        {
            return ValueParseError.WrongJsonKind;
        }

        Span<int> spans = stackalloc int[2 * 3];
        var hasUnknown = ScanMembers(utf8, TransitionMembers, spans);
        var outcome = default(Outcome);
        outcome.Add(Member<TokenDuration>(utf8, offset, spans, TransitionMembers, 0, position, DurationAt, ref references, out var duration));
        outcome.Add(Member<TokenDuration>(utf8, offset, spans, TransitionMembers, 1, position, DurationAt, ref references, out var delay));
        outcome.Add(Member<TokenCubicBezier>(utf8, offset, spans, TransitionMembers, 2, position, CubicBezierAt, ref references, out var timingFunction));
        outcome.AddUnknownMember(hasUnknown);
        if (!outcome.Failed)
        {
            value = new TokenTransition(duration, delay, timingFunction);
        }

        return outcome.Error;
    }

    private static ValueParseError ShadowAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenShadow value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "shadow", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var error = ShadowItemAt(utf8, offset, position, ref references, out var single);
            if (!IsFailure(error))
            {
                value = TokenShadow.FromParsed(new ReadOnlyCollection<TokenShadowItem>([single]));
            }

            return error;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return ValueParseError.WrongJsonKind;
        }

        var items = new List<TokenShadowItem>();
        var outcome = default(Outcome);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            outcome.Add(ShadowItemAt(utf8.Slice(start, (int)reader.BytesConsumed - start), offset + start, position.Child(items.Count), ref references, out var item));
            items.Add(item);
        }

        if (items.Count == 0)
        {
            outcome.Add(ValueParseError.WrongArrayLength);
        }

        if (!outcome.Failed)
        {
            value = TokenShadow.FromParsed(new ReadOnlyCollection<TokenShadowItem>(items));
        }

        return outcome.Error;
    }

    // One shadow object, or a reference to a shadow token in its place (9.6).
    private static ValueParseError ShadowItemAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenShadowItem value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "shadow", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        if (FirstToken(utf8) != JsonTokenType.StartObject)
        {
            return ValueParseError.WrongJsonKind;
        }

        Span<int> spans = stackalloc int[2 * 6];
        var hasUnknown = ScanMembers(utf8, ShadowMembers, spans);
        var outcome = default(Outcome);
        outcome.Add(Member<TokenColor>(utf8, offset, spans, ShadowMembers, 0, position, ColorAt, ref references, out var color));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, ShadowMembers, 1, position, DimensionAt, ref references, out var offsetX));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, ShadowMembers, 2, position, DimensionAt, ref references, out var offsetY));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, ShadowMembers, 3, position, DimensionAt, ref references, out var blur));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, ShadowMembers, 4, position, DimensionAt, ref references, out var spread));
        var inset = false;
        if (IsPresent(spans, 5))
        {
            outcome.Add(Member<bool>(utf8, offset, spans, ShadowMembers, 5, position, InsetAt, ref references, out inset));
        }

        outcome.AddUnknownMember(hasUnknown);
        if (!outcome.Failed)
        {
            value = new TokenShadowItem(color, offsetX, offsetY, blur, spread, inset);
        }

        return outcome.Error;
    }

    private static ValueParseError InsetAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out bool value)
    {
        value = false;
        var reference = CheckReference(utf8, offset, position, null, ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        switch (FirstToken(utf8))
        {
            case JsonTokenType.True:
                value = true;
                return ValueParseError.None;
            case JsonTokenType.False:
                return ValueParseError.None;
            default:
                return ValueParseError.WrongJsonKind;
        }
    }

    private static ValueParseError GradientAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenGradient value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "gradient", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return ValueParseError.WrongJsonKind;
        }

        var stops = new List<TokenGradientStop>();
        var outcome = default(Outcome);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            outcome.Add(GradientStopAt(utf8.Slice(start, (int)reader.BytesConsumed - start), offset + start, position.Child(stops.Count), ref references, out var stop));
            stops.Add(stop);
        }

        if (stops.Count == 0)
        {
            outcome.Add(ValueParseError.WrongArrayLength);
        }

        if (!outcome.Failed)
        {
            value = TokenGradient.FromParsed(new ReadOnlyCollection<TokenGradientStop>(stops));
        }

        return outcome.Error;
    }

    // One gradient stop, or a reference to a gradient token in its place (9.7).
    private static ValueParseError GradientStopAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenGradientStop value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "gradient", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        if (FirstToken(utf8) != JsonTokenType.StartObject)
        {
            return ValueParseError.WrongJsonKind;
        }

        Span<int> spans = stackalloc int[2 * 2];
        var hasUnknown = ScanMembers(utf8, GradientStopMembers, spans);
        var outcome = default(Outcome);
        outcome.Add(Member<TokenColor>(utf8, offset, spans, GradientStopMembers, 0, position, ColorAt, ref references, out var color));
        outcome.Add(Member<double>(utf8, offset, spans, GradientStopMembers, 1, position, NumberAt, ref references, out var stopPosition));
        outcome.AddUnknownMember(hasUnknown);
        if (!outcome.Failed)
        {
            value = new TokenGradientStop(color, TokenGradientStop.Clamp(stopPosition));
        }

        return outcome.Error;
    }

    private static ValueParseError TypographyAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenTypography value)
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, "typography", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        if (FirstToken(utf8) != JsonTokenType.StartObject)
        {
            return ValueParseError.WrongJsonKind;
        }

        Span<int> spans = stackalloc int[2 * 5];
        var hasUnknown = ScanMembers(utf8, TypographyMembers, spans);
        var outcome = default(Outcome);
        outcome.Add(Member<TokenFontFamily>(utf8, offset, spans, TypographyMembers, 0, position, FontFamilyAt, ref references, out var fontFamily));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, TypographyMembers, 1, position, DimensionAt, ref references, out var fontSize));
        outcome.Add(Member<TokenFontWeight>(utf8, offset, spans, TypographyMembers, 2, position, FontWeightAt, ref references, out var fontWeight));
        outcome.Add(Member<TokenDimension>(utf8, offset, spans, TypographyMembers, 3, position, DimensionAt, ref references, out var letterSpacing));
        outcome.Add(Member<double>(utf8, offset, spans, TypographyMembers, 4, position, NumberAt, ref references, out var lineHeight));
        outcome.AddUnknownMember(hasUnknown);
        if (!outcome.Failed)
        {
            value = new TokenTypography(fontFamily, fontSize, fontWeight, letterSpacing, lineHeight);
        }

        return outcome.Error;
    }

    // A number sub-value or a reference to a number token: a gradient stop's position, a typography's lineHeight.
    private static ValueParseError NumberAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out double value)
    {
        value = 0;
        var reference = CheckReference(utf8, offset, position, "number", ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        if (reader.TokenType != JsonTokenType.Number)
        {
            return ValueParseError.WrongJsonKind;
        }

        return JsonNumber.TryParseDouble(reader.ValueSpan, out value) ? ValueParseError.None : ValueParseError.NumberOutOfRange;
    }

    private static ValueParseError ColorAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenColor value) =>
        SingleAt<TokenColor>(utf8, offset, position, "color", ParseColor, ref references, out value);

    private static ValueParseError DimensionAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenDimension value) =>
        SingleAt<TokenDimension>(utf8, offset, position, "dimension", ParseDimension, ref references, out value);

    private static ValueParseError DurationAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenDuration value) =>
        SingleAt<TokenDuration>(utf8, offset, position, "duration", ParseDuration, ref references, out value);

    private static ValueParseError CubicBezierAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenCubicBezier value) =>
        SingleAt<TokenCubicBezier>(utf8, offset, position, "cubicBezier", ParseCubicBezier, ref references, out value);

    private static ValueParseError FontFamilyAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenFontFamily value) =>
        SingleAt<TokenFontFamily>(utf8, offset, position, "fontFamily", ParseFontFamily, ref references, out value);

    private static ValueParseError FontWeightAt(ReadOnlySpan<byte> utf8, int offset, Position position, ref List<ValueReference>? references, out TokenFontWeight value) =>
        SingleAt<TokenFontWeight>(utf8, offset, position, "fontWeight", ParseFontWeight, ref references, out value);

    // A sub-value of a single-value type: a reference to a token of that type, or a value its own parser reads. A $ref
    // inside the value (a color's components) lists the whole sub-value as holding a reference.
    private static ValueParseError SingleAt<T>(ReadOnlySpan<byte> utf8, int offset, Position position, string type, SingleValueParser<T> parse, ref List<ValueReference>? references, out T value)
        where T : struct
    {
        value = default;
        var reference = CheckReference(utf8, offset, position, type, ref references);
        if (reference != ValueParseError.None)
        {
            return reference;
        }

        parse(utf8, out value, out var error);
        return error == ValueParseError.UnresolvedReference ? Reference(ref references, position, type, isReference: false, ValueReferenceSyntax.Pointer, offset, utf8.Length) : error;
    }

    // When the sub-value is itself a reference, records it and returns UnresolvedReference: an alias where a token of
    // type may stand (type not null), or a $ref object anywhere (spec 7.3). An alias where no token type fits is
    // ReferenceNotAllowed (matrix A18). Otherwise returns None.
    private static ValueParseError CheckReference(ReadOnlySpan<byte> utf8, int offset, Position position, string? type, ref List<ValueReference>? references)
    {
        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        switch (reader.TokenType)
        {
            case JsonTokenType.String when IsAlias(ref reader):
                return type is null
                    ? ValueParseError.ReferenceNotAllowed
                    : Reference(ref references, position, type, isReference: true, ValueReferenceSyntax.Curly, offset, utf8.Length);
            case JsonTokenType.StartObject when IsRefObject(ref reader):
                return Reference(ref references, position, type, isReference: true, ValueReferenceSyntax.Pointer, offset, utf8.Length);
            default:
                return ValueParseError.None;
        }
    }

    // The one place a pointer string is built: parses that find no reference allocate none.
    private static ValueParseError Reference(ref List<ValueReference>? references, Position position, string? type, bool isReference, ValueReferenceSyntax syntax, int offset, int length)
    {
        (references ??= []).Add(new ValueReference(position.ToPointer(), type, isReference, syntax, offset, length));
        return ValueParseError.UnresolvedReference;
    }

    // Reads the object that is the whole of utf8 and keeps where each member listed in names is, the last of a
    // duplicated name winning (D-07): a start and a length per name in spans, a length of 0 for an absent member.
    // Returns whether the object has any other member. A $ref object never gets here (CheckReference).
    private static bool ScanMembers(ReadOnlySpan<byte> utf8, string[] names, Span<int> spans)
    {
        spans.Clear();
        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        var hasUnknown = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var index = -1;
            for (var i = 0; i < names.Length && index < 0; i++)
            {
                if (reader.ValueTextEquals(names[i]))
                {
                    index = i;
                }
            }

            hasUnknown |= index < 0;
            reader.Read();
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            if (index >= 0)
            {
                spans[2 * index] = start;
                spans[(2 * index) + 1] = (int)reader.BytesConsumed - start;
            }
        }

        return hasUnknown;
    }

    private static bool IsPresent(Span<int> spans, int index) => spans[(2 * index) + 1] != 0;

    // Parses member index of an object scanned by ScanMembers, or reports it missing.
    private static ValueParseError Member<T>(ReadOnlySpan<byte> utf8, int offset, Span<int> spans, string[] names, int index, Position position, SubValueParser<T> parse, ref List<ValueReference>? references, out T value)
    {
        if (!IsPresent(spans, index))
        {
            value = default!;
            return ValueParseError.MissingProperty;
        }

        var start = spans[2 * index];
        return parse(utf8.Slice(start, spans[(2 * index) + 1]), offset + start, position.Child(names[index]), ref references, out value);
    }

    private static JsonTokenType FirstToken(ReadOnlySpan<byte> utf8)
    {
        var reader = new Utf8JsonReader(utf8, Lenient);
        reader.Read();
        return reader.TokenType;
    }

    private static bool IsFailure(ValueParseError error) =>
        error is not (ValueParseError.None or ValueParseError.LegacyStringForm or ValueParseError.InvalidHex or ValueParseError.UnknownMember);

    // Where a sub-value sits, as up to three pointer segments held inline, so walking a value allocates nothing and the
    // pointer string is built only for a reference. Three is the deepest a composite goes (/style/dashArray/0).
    private readonly struct Position
    {
        private readonly int _depth;
        private readonly Segment _first;
        private readonly Segment _second;
        private readonly Segment _third;

        private Position(int depth, Segment first, Segment second, Segment third)
        {
            _depth = depth;
            _first = first;
            _second = second;
            _third = third;
        }

        public static Position Root => default;

        public Position Child(string member) => Child(new Segment(member, -1));

        public Position Child(int index) => Child(new Segment(null, index));

        public string ToPointer()
        {
            var pointer = new StringBuilder();
            for (var i = 0; i < _depth; i++)
            {
                var segment = i switch
                {
                    0 => _first,
                    1 => _second,
                    _ => _third,
                };
                pointer.Append('/');
                if (segment.Member is not null)
                {
                    pointer.Append(segment.Member);
                }
                else
                {
                    pointer.Append(segment.Index.ToString(CultureInfo.InvariantCulture));
                }
            }

            return pointer.ToString();
        }

        private Position Child(Segment segment) => _depth switch
        {
            0 => new Position(1, segment, default, default),
            1 => new Position(2, _first, segment, default),
            2 => new Position(3, _first, _second, segment),
            _ => throw new InvalidOperationException("A composite value nests at most three sub-value levels."),
        };
    }

    private readonly struct Segment
    {
        public Segment(string? member, int index)
        {
            Member = member;
            Index = index;
        }

        public string? Member { get; }

        public int Index { get; }
    }

    // A composite's problems: the first failure, where an error-class reason replaces a Violation-class one and any
    // failure replaces UnresolvedReference (a substitution cannot repair another member), and the first warning.
    private struct Outcome
    {
        private ValueParseError _failure;
        private ValueParseError _warning;

        public readonly bool Failed => _failure != ValueParseError.None;

        public readonly ValueParseError Error => Failed ? _failure : _warning;

        public void Add(ValueParseError error)
        {
            if (error == ValueParseError.None)
            {
                return;
            }

            if (!IsFailure(error))
            {
                _warning = _warning == ValueParseError.None ? error : _warning;
            }
            else if (_failure == ValueParseError.None || (_failure == ValueParseError.UnresolvedReference && error != ValueParseError.UnresolvedReference))
            {
                _failure = error;
            }
            else if (error != ValueParseError.UnresolvedReference)
            {
                _failure = Worse(_failure, error);
            }
        }

        public void AddUnknownMember(bool hasUnknown)
        {
            if (hasUnknown)
            {
                Add(ValueParseError.UnknownMember);
            }
        }
    }
}
