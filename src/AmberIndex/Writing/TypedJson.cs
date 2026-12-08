using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Numbers;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>
/// The JSON a typed value is written as, and the comparison that turns a typed edit into the few splices that
/// change only the parts of a <c>$value</c> that differ. The tree's depth is fixed by the type (a composite holds
/// single-value types), so walking it never recurses deeper than a few levels whatever the file holds.
/// </summary>
internal static class TypedJson
{
    private static readonly string[] StrokeStyleKeywords = ["solid", "dashed", "dotted", "double", "groove", "ridge", "outset", "inset"];
    private static readonly string[] LineCaps = ["round", "butt", "square"];

    private static readonly JsonReaderOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Throws for a value no file can hold, such as a default font weight.</summary>
    public static void CheckWritable<T>(T value)
    {
        var writable = value switch
        {
            TokenFontWeight weight => TokenFontWeight.IsInRange(weight.Value),
            TokenFontFamily family => family.Names.Count > 0,
            TokenShadow shadow => shadow.Shadows.Count > 0,
            TokenGradient gradient => gradient.Stops.Count > 0,
            TokenTypography typography => typography.FontFamily.Names.Count > 0 && TokenFontWeight.IsInRange(typography.FontWeight.Value),
            _ => true,
        };

        if (!writable)
        {
            throw new ArgumentException("The value is the type's default, which no token file can hold.", nameof(value));
        }
    }

    public static Node Of(TokenDimension value) => new ObjectPart(
        [("value", Number(value.Value)), ("unit", new Scalar(value.Unit == TokenDimensionUnit.Px ? "\"px\"" : "\"rem\""))], ["value", "unit"]);

    public static Node Of(TokenDuration value) => new ObjectPart(
        [("value", Number(value.Value)), ("unit", new Scalar(value.Unit == TokenDurationUnit.Milliseconds ? "\"ms\"" : "\"s\""))], ["value", "unit"]);

    /// <summary>A color as a hex string where <paramref name="hex"/> asks and one holds it exactly, else as <see cref="Of(TokenColor)"/>.</summary>
    public static Node Of(TokenColor value, bool hex) =>
        hex && HexText(value) is { } text ? new Scalar("\"" + text + "\"") : Of(value);

    /// <summary>Whether the value at <paramref name="span"/> is a color written as a hex string, not an alias.</summary>
    public static bool IsHexString(byte[] source, TextSpan span, RawValueKind kind) =>
        kind == RawValueKind.String && Decode(source, span) is { Length: > 0 } text && text[0] == '#';

    // "#rrggbb", or "#rrggbbaa" below an alpha of 1, for an srgb color whose channels are each exactly a byte over 255 (the
    // value the reader gives back) and whose hex fallback, if any, names the same color; null for any other color.
    private static string? HexText(TokenColor value)
    {
        if (value.ColorSpace != TokenColorSpace.Srgb)
        {
            return null;
        }

        var channels = value.Alpha == 1 ? 3 : 4;
        var text = new StringBuilder("#", 9);
        for (var i = 0; i < channels; i++)
        {
            var channel = i < 3 ? value.GetComponent(i) : value.Alpha;
            if (channel is not { } number || !(number >= 0 && number <= 1))
            {
                return null;
            }

            var b = (int)Math.Round(number * 255);
            if (b / 255d != number)
            {
                return null;
            }

            const string Digits = "0123456789abcdef";
            text.Append(Digits[b >> 4]).Append(Digits[b & 15]);
        }

        var written = text.ToString();
        return value.Hex is null || string.Equals(value.Hex, written.Substring(0, 7), StringComparison.OrdinalIgnoreCase) ? written : null;
    }

    public static Node Of(TokenColor value)
    {
        var members = new List<(string, Node)>
        {
            ("colorSpace", new Scalar("\"" + TokenColor.SpaceName(value.ColorSpace) + "\"")),
            ("components", new ArrayPart([Component(value.Component0), Component(value.Component1), Component(value.Component2)])),
        };
        if (value.Alpha != 1)
        {
            members.Add(("alpha", Number(value.Alpha)));
        }

        if (value.Hex is { } hex)
        {
            members.Add(("hex", Text(hex)));
        }

        return new ObjectPart(members, ["colorSpace", "components", "alpha", "hex"], ("alpha", "1"));
    }

    public static Node Of(TokenFontWeight value) => value.Keyword is { } keyword ? Text(keyword) : Number(value.Value);

    public static Node Of(TokenFontFamily value)
    {
        if (value.Names.Count == 1)
        {
            return Text(value.Names[0]);
        }

        var names = new List<Node>(value.Names.Count);
        foreach (var name in value.Names)
        {
            names.Add(Text(name));
        }

        return new ArrayPart(names);
    }

