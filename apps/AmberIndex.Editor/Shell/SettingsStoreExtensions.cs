namespace AmberIndex.Editor.Shell;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

/// <summary>
/// Typed values over an <see cref="ISettingsStore"/>, written in the invariant culture. A value that does not parse reads
/// as missing, so a hand-edited or damaged setting falls back to its default.
/// </summary>
public static class SettingsStoreExtensions
{
    /// <summary>Gets a Boolean, or <see langword="null"/> when missing or not <c>true</c> or <c>false</c>.</summary>
    public static bool? GetBoolean(this ISettingsStore store, string key)
    {
        ArgumentNullException.ThrowIfNull(store);
        return store.Get(key) switch
        {
            "true" => true,
            "false" => false,
            _ => null,
        };
    }

    /// <summary>Sets a Boolean; <see langword="null"/> removes it.</summary>
    public static void SetBoolean(this ISettingsStore store, string key, bool? value)
    {
        ArgumentNullException.ThrowIfNull(store);
        store.Set(key, value switch
        {
            true => "true",
            false => "false",
            null => null,
        });
    }

    /// <summary>Gets a finite number, or <see langword="null"/> when missing, not a number, infinite or NaN.</summary>
    public static double? GetDouble(this ISettingsStore store, string key)
    {
        ArgumentNullException.ThrowIfNull(store);
        return double.TryParse(store.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value
            : null;
    }

    /// <summary>Sets a number (round-trip format); <see langword="null"/> or a value that is not finite removes it.</summary>
    public static void SetDouble(this ISettingsStore store, string key, double? value)
    {
        ArgumentNullException.ThrowIfNull(store);
        store.Set(key, value is { } number && double.IsFinite(number) ? number.ToString("R", CultureInfo.InvariantCulture) : null);
    }

    /// <summary>Gets an integer, or <see langword="null"/> when missing or not an integer.</summary>
    public static int? GetInt32(this ISettingsStore store, string key)
    {
        ArgumentNullException.ThrowIfNull(store);
        return int.TryParse(store.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    /// <summary>Sets an integer; <see langword="null"/> removes it.</summary>
    public static void SetInt32(this ISettingsStore store, string key, int? value)
    {
        ArgumentNullException.ThrowIfNull(store);
        store.Set(key, value?.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Gets a list of strings (stored as a JSON array), or an empty list when missing or damaged.</summary>
    public static IReadOnlyList<string> GetStringList(this ISettingsStore store, string key)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (store.Get(key) is not { } json)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var values = new List<string>(document.RootElement.GetArrayLength());
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    return [];
                }

                values.Add(item.GetString()!);
            }

            return values;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Sets a list of strings (stored as a JSON array); an empty list removes it.</summary>
    public static void SetStringList(this ISettingsStore store, string key, IReadOnlyList<string> values)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            store.Set(key, null);
            return;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var value in values)
            {
                writer.WriteStringValue(value);
            }

            writer.WriteEndArray();
        }

        store.Set(key, Encoding.UTF8.GetString(buffer.WrittenSpan));
    }
}
