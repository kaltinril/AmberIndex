using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace AmberIndex.Internal.Values;

/// <summary>The read-only, non-empty lists the composite value types hold, and their equality.</summary>
internal static class ValueLists
{
    /// <summary>Copies <paramref name="items"/> into a read-only list, which must not be empty.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="items"/> is empty.</exception>
    public static ReadOnlyCollection<T> CopyNonEmpty<T>(IEnumerable<T> items, string parameterName)
    {
        if (items is null)
        {
            throw new ArgumentNullException(parameterName);
        }

        var copy = new List<T>(items);
        return copy.Count == 0
            ? throw new ArgumentException("The list needs at least one item.", parameterName)
            : new ReadOnlyCollection<T>(copy);
    }

    /// <summary>Returns whether both lists hold equal items in the same order.</summary>
    public static bool SequenceEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
        where T : IEquatable<T>
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!left[i].Equals(right[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns a hash of the items in order, consistent with <see cref="SequenceEqual{T}"/>.</summary>
    public static int GetHashCode<T>(IReadOnlyList<T> items)
    {
        var hash = new HashCode();
        foreach (var item in items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}
