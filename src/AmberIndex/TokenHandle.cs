using System;
using System.Diagnostics.CodeAnalysis;

namespace AmberIndex;

/// <summary>
/// A cached reference to one token path in a <see cref="TokenSet"/>: it reads the set's current state, so it updates in
/// place, and keeps its last good value while the token is in error.
/// </summary>
/// <typeparam name="T">The type the value is read as.</typeparam>
/// <remarks>
/// Get one from <see cref="TokenSet.Single(string)"/>, <see cref="TokenSet.Double(string)"/>,
/// <see cref="TokenSet.Int32(string)"/>, <see cref="TokenSet.Raw(string)"/> or a typed handle method such as
/// <see cref="TokenSet.Dimension(string)"/>; a set has one handle per path and type.
/// Reading <see cref="Value"/> or <see cref="State"/> takes no lock and allocates nothing, so it suits a per-frame read,
/// from any thread.
/// </remarks>
public abstract class TokenHandle<T>
{
    // Only AmberIndex derives: one sealed subclass per value type, so a read never boxes (public API draft 1.4).
    private protected TokenHandle(TokenSet owner, string path, int slot)
    {
        Owner = owner;
        Path = path;
        Slot = slot;
    }

    /// <summary>Gets the dot path the handle reads.</summary>
    public string Path { get; }

    /// <summary>
    /// Gets the value, whether it is in error, the error and the state's generation, all read from one state of the set,
    /// so they always agree.
    /// </summary>
    public abstract TokenHandleState<T> State { get; }

    /// <summary>Gets the current value, or the last good one while the token is in error; the same as <c>State.Value</c>.</summary>
    public T Value => State.Value;

    /// <summary>Occurs when the value changes, with the old and the new value, on the thread that changed the set.</summary>
    public event Action<T, T>? Changed;

    internal TokenSet Owner { get; }

    // The handle's place in its type's column of the set's handle-state table.
    internal int Slot { get; }

    internal void OnChanged(T old, T now) => Changed?.Invoke(old, now);
}

/// <summary>What a <see cref="TokenHandle{T}"/> reads, all from one state of its set.</summary>
/// <typeparam name="T">The type the value is read as.</typeparam>
public readonly struct TokenHandleState<T>
{
    internal TokenHandleState(T value, TokenError? error, int generation)
    {
        Value = value;
        Error = error;
        Generation = generation;
    }

    /// <summary>Gets the value, or the last good one while <see cref="IsInError"/>.</summary>
    public T Value { get; }

    /// <summary>Gets whether the token is in error, so <see cref="Value"/> is its last good value.</summary>
    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsInError => Error is not null;

    /// <summary>Gets the error, the same entry <see cref="TokenSet.Errors"/> holds; null when not in error.</summary>
    public TokenError? Error { get; }

    /// <summary>Gets the generation of the set's state this was read from; it grows with every change to the set.</summary>
    public int Generation { get; }
}

/// <summary>A handle reading a <c>number</c> token as a <see cref="float"/>.</summary>
public sealed class SingleTokenHandle : TokenHandle<float>
{
    internal SingleTokenHandle(TokenSet owner, string path, int slot)
        : base(owner, path, slot)
    {
    }

    /// <inheritdoc/>
    public override TokenHandleState<float> State => Owner.Handles.Singles[Slot];
}

/// <summary>A handle reading a <c>number</c> token as a <see cref="double"/>.</summary>
public sealed class DoubleTokenHandle : TokenHandle<double>
{
    internal DoubleTokenHandle(TokenSet owner, string path, int slot)
        : base(owner, path, slot)
    {
    }

    /// <inheritdoc/>
    public override TokenHandleState<double> State => Owner.Handles.Doubles[Slot];
}

/// <summary>A handle reading a <c>number</c> token as an <see cref="int"/>; it never truncates.</summary>
public sealed class Int32TokenHandle : TokenHandle<int>
{
    internal Int32TokenHandle(TokenSet owner, string path, int slot)
        : base(owner, path, slot)
    {
    }

    /// <inheritdoc/>
    public override TokenHandleState<int> State => Owner.Handles.Int32s[Slot];
}

/// <summary>
/// A handle reading a token of an official type resolved to a typed value (<see cref="TokenDimension"/>,
/// <see cref="TokenColor"/>, <see cref="TokenShadow"/> and the rest), from <see cref="TokenSet.Dimension(string)"/> and the
/// other typed handle methods. Reading it unboxes a value the set boxed once, so it allocates nothing.
/// </summary>
/// <typeparam name="T">The value type the token's type resolves to.</typeparam>
public sealed class TypedTokenHandle<T> : TokenHandle<T>
    where T : struct, IEquatable<T>
{
    internal TypedTokenHandle(TokenSet owner, string path, int slot, int column)
        : base(owner, path, slot)
    {
        Column = column;
    }

    /// <inheritdoc/>
    public override TokenHandleState<T> State => ((TokenHandleState<T>[])Owner.Handles.Typed[Column]!)[Slot];

    // The handle's type column in the set's handle-state table.
    internal int Column { get; }
}

/// <summary>A handle reading a token's value as written where it resolves, for any type.</summary>
public sealed class RawTokenHandle : TokenHandle<RawTokenValue>
{
    internal RawTokenHandle(TokenSet owner, string path, int slot)
        : base(owner, path, slot)
    {
    }

    /// <inheritdoc/>
    public override TokenHandleState<RawTokenValue> State => Owner.Handles.Raws[Slot];
}