    public static Node Of(TokenCubicBezier value) => new ArrayPart([Number(value.X1), Number(value.Y1), Number(value.X2), Number(value.Y2)]);

    public static Node Of(TokenStrokeStyle value)
    {
        if (value.Keyword is { } keyword)
        {
            return new Scalar("\"" + StrokeStyleKeywords[(int)keyword] + "\"");
        }

        var dashes = new List<Node>(value.DashArray.Count);
        foreach (var dash in value.DashArray)
        {
            dashes.Add(Of(dash));
        }

        return new ObjectPart([("dashArray", new ArrayPart(dashes)), ("lineCap", new Scalar("\"" + LineCaps[(int)value.LineCap!.Value] + "\""))], ["dashArray", "lineCap"]);
    }

    public static Node Of(TokenBorder value) =>
        new ObjectPart([("color", Of(value.Color)), ("width", Of(value.Width)), ("style", Of(value.Style))], ["color", "width", "style"]);

    public static Node Of(TokenTransition value) =>
        new ObjectPart([("duration", Of(value.Duration)), ("delay", Of(value.Delay)), ("timingFunction", Of(value.TimingFunction))], ["duration", "delay", "timingFunction"]);

    public static Node Of(TokenShadow value, bool asArray)
    {
        if (!asArray)
        {
            return Of(value.Shadows[0]);
        }

        var items = new List<Node>(value.Shadows.Count);
        foreach (var item in value.Shadows)
        {
            items.Add(Of(item));
        }

        return new ArrayPart(items);
    }

    public static Node Of(TokenShadowItem value)
    {
        var members = new List<(string, Node)>
        {
            ("color", Of(value.Color)), ("offsetX", Of(value.OffsetX)), ("offsetY", Of(value.OffsetY)), ("blur", Of(value.Blur)), ("spread", Of(value.Spread)),
        };
        if (value.Inset)
        {
            members.Add(("inset", new Scalar("true")));
        }

        return new ObjectPart(members, ["color", "offsetX", "offsetY", "blur", "spread", "inset"], ("inset", "false"));
    }

    public static Node Of(TokenGradient value)
    {
        var stops = new List<Node>(value.Stops.Count);
        foreach (var stop in value.Stops)
        {
            stops.Add(new ObjectPart([("color", Of(stop.Color)), ("position", Number(stop.Position))], ["color", "position"]));
        }

        return new ArrayPart(stops);
    }

    public static Node Of(TokenTypography value) => new ObjectPart(
        [("fontFamily", Of(value.FontFamily)), ("fontSize", Of(value.FontSize)), ("fontWeight", Of(value.FontWeight)), ("letterSpacing", Of(value.LetterSpacing)), ("lineHeight", Number(value.LineHeight))],
        ["fontFamily", "fontSize", "fontWeight", "letterSpacing", "lineHeight"]);

    /// <summary>The JSON of any typed value; a shadow as an array or a single object as asked.</summary>
    public static Node? OfAny(object value, bool shadowAsArray) => value switch
    {
        TokenDimension dimension => Of(dimension),
        TokenDuration duration => Of(duration),
        TokenColor color => Of(color),
        TokenFontWeight weight => Of(weight),
        TokenFontFamily family => Of(family),
        TokenCubicBezier bezier => Of(bezier),
        TokenStrokeStyle style => Of(style),
        TokenBorder border => Of(border),
        TokenTransition transition => Of(transition),
        TokenShadow shadow => Of(shadow, shadowAsArray || shadow.Shadows.Count != 1),
        TokenGradient gradient => Of(gradient),
        TokenTypography typography => Of(typography),
        _ => null,
    };

