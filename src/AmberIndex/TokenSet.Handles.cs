using System;
using System.Collections.Generic;
using AmberIndex.Internal;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <content>Typed handles (design: Requirement 3; public API draft 1.4; object model section 6, handle-state table).</content>
public sealed partial class TokenSet
{
    private readonly HandleColumn<SingleTokenHandle> singles = new();
    private readonly HandleColumn<DoubleTokenHandle> doubles = new();
    private readonly HandleColumn<Int32TokenHandle> int32s = new();
    private readonly HandleColumn<RawTokenHandle> raws = new();

    // The current state's handle-state table, read by every handle with one volatile read of the snapshot.
    internal HandleTable Handles => snapshot.Handles;

    /// <summary>Returns the set's handle reading a <c>number</c> token as a <see cref="float"/>, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and never had a good value.</exception>
    /// <exception cref="FormatException">The number is beyond the finite range of <see cref="float"/>.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public SingleTokenHandle Single(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (layerLock)
        {
            var value = GetSingle(path);
            return singles.Find(path) ?? Publish(singles.Add(path, new SingleTokenHandle(this, path, singles.Count)), value);
        }
    }

    /// <inheritdoc cref="Single(string)"/>
    public SingleTokenHandle Single(TokenPath path) => Single(path.Text);

    /// <summary>Returns the set's handle reading a <c>number</c> token as a <see cref="double"/>, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public DoubleTokenHandle Double(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (layerLock)
        {
            var value = GetDouble(path);
            return doubles.Find(path) ?? Publish(doubles.Add(path, new DoubleTokenHandle(this, path, doubles.Count)), value);
        }
    }

    /// <inheritdoc cref="Double(string)"/>
    public DoubleTokenHandle Double(TokenPath path) => Double(path.Text);

    /// <summary>Returns the set's handle reading a <c>number</c> token as an <see cref="int"/>, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and never had a good value.</exception>
    /// <exception cref="FormatException">The number is not a whole number, or is beyond the range of <see cref="int"/>.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public Int32TokenHandle Int32(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (layerLock)
        {
            var value = GetInt32(path);
            return int32s.Find(path) ?? Publish(int32s.Add(path, new Int32TokenHandle(this, path, int32s.Count)), value);
        }
    }

    /// <inheritdoc cref="Int32(string)"/>
    public Int32TokenHandle Int32(TokenPath path) => Int32(path.Text);

    /// <summary>Returns the set's handle reading a token's value as written where it resolves, for any type, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>color.accent</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public RawTokenHandle Raw(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (layerLock)
        {
            var value = GetRaw(path);
            return raws.Find(path) ?? Publish(raws.Add(path, new RawTokenHandle(this, path, raws.Count)), value);
        }
    }

    /// <inheritdoc cref="Raw(string)"/>
    public RawTokenHandle Raw(TokenPath path) => Raw(path.Text);

    // A new handle joins the current state: the same resolution and generation, one more entry in its column.
    private SingleTokenHandle Publish(SingleTokenHandle handle, float value)
    {
        var current = snapshot;
        snapshot = current.WithHandles(current.Handles.With(singles: Append(current.Handles.Singles, State(current, handle.Path, value))));
        return handle;
    }

    private DoubleTokenHandle Publish(DoubleTokenHandle handle, double value)
    {
        var current = snapshot;
        snapshot = current.WithHandles(current.Handles.With(doubles: Append(current.Handles.Doubles, State(current, handle.Path, value))));
        return handle;
    }

    private Int32TokenHandle Publish(Int32TokenHandle handle, int value)
    {
        var current = snapshot;
        snapshot = current.WithHandles(current.Handles.With(int32s: Append(current.Handles.Int32s, State(current, handle.Path, value))));
        return handle;
    }

    private RawTokenHandle Publish(RawTokenHandle handle, RawTokenValue value)
    {
        var current = snapshot;
        snapshot = current.WithHandles(current.Handles.With(raws: Append(current.Handles.Raws, State(current, handle.Path, value))));
        return handle;
    }

    // Every live handle's state in a newly built snapshot: the value it reads there, or its last good value with an error
    // that Errors lists while it cannot read one (object model section 6; public API draft, handle table).
    private (HandleTable Table, TokenError[] Errors) Refresh(Snapshot built, HandleTable previous)
    {
        var errors = new List<TokenError>();
        var table = new HandleTable(
            Refresh(built, previous.Singles, singles, ReadSingle, "float", errors),
            Refresh(built, previous.Doubles, doubles, ReadDouble, "double", errors),
            Refresh(built, previous.Int32s, int32s, ReadInt32, "int", errors),
            Refresh(built, previous.Raws, raws, ReadRaw, null, errors),
            RefreshTyped(built, previous, errors));
        return (table, errors.ToArray());
    }

    private static TokenHandleState<T>[] Refresh<T, THandle>(
        Snapshot built, TokenHandleState<T>[] previous, HandleColumn<THandle> column, Reader<T> read, string? target, List<TokenError> errors)
        where THandle : TokenHandle<T>
    {
        var states = new TokenHandleState<T>[column.Count];
        for (var i = 0; i < states.Length; i++)
        {
            var path = column[i].Path;
            var token = built.Find(path)?.Token;
            if (token is not null && read(token, out var value))
            {
                states[i] = State(built, path, value, token.IsBroken);
                continue;
            }

            // The handle keeps its last good value; the error says why it cannot read a new one.
            var error = token is null ? Listed(errors, TokenErrorKind.PathNotFound, path, $"No token has the path '{Excerpt.Of(path)}' any more; its handle keeps its last good value until the path returns.")
                : token.Good() is not { } good ? built.ErrorAt(path) ?? previous[i].Error
                : good.Kind != TokenValueKind.Number ? Listed(errors, TokenErrorKind.TypeMismatch, path, $"The token '{Excerpt.Of(path)}' is now of type '{Excerpt.Of(good.Type)}', which its {target} handle cannot read; the handle keeps its last good value.")
                : Listed(errors, TokenErrorKind.ConversionFailed, path, target == "int"
                    ? $"The number at '{Excerpt.Of(path)}' is not a whole number within the range of an int; its handle keeps its last good value."
                    : $"The number at '{Excerpt.Of(path)}' is beyond the range of a float; its handle keeps its last good value.");
            states[i] = new TokenHandleState<T>(previous[i].Value, error, built.Generation);
        }

        return states;
    }

    // One entry per problem, shared by every handle it concerns, so State.Error is the entry Errors holds.
    private static TokenError Listed(List<TokenError> errors, TokenErrorKind kind, string path, string message)
    {
        var error = new TokenError(kind, TokenErrorSeverity.Error, path, message, line: 0, column: 0);
        foreach (var listed in errors)
        {
            if (listed.Equals(error))
            {
                return listed;
            }
        }

        errors.Add(error);
        return error;
    }

    private static TokenHandleState<T> State<T>(Snapshot current, string path, T value) =>
        State(current, path, value, current.Find(path)?.Token?.IsBroken == true);

    // A token in error reads its last good value; its error is the entry Errors holds at its path, or, for a token of a layer
    // resolved from its last good content, that layer's current error.
    private static TokenHandleState<T> State<T>(Snapshot current, string path, T value, bool broken) =>
        new(value, broken ? current.ErrorAt(path) : current.Find(path)?.Token is { } token ? current.StaleError(token.Layer) : null, current.Generation);

    private static TokenHandleState<T>[] Append<T>(TokenHandleState<T>[] states, TokenHandleState<T> added)
    {
        var grown = new TokenHandleState<T>[states.Length + 1];
        Array.Copy(states, grown, states.Length);
        grown[states.Length] = added;
        return grown;
    }

    private delegate bool Reader<T>(ResolvedToken token, out T value);

    private static bool ReadSingle(ResolvedToken token, out float value)
    {
        var read = TryValue(token, out var kind, out _, out value, out _, out _) && kind == TokenValueKind.Number && !float.IsInfinity(value);
        value = read ? value : 0;
        return read;
    }

    private static bool ReadDouble(ResolvedToken token, out double value)
    {
        var read = TryValue(token, out var kind, out value, out _, out _, out _) && kind == TokenValueKind.Number;
        value = read ? value : 0;
        return read;
    }

    private static bool ReadInt32(ResolvedToken token, out int value)
    {
        var read = ReadDouble(token, out var number) && IsInt32(number);
        value = read ? (int)number : 0;
        return read;
    }

    private static bool ReadRaw(ResolvedToken token, out RawTokenValue value) => TryValue(token, out _, out _, out _, out _, out value);

    /// <summary>One handle type's live handles, by slot and by path; changed only under the set's writer lock.</summary>
    private sealed class HandleColumn<THandle>
        where THandle : class
    {
        private readonly List<THandle> bySlot = [];
        private readonly Dictionary<string, THandle> byPath = new(StringComparer.Ordinal);

        public int Count => bySlot.Count;

        public THandle this[int slot] => bySlot[slot];

        public THandle? Find(string path) => byPath.TryGetValue(path, out var handle) ? handle : null;

        // The handles as they are now, for raising events outside the writer lock.
        public THandle[] Snapshot() => bySlot.Count == 0 ? [] : bySlot.ToArray();

        public THandle Add(string path, THandle handle)
        {
            bySlot.Add(handle);
            byPath.Add(path, handle);
            return handle;
        }
    }
}

