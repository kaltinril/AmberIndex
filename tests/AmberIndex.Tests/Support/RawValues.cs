using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace AmberIndex.Tests.Support;

/// <summary>
/// Builds <see cref="RawTokenValue"/>s the way the reader will, before the reader exists: a view over a
/// slice of a whole token file, so the value's bytes sit between other bytes of the file.
/// </summary>
internal static class RawValues
{
    private static readonly JsonReaderOptions LenientReader = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonDocumentOptions LenientDocument = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Returns <paramref name="valueJson"/> as the <c>$value</c> of a token of <paramref name="type"/> in a small file.</summary>
    public static RawTokenValue InFile(string valueJson, string? type)
    {
        var prefix = "{\"t\": {\"$type\": \"" + type + "\", \"$value\": ";
        var source = Encoding.UTF8.GetBytes(prefix + valueJson + "}}");
        var start = Encoding.UTF8.GetByteCount(prefix);
        return new RawTokenValue(source, start, Encoding.UTF8.GetByteCount(valueJson), type);
    }

    /// <summary>
    /// Returns every token's <c>$value</c> in an embedded fixture, in document order, with its dot path and its
    /// own or group-inherited <c>$type</c>. Spans come from <see cref="Utf8JsonReader"/> offsets; types from a
    /// <see cref="JsonDocument"/> walk. Aliases are not followed.
    /// </summary>
    public static IReadOnlyList<FixtureValue> FromFixture(string name)
    {
        var source = Fixture.ReadBytes(name);

        // Neither Utf8JsonReader nor JsonDocument over bytes skips a UTF-8 BOM, so both start past it.
        var bom = BomLength(source);
        var types = TypesByPath(source.AsMemory(bom));
        var values = new List<FixtureValue>();
        var names = new List<string>();
        var reader = new Utf8JsonReader(source.AsSpan(bom), LenientReader);
        reader.Read();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (names.Count > 0)
                {
                    names.RemoveAt(names.Count - 1);
                }

                continue;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                continue;
            }

            var member = reader.GetString()!;
            reader.Read();
            if (member == "$value")
            {
                var start = checked((int)reader.TokenStartIndex);
                reader.Skip();
                var length = checked((int)reader.BytesConsumed) - start;
                start += bom;
                var path = string.Join(".", names);
                types.TryGetValue(path, out var type);
                values.Add(new FixtureValue(path, type, new RawTokenValue(source, start, length, type)));
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                names.Add(member);
            }
            else
            {
                reader.Skip();
            }
        }

        return values;
    }

    /// <summary>Returns 3 when <paramref name="source"/> starts with a UTF-8 byte order mark, otherwise 0.</summary>
    public static int BomLength(byte[] source) =>
        source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;

    private static Dictionary<string, string?> TypesByPath(ReadOnlyMemory<byte> source)
    {
        var types = new Dictionary<string, string?>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(source, LenientDocument);
        Walk(document.RootElement, string.Empty, null, types);
        return types;
    }

    private static void Walk(JsonElement node, string path, string? inherited, Dictionary<string, string?> types)
    {
        var type = node.TryGetProperty("$type", out var own) && own.ValueKind == JsonValueKind.String ? own.GetString() : inherited;
        if (node.TryGetProperty("$value", out _))
        {
            types[path] = type;
            return;
        }

        foreach (var member in node.EnumerateObject())
        {
            if (!member.Name.StartsWith("$", StringComparison.Ordinal) && member.Value.ValueKind == JsonValueKind.Object)
            {
                Walk(member.Value, path.Length == 0 ? member.Name : path + "." + member.Name, type, types);
            }
        }
    }
}

/// <summary>One token's <c>$value</c> from a fixture.</summary>
internal sealed class FixtureValue
{
    public FixtureValue(string path, string? type, RawTokenValue raw)
    {
        Path = path;
        Type = type;
        Raw = raw;
    }

    /// <summary>The token's dot path.</summary>
    public string Path { get; }

    /// <summary>The token's own or group-inherited <c>$type</c>; null when neither exists.</summary>
    public string? Type { get; }

    /// <summary>The exact bytes of the token's <c>$value</c>.</summary>
    public RawTokenValue Raw { get; }

    public override string ToString() => Path;
}
