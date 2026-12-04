using System;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <summary>
/// Reads a token's or group's own members from the document's text, where the set's listing gives only what it resolves
/// (a token's type may come from its group or its alias).
/// </summary>
internal static class WrittenJson
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Parses the document's current text leniently, as the reader's default does; null when it is not JSON.</summary>
    public static JsonDocument? Parse(TokenDocument document)
    {
        return Parse(document.ToUtf8Bytes());
    }

    /// <summary>Parses a document's text leniently, as the reader's default does; null when it is not JSON.</summary>
    public static JsonDocument? Parse(byte[] text)
    {
        ReadOnlyMemory<byte> utf8 = text;
        if (utf8.Span.StartsWith("﻿"u8))
        {
            utf8 = utf8[3..];
        }

        try
        {
            return JsonDocument.Parse(utf8, Lenient);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Finds the object written at a dot path; a name never holds a dot.</summary>
    public static bool TryFind(JsonElement root, string path, out JsonElement element)
    {
        element = root;
        foreach (var name in path.Split('.'))
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return false;
            }
        }

        return element.ValueKind == JsonValueKind.Object;
    }

    /// <summary>Returns a string member the object itself writes, or null.</summary>
    public static string? OwnString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