/// <summary>
/// The state every live handle reads in one state of a <see cref="TokenSet"/>: one column per handle type, indexed by the
/// handle's slot (object model section 6, handle-state table). Immutable; a change publishes a new table.
/// </summary>
internal sealed class HandleTable
{
    // One column per typed handle type (TokenSet.TypedHandles.cs), each a TokenHandleState<T>[], or null while no handle
    // of that type exists.
    public const int TypedColumns = 12;

    public static readonly HandleTable Empty = new([], [], [], [], new Array?[TypedColumns]);

    public HandleTable(
        TokenHandleState<float>[] singles, TokenHandleState<double>[] doubles, TokenHandleState<int>[] int32s, TokenHandleState<RawTokenValue>[] raws,
        Array?[] typed)
    {
        Singles = singles;
        Doubles = doubles;
        Int32s = int32s;
        Raws = raws;
        Typed = typed;
    }

    public TokenHandleState<float>[] Singles { get; }

    public TokenHandleState<double>[] Doubles { get; }

    public TokenHandleState<int>[] Int32s { get; }

    public TokenHandleState<RawTokenValue>[] Raws { get; }

    public Array?[] Typed { get; }

    public HandleTable With(
        TokenHandleState<float>[]? singles = null, TokenHandleState<double>[]? doubles = null,
        TokenHandleState<int>[]? int32s = null, TokenHandleState<RawTokenValue>[]? raws = null, Array?[]? typed = null) =>
        new(singles ?? Singles, doubles ?? Doubles, int32s ?? Int32s, raws ?? Raws, typed ?? Typed);
}
