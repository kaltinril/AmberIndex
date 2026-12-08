using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AmberIndex.Internal.Numbers;
using AmberIndex.Writing;

namespace AmberIndex;

/// <summary>
/// Builds a new token document programmatically: groups, tokens with their <c>$type</c>, <c>$value</c> and metadata, and
/// aliases. <see cref="Build"/> writes them in a new file's style (one member per line, groups and tokens in the order
/// first added, the formatting's indent and line break), the text adding the same tokens one by one to
/// <see cref="TokenDocument.Create(TokenFormatting)"/> gives, and returns an ordinary editable document.
/// </summary>
/// <remarks>
/// The text is written once, so building costs time linear in the document; adding the tokens one by one would read the
/// whole document again after each. A builder is not thread-safe; it can build any number of documents.
/// </remarks>
public sealed class TokenDocumentBuilder
{
    private readonly string indent;
    private readonly string newline;
    private readonly Entry root = new(string.Empty, isToken: false);

    /// <summary>Creates a builder that writes a new file's default style: two spaces and <c>"\n"</c>.</summary>
    public TokenDocumentBuilder()
        : this(new TokenFormatting())
    {
    }

    /// <summary>Creates a builder that writes <paramref name="formatting"/>'s indent and line break.</summary>
    /// <param name="formatting">The indent and line break, copied now.</param>
    /// <exception cref="ArgumentNullException"><paramref name="formatting"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The indent or line break is one <see cref="TokenDocument.Create(TokenFormatting)"/> refuses.</exception>
    public TokenDocumentBuilder(TokenFormatting formatting)
    {
        ArgumentNullException.ThrowIfNull(formatting);
        TokenDocument.Create(formatting);
        indent = formatting.Indent;
        newline = formatting.NewLine;
    }

    /// <summary>Adds a group, and any missing group above it; adding one that exists changes nothing.</summary>
    /// <param name="path">The group's dot path, such as <c>Enemy.Boss</c>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, or runs through or names a token.</exception>
    public TokenDocumentBuilder Group(string path)
    {
        Find(path, create: true, token: false);
        return this;
    }

    /// <summary>Adds a <c>number</c> token, with any missing group above it.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value, written as the shortest text that reads back as the same <see cref="double"/>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The path is not a valid token path, is already added, or runs through a token; <paramref name="value"/> is NaN or
    /// infinite.
    /// </exception>
    public TokenDocumentBuilder Token(string path, double value) =>
        Add(path, "number", JsonNumber.FormatDouble(Finite(value)));

    /// <summary>
    /// Adds a <c>number</c> token written as the shortest text that reads back as the same <see cref="float"/>, as
    /// <see cref="TokenDocument.SetValue(string, float)"/> writes it: <c>0.1f</c> is written <c>0.1</c>, not the digits of
    /// the nearest <see cref="double"/>.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The path is not a valid token path, is already added, or runs through a token; <paramref name="value"/> is NaN or
    /// infinite.
    /// </exception>
    public TokenDocumentBuilder Token(string path, float value) =>
        Add(path, "number", JsonNumber.FormatSingle((float)Finite(value)));

    /// <summary>Adds a <c>number</c> token written as plain decimal digits; see <see cref="Token(string, long)"/>.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, int value) => Token(path, (long)value);

