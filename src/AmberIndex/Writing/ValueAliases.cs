using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>
/// Finds every curly-brace alias written inside an object or array <c>$value</c>, for the writer's dangling-alias
/// checks: every string that reads as an alias, whatever the token's type and whatever else is wrong with the value.
/// </summary>
/// <remarks>
/// Wider than the references resolution records, which a composite type's parser lists only when the rest of the value
/// parses (F02.4), so an alias in a value with another problem, or in a type the library keeps raw, is still seen. It can
/// also see a braced string where matrix A18 says no alias counts (inside a dimension object, say); the writer treats
/// that one as an alias too, so no edit leaves a string that reads as a dangling alias. One reader pass, linear in the
/// value.
/// </remarks>
internal static class ValueAliases
{
    /// <summary>Adds the target of every alias inside <paramref name="value"/> to <paramref name="targets"/>, in source order.</summary>
    public static void Collect(byte[] source, Member value, List<TokenPath> targets)
    {
        if (value.ValueKind is not (RawValueKind.Object or RawValueKind.Array))
        {
            return;
        }

        var reader = new Utf8JsonReader(
            source.AsSpan(value.ValueSpan.Start, value.ValueSpan.Length),
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = DocumentReader.MaxDepth });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.String)
                {
                    continue;
                }

                var raw = reader.ValueSpan;
                if (!reader.ValueIsEscaped && (raw.Length < 2 || raw[0] != (byte)'{' || raw[raw.Length - 1] != (byte)'}'))
                {
                    continue;
                }

                if (TryGetString(ref reader, out var text) && AliasSyntax.Parse(text, out var target, out _) == CurlyReferenceKind.Reference)
                {
                    targets.Add(target);
                }
            }
        }
        catch (JsonException)
        {
            // The document read this value already; nothing past what it accepted is an alias.
        }
    }

    // An escaped unpaired surrogate has no string form, and such a string is no alias.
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