    /// <summary>
    /// Adds the splices that make the value at <paramref name="span"/> read as <paramref name="now"/>, keeping every part
    /// that already does: a scalar that reads as the same value, members the type does not define, member order and
    /// formatting, and a reference whose resolved part (<paramref name="before"/>, from the current typed value) is
    /// unchanged. A part of another shape is replaced whole.
    /// </summary>
    public static void Diff(byte[] source, TextSpan span, RawValueKind kind, Node? before, Node now, List<Splice> splices)
    {
        if (IsReference(source, span, kind))
        {
            if (before is null || !string.Equals(Write(before), Write(now), StringComparison.Ordinal))
            {
                Replace(span, now, splices);
            }

            return;
        }

        switch (now)
        {
            case Scalar scalar:
                if (!SameScalar(source, span, kind, scalar.Text))
                {
                    Replace(span, now, splices);
                }

                return;
            case ArrayPart array:
                var elements = kind == RawValueKind.Array ? Children(source, span, members: false) : null;
                if (elements is null || elements.Count != array.Items.Count)
                {
                    Replace(span, now, splices);
                    return;
                }

                var beforeItems = before is ArrayPart old && old.Items.Count == array.Items.Count ? old.Items : null;
                for (var i = 0; i < elements.Count; i++)
                {
                    Diff(source, elements[i].Span, elements[i].Kind, beforeItems?[i], array.Items[i], splices);
                }

                return;
            case ObjectPart obj:
                var members = kind == RawValueKind.Object ? Members(source, span) : null;
                if (members is null || !SameShape(source, members, obj))
                {
                    Replace(span, now, splices);
                    return;
                }

                foreach (var (name, value) in obj.Members)
                {
                    var (memberSpan, memberKind) = members[name];
                    Diff(source, memberSpan, memberKind, (before as ObjectPart)?.Find(name), value, splices);
                }

                return;
        }
    }

    /// <summary>Gets the compact JSON of a node: <c>{"value": 16, "unit": "px"}</c>.</summary>
    public static string Write(Node node)
    {
        var text = new StringBuilder();
        Write(node, text);
        return text.ToString();
    }

    private static void Write(Node node, StringBuilder text)
    {
        switch (node)
        {
            case Scalar scalar:
                text.Append(scalar.Text);
                break;
            case ArrayPart array:
                text.Append('[');
                for (var i = 0; i < array.Items.Count; i++)
                {
                    text.Append(i == 0 ? string.Empty : ", ");
                    Write(array.Items[i], text);
                }

                text.Append(']');
                break;
            case ObjectPart obj:
                text.Append('{');
                for (var i = 0; i < obj.Members.Count; i++)
                {
                    text.Append(i == 0 ? "\"" : ", \"").Append(obj.Members[i].Name).Append("\": ");
                    Write(obj.Members[i].Value, text);
                }

                text.Append('}');
                break;
        }
    }

    private static void Replace(TextSpan span, Node now, List<Splice> splices) => splices.Add(new Splice(span, JsonText.Utf8(Write(now))));

    // Every member the new value has is written, and a member the type defines that it leaves out is absent, or holds the
    // type's default (an alpha of 1); otherwise the object is written whole.
    private static bool SameShape(byte[] source, Dictionary<string, (TextSpan Span, RawValueKind Kind)> members, ObjectPart obj)
    {
        foreach (var (name, _) in obj.Members)
        {
            if (!members.ContainsKey(name))
            {
                return false;
            }
        }

        foreach (var name in obj.Known)
        {
            if (obj.Find(name) is null && members.TryGetValue(name, out var written)
                && !(obj.Default is { } fallback && fallback.Name == name && SameScalar(source, written.Span, written.Kind, fallback.Text)))
            {
                return false;
            }
        }

        return true;
    }

    // An alias string, or an object whose one member is a string $ref (spec 7.3, matrix A07).
    private static bool IsReference(byte[] source, TextSpan span, RawValueKind kind)
    {
        if (kind == RawValueKind.String)
        {
            return Decode(source, span) is { Length: > 2 } text && text[0] == '{' && text[text.Length - 1] == '}';
        }

        if (kind != RawValueKind.Object)
        {
            return false;
        }

        var members = Members(source, span);
        return members.Count == 1 && members.TryGetValue("$ref", out var reference) && reference.Kind == RawValueKind.String;
    }

    // Whether the written scalar reads as the new one: numbers by value (1.50 and 1.5), strings decoded, literals alike.
    private static bool SameScalar(byte[] source, TextSpan span, RawValueKind kind, string text)
    {
        var written = new ReadOnlySpan<byte>(source, span.Start, span.Length);
        var wanted = JsonText.Utf8(text);
        switch (kind)
        {
            case RawValueKind.Number:
                return wanted.Length > 0 && wanted[0] != (byte)'"'
                    && JsonNumber.TryParseDouble(written, out var a) && JsonNumber.TryParseDouble(wanted, out var b) && a.Equals(b);
            case RawValueKind.String:
                return wanted.Length > 0 && wanted[0] == (byte)'"'
                    && Decode(source, span) is { } decoded && Decode(wanted, new TextSpan(0, wanted.Length)) is { } expected
                    && string.Equals(decoded, expected, StringComparison.Ordinal);
            default:
                return written.SequenceEqual(wanted);
        }
    }