    /// <summary>
    /// Adds a <c>number</c> token written as plain decimal digits, every digit kept, as
    /// <see cref="TokenDocument.SetValue(string, long)"/> writes it (<c>9007199254740993</c>, which no
    /// <see cref="double"/> holds).
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, long value) =>
        Add(path, "number", JsonText.Text(JsonNumber.FormatInt64Utf8(value)));

    /// <summary>
    /// Adds a <c>number</c> token written as plain decimal digits, every digit kept (<c>18446744073709551615</c>); see
    /// <see cref="Token(string, long)"/>. Without it a <see cref="ulong"/> argument would bind the <see cref="float"/>
    /// overload.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, ulong value) =>
        Add(path, "number", value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Adds a <c>dimension</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenDimension value) => Add(path, "dimension", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>duration</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenDuration value) => Add(path, "duration", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>color</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenColor value) => Add(path, "color", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>color</c> token written in <paramref name="form"/>; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <param name="form">The form to write; <see cref="TokenColorForm.Hex"/> falls back to the object for a color no hex string holds exactly.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenColor value, TokenColorForm form) =>
        Add(path, "color", TypedJson.Write(TypedJson.Of(value, form == TokenColorForm.Hex)));

    /// <summary>Adds a <c>fontWeight</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is invalid, already added or runs through a token; the value is the default.</exception>
    public TokenDocumentBuilder Token(string path, TokenFontWeight value) => AddTyped(path, "fontWeight", value, TypedJson.Of(value));

    /// <summary>Adds a <c>fontFamily</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is invalid, already added or runs through a token; the value is the default or a name holds an unpaired surrogate.</exception>
    public TokenDocumentBuilder Token(string path, TokenFontFamily value) => AddTyped(path, "fontFamily", value, TypedJson.Of(value));

    /// <summary>Adds a <c>cubicBezier</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenCubicBezier value) => Add(path, "cubicBezier", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>strokeStyle</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenStrokeStyle value) => Add(path, "strokeStyle", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>border</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenBorder value) => Add(path, "border", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>transition</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not a valid token path, is already added, or runs through a token.</exception>
    public TokenDocumentBuilder Token(string path, TokenTransition value) => Add(path, "transition", TypedJson.Write(TypedJson.Of(value)));

    /// <summary>Adds a <c>shadow</c> token, one shadow as a single object; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is invalid, already added or runs through a token; the value is the default.</exception>
    public TokenDocumentBuilder Token(string path, TokenShadow value)
    {
        TypedJson.CheckWritable(value);
        return Add(path, "shadow", TypedJson.Write(TypedJson.Of(value, asArray: value.Shadows.Count != 1)));
    }

    /// <summary>Adds a <c>gradient</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is invalid, already added or runs through a token; the value is the default.</exception>
    public TokenDocumentBuilder Token(string path, TokenGradient value) => AddTyped(path, "gradient", value, TypedJson.Of(value));

    /// <summary>Adds a <c>typography</c> token; see <see cref="Token(string, double)"/>.</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="value">The value.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is invalid, already added or runs through a token; the value is the default or a font name holds an unpaired surrogate.</exception>
    public TokenDocumentBuilder Token(string path, TokenTypography value) => AddTyped(path, "typography", value, TypedJson.Of(value));

    /// <summary>Adds a token whose value is a curly-brace alias of another token (<c>"{Base.Speed}"</c>).</summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="targetPath">The dot path of the token the alias names. It is not checked here: the built document reports an alias that names nothing.</param>
    /// <param name="type">The token's own <c>$type</c>, or <see langword="null"/> to take the target's (spec 5.2.2).</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="targetPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A path is not a valid token path, the token is already added or runs through a token, or the type is empty.</exception>
    public TokenDocumentBuilder Alias(string path, string targetPath, string? type = null)
    {
        ArgumentNullException.ThrowIfNull(targetPath);
        if (!TokenPath.TryParse(targetPath, out var target))
        {
            throw new ArgumentException($"'{targetPath}' is not a valid token path.", nameof(targetPath));
        }

        return Add(path, type, Quote("{" + target.Text + "}", nameof(targetPath)));
    }

    /// <summary>
    /// Adds a token with a value written as given: the way to write a type the library keeps raw, such as a vendor type.
    /// </summary>
    /// <param name="path">The token's dot path.</param>
    /// <param name="type">The token's <c>$type</c>.</param>
    /// <param name="valueJson">Exactly one strict JSON value (no comments, no trailing commas).</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/>, <paramref name="type"/> or <paramref name="valueJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is invalid, already added or runs through a token; the type is empty; the value is not one strict JSON value.</exception>
    public TokenDocumentBuilder RawToken(string path, string type, string valueJson)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(valueJson);
        if (JsonText.TryReadRawValue(valueJson, newline, indent, strict: true, out var layout, out _, out _) != RawTextProblem.None)
        {
            throw new ArgumentException("The value is not one strict JSON value.", nameof(valueJson));
        }

        return Add(path, type, layout);
    }

    /// <summary>Sets the <c>$description</c> of a token or group already added.</summary>
    /// <param name="path">The dot path of the token or group.</param>
    /// <param name="description">The text.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Nothing has been added at the path, or the text holds an unpaired surrogate.</exception>
    public TokenDocumentBuilder Describe(string path, string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        Existing(path).Description = Quote(description, nameof(description));
        return this;
    }

    /// <summary>Marks a token or group already added as deprecated (<c>$deprecated</c>, spec 5.2.4), with a reason or none.</summary>
    /// <param name="path">The dot path of the token or group.</param>
    /// <param name="reason">Why, and what to use instead, written as the string; <see langword="null"/> writes <c>true</c>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Nothing has been added at the path, or the reason holds an unpaired surrogate.</exception>
    public TokenDocumentBuilder Deprecate(string path, string? reason = null)
    {
        Existing(path).Deprecated = reason is null ? "true" : Quote(reason, nameof(reason));
        return this;
    }

    /// <summary>Returns whether a token or group has been added at a path.</summary>
    /// <param name="path">The dot path.</param>
    /// <returns>True when something is at the path; false when nothing is, or the path is not a valid token path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool Contains(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return TokenPath.TryParse(path, out _) && Find(path, create: false, token: null) is not null;
    }

    /// <summary>Writes the document added so far.</summary>
    /// <returns>A new document, read in the lenient mode, with no load error.</returns>
    public TokenDocument Build()
    {
        var text = new StringBuilder("{");
        WriteChildren(root, text, 1);
        text.Append(root.Children.Count == 0 ? "}" : newline + "}").Append(newline);
        return TokenDocument.Load(JsonText.Utf8(text.ToString()));
    }

    private static double Finite(double value) =>
        double.IsNaN(value) || double.IsInfinity(value) ? throw new ArgumentException("A number token's value must be finite; JSON cannot hold NaN or infinity.", nameof(value)) : value;

    private static string Quote(string text, string parameter) =>
        JsonText.QuoteOrNull(text) ?? throw new ArgumentException("The text holds an unpaired surrogate, which JSON text cannot carry.", parameter);

    private TokenDocumentBuilder AddTyped<T>(string path, string type, T value, TypedJson.Node json)
    {
        TypedJson.CheckWritable(value);
        if (json.HasInvalidString)
        {
            throw new ArgumentException("A name in the value holds an unpaired surrogate, which JSON text cannot carry.", nameof(value));
        }

        return Add(path, type, TypedJson.Write(json));
    }

    private TokenDocumentBuilder Add(string path, string? type, string valueJson)
    {
        if (type is { Length: 0 })
        {
            throw new ArgumentException("A token's $type cannot be empty.", nameof(type));
        }

        var quotedType = type is null ? null : Quote(type, nameof(type));
        var entry = Find(path, create: true, token: true)!;
        entry.Type = quotedType;
        entry.Value = valueJson;
        return this;
    }

    private Entry Existing(string path) =>
        Find(path, create: false, token: null) ?? throw new ArgumentException($"Nothing has been added at '{path}'.", nameof(path));

    // The entry at path: created when asked (with missing groups), refused where the format forbids it.
    private Entry? Find(string path, bool create, bool? token)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!TokenPath.TryParse(path, out var parsed))
        {
            throw new ArgumentException($"'{path}' is not a valid token path: names are separated by periods, are not empty, and hold no '{{', '}}' or leading '$' (spec 5.1.1).", nameof(path));
        }

        var group = root;
        var segments = new List<string>();
        foreach (var segment in parsed.Segments)
        {
            segments.Add(segment.ToString());
        }

        for (var i = 0; i < segments.Count; i++)
        {
            var name = segments[i];
            var last = i == segments.Count - 1;
            if (group.IsToken)
            {
                throw new ArgumentException($"'{path}' runs through a token; a token holds no tokens or groups (spec 6.1).", nameof(path));
            }

            if (group.Find(name) is { } existing)
            {
                if (last && token is true)
                {
                    throw new ArgumentException($"'{path}' is already added.", nameof(path));
                }

                if (last && token is false && existing.IsToken)
                {
                    throw new ArgumentException($"'{path}' is a token, not a group.", nameof(path));
                }

                group = existing;
                continue;
            }

            if (!create)
            {
                return null;
            }

            var added = new Entry(name, isToken: last && token is true);
            group.Children.Add(added);
            group.Index[name] = added;
            group = added;
        }

        return group;
    }

    private void WriteChildren(Entry group, StringBuilder text, int depth)
    {
        var first = true;
        void Member(string name, string value)
        {
            text.Append(first ? string.Empty : ",").Append(newline);
            Indent(text, depth);
            text.Append(name).Append(": ").Append(value);
            first = false;
        }

        if (group.Type is { } type)
        {
            Member("\"$type\"", type);
        }

        if (group.Value is { } value)
        {
            Member("\"$value\"", JsonText.Indented(value, newline, Repeat(depth)));
        }

        if (group.Description is { } description)
        {
            Member("\"$description\"", description);
        }

        if (group.Deprecated is { } deprecated)
        {
            Member("\"$deprecated\"", deprecated);
        }

        foreach (var child in group.Children)
        {
            text.Append(first ? string.Empty : ",").Append(newline);
            Indent(text, depth);
            text.Append(Quote(child.Name, "path")).Append(": {");
            WriteChildren(child, text, depth + 1);
            if (child.HasMembers)
            {
                text.Append(newline);
                Indent(text, depth);
            }

            text.Append('}');
            first = false;
        }
    }

    private void Indent(StringBuilder text, int depth)
    {
        for (var i = 0; i < depth; i++)
        {
            text.Append(indent);
        }
    }

    private string Repeat(int depth)
    {
        var text = new StringBuilder();
        Indent(text, depth);
        return text.ToString();
    }

    /// <summary>A group or token added: its name, members and children in the order first added.</summary>
    private sealed class Entry
    {
        public Entry(string name, bool isToken)
        {
            Name = name;
            IsToken = isToken;
        }

        public string Name { get; }

        public bool IsToken { get; }

        public string? Type { get; set; }

        public string? Value { get; set; }

        public string? Description { get; set; }

        public string? Deprecated { get; set; }

        public List<Entry> Children { get; } = [];

        public Dictionary<string, Entry> Index { get; } = new(StringComparer.Ordinal);

        public bool HasMembers => Type is not null || Value is not null || Description is not null || Deprecated is not null || Children.Count > 0;

        public Entry? Find(string name) => Index.TryGetValue(name, out var entry) ? entry : null;
    }
}
