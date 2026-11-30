using System;
using System.Collections.Generic;

namespace AmberIndex.Resolving;

/// <summary>
/// The children of one group by name, looked up by a string or by a slice of a dot path, so a query walks a path one name
/// at a time without building a substring or a full-path key (T02.8.3; a full-path map would copy every ancestor's name
/// into every key, T13.2.4). Ordinal, case-sensitive, identical on every target.
/// </summary>
internal sealed class NameTable<T>
    where T : class
{
    private int[] buckets = new int[4];
    private Entry[] entries = new Entry[4];
    private int count;

    public int Count => count;

    public T? Find(string name) => Find(name.AsSpan());

    public T? Find(ReadOnlySpan<char> name)
    {
        var hash = Hash(name);
        for (var i = buckets[hash & (buckets.Length - 1)] - 1; i >= 0; i = entries[i].Next)
        {
            if (entries[i].Hash == hash && name.SequenceEqual(entries[i].Key.AsSpan()))
            {
                return entries[i].Value;
            }
        }

        return null;
    }

    /// <summary>Adds a name not yet in the table, or replaces the value of one that is.</summary>
    public void Set(string name, T value)
    {
        var hash = Hash(name.AsSpan());
        for (var i = buckets[hash & (buckets.Length - 1)] - 1; i >= 0; i = entries[i].Next)
        {
            if (entries[i].Hash == hash && string.Equals(entries[i].Key, name, StringComparison.Ordinal))
            {
                entries[i].Value = value;
                return;
            }
        }

        if (count == entries.Length)
        {
            Grow();
        }

        var bucket = hash & (buckets.Length - 1);
        entries[count] = new Entry { Key = name, Hash = hash, Value = value, Next = buckets[bucket] - 1 };
        buckets[bucket] = count + 1;
        count++;
    }

    // FNV-1a over the UTF-16 code units: deterministic, and the same for a string and for a slice holding the same text.
    private static int Hash(ReadOnlySpan<char> name)
    {
        var hash = 2166136261u;
        foreach (var c in name)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return (int)(hash & 0x7FFFFFFF);
    }

    private void Grow()
    {
        var size = entries.Length * 2;
        Array.Resize(ref entries, size);
        buckets = new int[size];
        for (var i = 0; i < count; i++)
        {
            var bucket = entries[i].Hash & (size - 1);
            entries[i].Next = buckets[bucket] - 1;
            buckets[bucket] = i + 1;
        }
    }

    private struct Entry
    {
        public string Key;
        public int Hash;
        public T Value;
        public int Next;
    }
}
