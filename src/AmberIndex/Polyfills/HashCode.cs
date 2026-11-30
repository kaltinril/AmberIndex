// T01.4.4 polyfill: System.HashCode (.NET Core 2.1 / netstandard2.1) for the netstandard2.0 build,
// internal and in the BCL namespace so GetHashCode overrides read the same on every target. It is
// xxHash32 with a per-process random seed, the algorithm the BCL uses (dotnet/runtime, MIT). Like
// the BCL, values change from process to process: nothing may depend on hash values or hash order.
#if !NET

using System.Collections.Generic;
using System.ComponentModel;

namespace System;

/// <summary>Combines the hash codes of several values into one.</summary>
internal struct HashCode
{
    private const uint Prime1 = 2654435761U;
    private const uint Prime2 = 2246822519U;
    private const uint Prime3 = 3266489917U;
    private const uint Prime4 = 668265263U;
    private const uint Prime5 = 374761393U;

    private static readonly uint Seed = GenerateSeed();

    private uint _v1;
    private uint _v2;
    private uint _v3;
    private uint _v4;
    private uint _queue1;
    private uint _queue2;
    private uint _queue3;
    private uint _length;

    /// <summary>Returns the hash code of one value.</summary>
    public static int Combine<T1>(T1 value1)
    {
        var hash = new HashCode();
        hash.Add(value1);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of two values.</summary>
    public static int Combine<T1, T2>(T1 value1, T2 value2)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of three values.</summary>
    public static int Combine<T1, T2, T3>(T1 value1, T2 value2, T3 value3)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        hash.Add(value3);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of four values.</summary>
    public static int Combine<T1, T2, T3, T4>(T1 value1, T2 value2, T3 value3, T4 value4)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        hash.Add(value3);
        hash.Add(value4);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of five values.</summary>
    public static int Combine<T1, T2, T3, T4, T5>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        hash.Add(value3);
        hash.Add(value4);
        hash.Add(value5);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of six values.</summary>
    public static int Combine<T1, T2, T3, T4, T5, T6>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5, T6 value6)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        hash.Add(value3);
        hash.Add(value4);
        hash.Add(value5);
        hash.Add(value6);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of seven values.</summary>
    public static int Combine<T1, T2, T3, T4, T5, T6, T7>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5, T6 value6, T7 value7)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        hash.Add(value3);
        hash.Add(value4);
        hash.Add(value5);
        hash.Add(value6);
        hash.Add(value7);
        return hash.ToHashCode();
    }

    /// <summary>Combines the hash codes of eight values.</summary>
    public static int Combine<T1, T2, T3, T4, T5, T6, T7, T8>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5, T6 value6, T7 value7, T8 value8)
    {
        var hash = new HashCode();
        hash.Add(value1);
        hash.Add(value2);
        hash.Add(value3);
        hash.Add(value4);
        hash.Add(value5);
        hash.Add(value6);
        hash.Add(value7);
        hash.Add(value8);
        return hash.ToHashCode();
    }

    /// <summary>Adds one value's hash code to the running hash.</summary>
    public void Add<T>(T value) => AddHash(value?.GetHashCode() ?? 0);

    /// <summary>Adds one value's hash code, computed by <paramref name="comparer"/>, to the running hash.</summary>
    public void Add<T>(T value, IEqualityComparer<T>? comparer) =>
        AddHash(value is null ? 0 : (comparer?.GetHashCode(value) ?? value.GetHashCode()));

    /// <summary>Returns the final hash code after all values were added.</summary>
    public readonly int ToHashCode()
    {
        unchecked
        {
            var length = _length;
            var position = length % 4;
            var hash = length < 4 ? Seed + Prime5 : RotateLeft(_v1, 1) + RotateLeft(_v2, 7) + RotateLeft(_v3, 12) + RotateLeft(_v4, 18);
            hash += length * 4;

            if (position > 0)
            {
                hash = QueueRound(hash, _queue1);
                if (position > 1)
                {
                    hash = QueueRound(hash, _queue2);
                    if (position > 2)
                    {
                        hash = QueueRound(hash, _queue3);
                    }
                }
            }

            hash ^= hash >> 15;
            hash *= Prime2;
            hash ^= hash >> 13;
            hash *= Prime3;
            hash ^= hash >> 16;
            return (int)hash;
        }
    }

#pragma warning disable CS0809 // Obsolete member overrides non-obsolete member: matches the BCL type.
    /// <summary>Not supported; use <see cref="ToHashCode"/>.</summary>
    [Obsolete("HashCode is a mutable struct and should not be compared with other HashCodes. Use ToHashCode to retrieve the computed hash code.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override readonly int GetHashCode() => throw new NotSupportedException("HashCode.GetHashCode is not supported; use ToHashCode.");

    /// <summary>Not supported; HashCode values are not comparable.</summary>
    [Obsolete("HashCode is a mutable struct and should not be compared with other HashCodes.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override readonly bool Equals(object? obj) => throw new NotSupportedException("HashCode.Equals is not supported.");
#pragma warning restore CS0809

    private void AddHash(int value)
    {
        unchecked
        {
            var val = (uint)value;
            var previousLength = _length++;
            switch (previousLength % 4)
            {
                case 0:
                    _queue1 = val;
                    break;
                case 1:
                    _queue2 = val;
                    break;
                case 2:
                    _queue3 = val;
                    break;
                default:
                    if (previousLength == 3)
                    {
                        _v1 = Seed + Prime1 + Prime2;
                        _v2 = Seed + Prime2;
                        _v3 = Seed;
                        _v4 = Seed - Prime1;
                    }

                    _v1 = Round(_v1, _queue1);
                    _v2 = Round(_v2, _queue2);
                    _v3 = Round(_v3, _queue3);
                    _v4 = Round(_v4, val);
                    break;
            }
        }
    }

    private static uint Round(uint hash, uint input) => unchecked(RotateLeft(hash + (input * Prime2), 13) * Prime1);

    private static uint QueueRound(uint hash, uint queuedValue) => unchecked(RotateLeft(hash + (queuedValue * Prime3), 17) * Prime4);

    private static uint RotateLeft(uint value, int offset) => (value << offset) | (value >> (32 - offset));

    private static uint GenerateSeed() => BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
}

#endif
