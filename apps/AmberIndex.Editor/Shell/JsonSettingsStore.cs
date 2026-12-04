namespace AmberIndex.Editor.Shell;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

/// <summary>
/// Settings in a JSON file: one object whose members are the keys, each with a string value. A file that is missing,
/// unreadable or not such an object reads as empty (comments and trailing commas are accepted); members that are not
/// strings are ignored and keys the editor does not know are kept. Changes are written on <see cref="Flush"/>, only when
/// there are any, sorted by key; a file that cannot be written is left as it was.
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonWriterOptions WriteOptions = new()
    {
        Indented = true,

        // A person may read or edit the file: paths and names stay as typed, not as \u escapes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly ISettingsFile file;
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);
    private bool changed;

    /// <summary>Reads the settings from the file.</summary>
    public JsonSettingsStore(ISettingsFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        this.file = file;
        Load();
    }

    /// <inheritdoc/>
    public string? Get(string key) => values.GetValueOrDefault(key);

    /// <inheritdoc/>
    public void Set(string key, string? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (value is null)
        {
            changed |= values.Remove(key);
        }
        else if (!values.TryGetValue(key, out var old) || old != value)
        {
            values[key] = value;
            changed = true;
        }
    }

    /// <inheritdoc/>
    public void Flush()
    {
        if (!changed)
        {
            return;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriteOptions))
        {
            writer.WriteStartObject();
            foreach (var pair in values.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                writer.WriteString(pair.Key, pair.Value);
            }

            writer.WriteEndObject();
        }

        try
        {
            file.Write(Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n");
            changed = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience: the editor keeps working with them in memory and tries again on the next flush.
        }
    }

    private void Load()
    {
        string? content;
        try
        {
            content = file.Read();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(content, ReadOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (var member in document.RootElement.EnumerateObject())
            {
                if (member.Value.ValueKind == JsonValueKind.String)
                {
                    values[member.Name] = member.Value.GetString()!;
                }
            }
        }
        catch (JsonException)
        {
            values.Clear();
        }
    }
}