    private static string? Decode(byte[] source, TextSpan span)
    {
        var reader = new Utf8JsonReader(new ReadOnlySpan<byte>(source, span.Start, span.Length), Lenient);
        try
        {
            return reader.Read() && reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // An object's members, the last of each name (D-07), with their spans in the document's source.
    private static Dictionary<string, (TextSpan Span, RawValueKind Kind)> Members(byte[] source, TextSpan span)
    {
        var members = new Dictionary<string, (TextSpan, RawValueKind)>(StringComparer.Ordinal);
        foreach (var (name, value, kind) in Read(source, span, members: true))
        {
            members[name!] = (value, kind);
        }

        return members;
    }

    private static List<(TextSpan Span, RawValueKind Kind)> Children(byte[] source, TextSpan span, bool members)
    {
        var children = new List<(TextSpan, RawValueKind)>();
        foreach (var (_, value, kind) in Read(source, span, members))
        {
            children.Add((value, kind));
        }

        return children;
    }

    // The direct members or elements of the container at span, each read without going into it.
    private static List<(string? Name, TextSpan Span, RawValueKind Kind)> Read(byte[] source, TextSpan span, bool members)
    {
        var found = new List<(string?, TextSpan, RawValueKind)>();
        var reader = new Utf8JsonReader(new ReadOnlySpan<byte>(source, span.Start, span.Length), Lenient);
        try
        {
            reader.Read();
            while (reader.Read() && reader.TokenType is not (JsonTokenType.EndObject or JsonTokenType.EndArray))
            {
                string? name = null;
                if (members)
                {
                    name = reader.GetString();
                    reader.Read();
                }

                var start = (int)reader.TokenStartIndex;
                var kind = DocumentReader.ValueKindOf(reader.TokenType);
                int end;
                if (kind is RawValueKind.Object or RawValueKind.Array)
                {
                    reader.Skip();
                    end = (int)reader.TokenStartIndex + 1;
                }
                else
                {
                    end = start + reader.ValueSpan.Length + (kind == RawValueKind.String ? 2 : 0);
                }

                if (name is not null || !members)
                {
                    found.Add((name, TextSpan.FromBounds(span.Start + start, span.Start + end), kind));
                }
            }
        }
        catch (InvalidOperationException)
        {
            // An escaped unpaired surrogate in a name: that member cannot be matched, so the object is written whole.
        }

        return found;
    }

    private static Scalar Number(double value) => new(JsonNumber.FormatDouble(value));

    private static Scalar Component(double? value) => value is { } number ? Number(number) : new Scalar("\"none\"");

    private static Scalar Text(string value) => JsonText.QuoteOrNull(value) is { } quoted ? new Scalar(quoted) : new Scalar("\"\"") { Invalid = true };

    /// <summary>A part of a typed value's JSON.</summary>
    internal abstract class Node
    {
        /// <summary>Gets whether a string in the value cannot be written (an unpaired surrogate).</summary>
        public abstract bool HasInvalidString { get; }
    }

    /// <summary>A hex string <paramref name="json"/> in upper case where the hex string at <paramref name="span"/> has an upper-case digit; anything else unchanged.</summary>
    public static Node InHexCaseOf(byte[] source, TextSpan span, Node json) =>
        json is Scalar { Text: var text } && text.StartsWith("\"#", StringComparison.Ordinal)
            && Decode(source, span) is { } written && written.IndexOfAny(['A', 'B', 'C', 'D', 'E', 'F']) >= 0
            ? new Scalar(text.ToUpperInvariant())
            : json;

    internal sealed class Scalar : Node
    {
        public Scalar(string text)
        {
            Text = text;
        }

        public string Text { get; }

        public bool Invalid { get; init; }

        public override bool HasInvalidString => Invalid;
    }

    internal sealed class ArrayPart : Node
    {
        public ArrayPart(List<Node> items)
        {
            Items = items;
        }

        public List<Node> Items { get; }

        public override bool HasInvalidString => Items.Exists(item => item.HasInvalidString);
    }

    internal sealed class ObjectPart : Node
    {
        public ObjectPart(List<(string Name, Node Value)> members, string[] known, (string Name, string Text)? fallback = null)
        {
            Members = members;
            Known = known;
            Default = fallback;
        }

        public List<(string Name, Node Value)> Members { get; }

        // Every member the type defines, and the one that may be left out when the file holds its default.
        public string[] Known { get; }

        public (string Name, string Text)? Default { get; }

        public override bool HasInvalidString => Members.Exists(member => member.Value.HasInvalidString);

        public Node? Find(string name)
        {
            foreach (var (member, value) in Members)
            {
                if (member == name)
                {
                    return value;
                }
            }

            return null;
        }
    }
}
