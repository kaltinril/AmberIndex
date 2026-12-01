using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Internal.Values;
using AmberIndex.Reading;
using AmberIndex.Resolving;

namespace AmberIndex.Writing;

/// <summary>A reference string written in a document: its span (quotes included) and its decoded text.</summary>
internal readonly struct ReferenceText
{
    public ReferenceText(TextSpan span, string text, bool isPointer)
    {
        Span = span;
        Text = text;
        IsPointer = isPointer;
    }

    /// <summary>Gets the JSON string's span in the document's source, quotes included.</summary>
    public TextSpan Span { get; }

    /// <summary>Gets the decoded string: a curly-brace alias, or a <c>#/</c> JSON Pointer.</summary>
    public string Text { get; }

    public bool IsPointer { get; }
}

/// <summary>
/// Finds the references written inside an object or array <c>$value</c>, for the writer's dangling-reference checks and
/// for renames: curly-brace aliases where the token's type reads one, and <c>$ref</c> pointers anywhere.
/// </summary>
/// <remarks>
/// <para>
/// Aliases follow matrix A18 by type. A composite type (<c>strokeStyle</c>, <c>border</c>, <c>transition</c>,
/// <c>shadow</c>, <c>gradient</c>, <c>typography</c>) reads an alias only at the positions its parser allows one, which the
/// parser reports whatever else is wrong with the value, unlike resolution, which records them only when the references
/// are the value's one problem. Another official type reads none inside an object or array value. A type the library
/// keeps raw (a non-standard or unknown type, or none) reads every wholly braced string as an alias, since nothing says
/// where its aliases may stand.
/// </para>
/// <para>
/// A <c>{"$ref": "..."}</c> object with that one member stands for its target at any position (matrix A07, A18), so
/// pointers are found everywhere. One reader pass plus, for a composite, one parse: linear in the value.
/// </para>
/// </remarks>
internal static class ValueAliases
{
    private const string RefMember = "$ref";

    /// <summary>
    /// Adds the target of every alias inside <paramref name="value"/>, a member of <paramref name="token"/> typed
    /// <paramref name="type"/>, to <paramref name="aliases"/>, and every pointer string to <paramref name="pointers"/>
    /// when it is given, in source order.
    /// </summary>
    public static void Collect(ObjectNode token, Member value, string? type, List<TokenPath> aliases, List<string>? pointers)
    {
        var sites = new List<ReferenceText>();
        CollectSites(token, value, type, sites, pointers is not null);
        foreach (var site in sites)
        {
            if (site.IsPointer)
            {
                pointers!.Add(site.Text);
            }
            else if (AliasSyntax.Parse(site.Text, out var target, out _) == CurlyReferenceKind.Reference)
            {
                aliases.Add(target);
            }
        }
    }

    /// <summary>
    /// Adds every reference string inside <paramref name="value"/>, a member of <paramref name="token"/> typed
    /// <paramref name="type"/>, to <paramref name="sites"/> with its span: the aliases the type reads (each a well-formed
    /// alias) and, when <paramref name="pointers"/> is set, every <c>{"$ref"}</c> pointer.
    /// </summary>
    public static void CollectSites(ObjectNode token, Member value, string? type, List<ReferenceText> sites, bool pointers = true)
    {
        if (value.ValueKind is not (RawValueKind.Object or RawValueKind.Array))
        {
            return;
        }

        var raw = token.Raw(value);
        var offset = value.ValueSpan.Start;
        var anyBraced = type is null || !TypeDetermination.IsDefined(type);
        if (!anyBraced)
        {
            foreach (var position in TokenValueParsers.ReferencePositions(raw, type!))
            {
                if (position.Syntax == ValueReferenceSyntax.Curly)
                {
                    var reader = new Utf8JsonReader(raw.Utf8.Span.Slice(position.Start, position.Length));
                    if (reader.Read() && TryGetString(ref reader, out var text) && AliasSyntax.Parse(text, out _, out _) == CurlyReferenceKind.Reference)
                    {
                        sites.Add(new ReferenceText(new TextSpan(offset + position.Start, position.Length), text, isPointer: false));
                    }
                }
            }
        }

        if (anyBraced || pointers)
        {
            Scan(raw.Utf8.Span, offset, anyBraced, pointers, sites);
        }
    }

    private static void Scan(ReadOnlySpan<byte> utf8, int offset, bool aliases, bool pointers, List<ReferenceText> sites)
    {
        var reader = new Utf8JsonReader(
            utf8,
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = DocumentReader.MaxDepth });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.StartObject && pointers && TryReadRefObject(reader, offset, out var pointer))
                {
                    sites.Add(pointer);
                }
                else if (reader.TokenType == JsonTokenType.String && aliases && IsBraced(ref reader)
                    && TryGetString(ref reader, out var text) && AliasSyntax.Parse(text, out _, out _) == CurlyReferenceKind.Reference)
                {
                    sites.Add(new ReferenceText(new TextSpan(offset + (int)reader.TokenStartIndex, reader.ValueSpan.Length + 2), text, isPointer: false));
                }
            }
        }
        catch (JsonException)
        {
            // The document read this value already; nothing past what it accepted is a reference.
        }
    }

    // An object whose one member is a string $ref; read from a copy, so the caller's reader enters the object as usual.
    private static bool TryReadRefObject(Utf8JsonReader probe, int offset, out ReferenceText pointer)
    {
        pointer = default;
        if (!(probe.Read() && probe.TokenType == JsonTokenType.PropertyName && probe.ValueTextEquals(RefMember)
            && probe.Read() && probe.TokenType == JsonTokenType.String && TryGetString(ref probe, out var text)))
        {
            return false;
        }

        var span = new TextSpan(offset + (int)probe.TokenStartIndex, probe.ValueSpan.Length + 2);
        if (!(probe.Read() && probe.TokenType == JsonTokenType.EndObject))
        {
            return false;
        }

        pointer = new ReferenceText(span, text, isPointer: true);
        return true;
    }

    private static bool IsBraced(ref Utf8JsonReader reader)
    {
        var raw = reader.ValueSpan;
        return reader.ValueIsEscaped || (raw.Length >= 2 && raw[0] == (byte)'{' && raw[raw.Length - 1] == (byte)'}');
    }

    // An escaped unpaired surrogate has no string form, and such a string is no reference.
    private static bool TryGetString(ref Utf8JsonReader reader, out string text)
    {
        try
        {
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
