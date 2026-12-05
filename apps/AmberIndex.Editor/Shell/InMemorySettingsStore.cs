namespace AmberIndex.Editor.Shell;

using System;
using System.Collections.Generic;

/// <summary>Settings held in memory only, for tests and hosts that keep nothing between runs.</summary>
public sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public string? Get(string key) => values.GetValueOrDefault(key);

    /// <inheritdoc/>
    public void Set(string key, string? value)
    {
        if (value is null)
        {
            values.Remove(key);
        }
        else
        {
            values[key] = value;
        }
    }

    /// <inheritdoc/>
    public void Flush()
    {
    }
}
