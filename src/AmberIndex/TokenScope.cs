using System;
using System.Collections.Generic;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <summary>
/// One group of a <see cref="TokenSet"/> as one state of the set holds it, looked up by name: its child groups, its
/// token names and each token's type, kind and error, without building each token's dot path. Generated
/// token-to-class mappers read its values through <see cref="Mapping.TokenMappingCollector"/>, so populating an object
/// allocates nothing. Every call on one scope sees the same state.
/// </summary>
/// <remarks>Get one from <see cref="TokenSet.Scope(string)"/>; <c>default</c> is a scope that does not exist.</remarks>
public readonly struct TokenScope
{
    private readonly object? snapshot;
    private readonly EffectiveGroup? group;
    private readonly string? path;

    internal TokenScope(object? snapshot, EffectiveGroup? group, string path)
    {
        this.snapshot = snapshot;
        this.group = group;
        this.path = path;
    }

    /// <summary>Gets whether the group exists in the state the scope reads.</summary>
    public bool Exists => group is not null;

    /// <summary>Gets the group's dot path; empty for the root group.</summary>
    public string Path => path ?? string.Empty;

    /// <summary>Returns the child group <paramref name="name"/>; a scope that does not exist when there is none.</summary>
    /// <param name="name">The child group's name.</param>
    /// <returns>The child scope.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public TokenScope Group(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var child = group?.Find(name)?.Group;
        return new TokenScope(snapshot, child, child is null ? string.Empty : Join(name));
    }

    /// <summary>Returns whether a token named <paramref name="name"/> is in the group, with what it resolves to and whether it is in error.</summary>
    /// <param name="name">The token's name.</param>
    /// <param name="type">The token's determined type, or <see langword="null"/> when none could be determined.</param>
    /// <param name="kind">What a read of the token returns: its typed kind, or <see cref="TokenValueKind.Raw"/>.</param>
    /// <param name="error">The error at the token when it is in error (its reads return its last good value), else <see langword="null"/>.</param>
    /// <returns>False when the group has no token of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGetToken(string name, out string? type, out TokenValueKind kind, out TokenError? error)
    {
        ArgumentNullException.ThrowIfNull(name);
        type = null;
        kind = default;
        error = null;
        if (Token(name) is not { } token)
        {
            return false;
        }

        type = token.Type;
        kind = token.Kind;
        if (token.IsBroken)
        {
            error = TokenSet.ErrorAt(snapshot!, Join(name));
        }

        return true;
    }

    /// <summary>Tries to read a <c>number</c> token of the group; see <see cref="TokenSet.TryGetDouble(string, out double)"/>.</summary>
    /// <param name="name">The token's name.</param>
    /// <param name="value">The value, or 0 when the method returns false.</param>
    /// <returns>False when there is no such token, it is not a <c>number</c>, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal bool TryGetDouble(string name, out double value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Token(name) is { } token && TokenSet.TryRead(token, out var kind, out var number, out _, out _) && kind == TokenValueKind.Number)
        {
            value = number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Tries to read a <c>number</c> token of the group as a <see cref="float"/>, rounded once from its written number;
    /// see <see cref="TokenSet.TryGetSingle(string, out float)"/>.
    /// </summary>
    /// <param name="name">The token's name.</param>
    /// <param name="value">The value, or 0 when the method returns false.</param>
    /// <returns>False when there is no such token, it is not a <c>number</c>, it is in error and never had a good value, or it is beyond <see cref="float"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal bool TryGetSingle(string name, out float value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Token(name) is { } token && TokenSet.TryReadSingle(token, out var single))
        {
            value = single;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Tries to read a token of the group as written where it resolves; see <see cref="TokenSet.TryGetRaw(string, out RawTokenValue)"/>.</summary>
    /// <param name="name">The token's name.</param>
    /// <param name="value">The value, or the default when the method returns false.</param>
    /// <returns>False when there is no such token, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal bool TryGetRaw(string name, out RawTokenValue value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Token(name) is { } token && TokenSet.TryRead(token, out _, out _, out _, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Tries to read a typed token of the group, such as a <see cref="TokenDimension"/> or a <see cref="TokenShadow"/>.</summary>
    /// <typeparam name="T">The value type: one of the DTCG value types (<see cref="TokenDimension"/> to <see cref="TokenTypography"/>).</typeparam>
    /// <param name="name">The token's name.</param>
    /// <param name="value">The value (its last good value while in error), or the default when the method returns false.</param>
    /// <returns>False when there is no such token, it is not of <typeparamref name="T"/>'s type, or it has no value of it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <remarks>A hit unboxes a value the set boxed once, so it allocates nothing.</remarks>
    internal bool TryGet<T>(string name, out T value)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Token(name) is { } token && TokenSet.TryRead(token, out _, out _, out var typed, out _) && typed is T found)
        {
            value = found;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Lists the names of the group's tokens and child groups, in listing order.</summary>
    /// <returns>The names, tokens and groups alike; empty when the scope does not exist.</returns>
    public IReadOnlyList<string> GetNames()
    {
        if (group is null)
        {
            return [];
        }

        var names = new List<string>(group.Children.Count);
        foreach (var child in group.Children)
        {
            if (child.Token is not null || child.Group is not null)
            {
                names.Add(child.Name);
            }
        }

        return names.AsReadOnly();
    }

    /// <summary>Returns whether a child group named <paramref name="name"/> is in the group.</summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the group has a child group of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool HasGroup(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return group?.Find(name)?.Group is not null;
    }

    /// <summary>
    /// Counts the group's tokens and child groups whose name equals <paramref name="name"/> ignoring case (ordinal), for a
    /// case-insensitive match; spec 5.1.1 names are case-sensitive, so two may differ only in case.
    /// </summary>
    /// <param name="name">The name to match.</param>
    /// <param name="match">The first name that matches, in listing order, or <see langword="null"/>.</param>
    /// <returns>How many names match.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal int MatchIgnoringCase(string name, out string? match)
    {
        ArgumentNullException.ThrowIfNull(name);
        match = null;
        var count = 0;
        if (group is null)
        {
            return 0;
        }

        foreach (var child in group.Children)
        {
            if ((child.Token is not null || child.Group is not null) && string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                match ??= child.Name;
                count++;
            }
        }

        return count;
    }

    internal bool Contains(string name) => group?.Find(name) is { } child && (child.Token is not null || child.Group is not null);

    private ResolvedToken? Token(string name) => group?.Find(name)?.Token;

    // The dot path of a member of this group.
    internal string Join(string name) => Path.Length == 0 ? name : Path + "." + name;
}
