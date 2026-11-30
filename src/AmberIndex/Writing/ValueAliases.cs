using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Internal.Values;
using AmberIndex.Reading;
using AmberIndex.Resolving;

namespace AmberIndex.Writing;

/// <summary>
/// Finds the references written inside an object or array <c>$value</c>, for the writer's dangling-reference checks:
/// curly-brace aliases where the token's type reads one, and <c>$ref</c> pointers anywhere.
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
        if (value.ValueKind is not (RawValueKind.Object or RawValueKind.Array))
        {
            return;
        }

        var raw = token.Raw(value);
        var anyBraced = type is null || !TypeDetermination.IsDefined(type);
        if (!anyBraced)
        {
            foreach (var position in TokenValueParsers.ReferencePositions(raw, type!))
            {
                if (position.Syntax == ValueReferenceSyntax.Curly)
                {
                    var reader = new Utf8JsonReader(raw.Utf8.Span.Slice(position.Start, position.Length));
                    if (reader.Read() && TryGetString(ref reader, out var text) && AliasSyntax.Parse(text, out var target, out _) == CurlyReferenceKind.Reference)
                    {
                        aliases.Add(target);
                    }
                }
            }
        }

        if (anyBraced || pointers is not null)
        {
            Scan(raw.Utf8.Span, anyBraced ? aliases : null, pointers);
        }
    }

    private static void Scan(ReadOnlySpan<byte> utf8, List<TokenPath>? aliases, List<string>? pointers)
    {
        var reader = new Utf8JsonReader(
            utf8,
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = DocumentReader.MaxDepth });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.StartObject && pointers is not null && TryReadRefObject(reader, out var pointer))
                {
                    pointers.Add(pointer);
                }
                else if (reader.TokenType == JsonTokenType.String && aliases is not null && IsBraced(ref reader)
                    && TryGetString(ref reader, out var text) && AliasSyntax.Parse(text, out var target, out _) == CurlyReferenceKind.Reference)
                {
                    aliases.Add(target);
                }
            }
        }
        catch (JsonException)
        {
            // The document read this value already; nothing past what it accepted is a reference.
        }
    }

    // An object whose one member is a string $ref; read from a copy, so the caller's reader enters the object as usual.
    private static bool TryReadRefObject(Utf8JsonReader probe, out string pointer)
    {
        pointer = string.Empty;
        return probe.Read() && probe.TokenType == JsonTokenType.PropertyName && probe.ValueTextEquals(RefMember)
            && probe.Read() && probe.TokenType == JsonTokenType.String && TryGetString(ref probe, out pointer)
            && probe.Read() && probe.TokenType == JsonTokenType.EndObject;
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
