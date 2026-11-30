using System;
using System.Collections.Generic;

namespace AmberIndex.Resolving;

/// <summary>
/// The children of one group by name, looked up by a string or by a slice of a dot path, so a query walks a path one name
/// at a time without building a substring or a full-path key (T02.8.3; a full-path map would copy every ancestor's name
/// into every key, T13.2.4). Ordinal and case-sensitive on every target.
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

    // How many entries share the bucket a name hashes to, the entries a lookup of it may walk; a diagnostic for tests, so
    // the lookup path itself writes nothing and concurrent readers share no written memory.
    internal int ChainLength(string name)
    {
        var length = 0;
        for (var i = buckets[Hash(name.AsSpan()) & (buckets.Length - 1)] - 1; i >= 0; i = entries[i].Next)
        {
            length++;
        }

        return length;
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

    // Names come from untrusted files, so the hash is randomized per process and its low bits, which pick the bucket,
    // depend on every bit (QA on PR #39, S1): names built to collide in an unseeded hash would make every lookup linear.
    // The same for a string and for a slice holding the same text.
#if NET
    private static int Hash(ReadOnlySpan<char> name) => string.GetHashCode(name, StringComparison.Ordinal) & 0x7FFFFFFF;
#else
    private static readonly uint Seed = (uint)Guid.NewGuid().GetHashCode();

    // FNV-1a from a random offset, then MurmurHash3's fmix32 finalizer, which mixes the high bits into the low ones.
    private static int Hash(ReadOnlySpan<char> name)
    {
        var hash = 2166136261u ^ Seed;
        foreach (var c in name)
        {
            hash = (hash ^ c) * 16777619u;
        }

        hash ^= hash >> 16;
        hash *= 0x85EBCA6Bu;
        hash ^= hash >> 13;
        hash *= 0xC2B2AE35u;
        hash ^= hash >> 16;
        return (int)(hash & 0x7FFFFFFF);
    }
#endif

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
