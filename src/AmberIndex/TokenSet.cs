using System;
using System.Collections.Generic;
using System.Threading;
using AmberIndex.Reading;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <summary>
/// An ordered stack of token documents (override layers), merged as the DTCG Resolver Module 2025.10 merges sources: in
/// order, the most recent occurrence of a path wins, the merged result behaves as one document, and aliases,
/// <c>$ref</c> pointers and <c>$extends</c> resolve only after the merge. Tokens are read by dot path.
/// </summary>
/// <remarks>
/// Every read sees one whole state of the set and is safe from any thread, also while another thread adds a layer.
/// The set merges each document as it was when <see cref="AddLayer(TokenDocument)"/> added it.
/// </remarks>
public sealed class TokenSet
{
    private const string NumberType = "number";

    private readonly object layerLock = new();
    private volatile Snapshot snapshot = Snapshot.Empty;

    /// <summary>Gets the documents in the stack, in order: a later one overrides an earlier one.</summary>
    public IReadOnlyList<TokenDocument> Layers => snapshot.Documents;

    /// <summary>
    /// Gets every problem in the set: each layer's load errors (<see cref="TokenDocument.Errors"/>) and what resolving
    /// the merged layers finds (types, aliases, pointers, <c>$extends</c>), ordered by layer, then line and column. Each
    /// names its <see cref="TokenError.LayerIndex"/> and <see cref="TokenError.Document"/>; its line and column count in
    /// that document. Empty when there are none.
    /// </summary>
    public IReadOnlyList<TokenError> Errors => snapshot.Errors;

    /// <summary>Adds a document on top of the stack, so it overrides every layer below it.</summary>
    /// <param name="document">The document; one that could not be read adds its error and no tokens.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is already a layer of this set.</exception>
    public void AddLayer(TokenDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        lock (layerLock)
        {
            var current = snapshot.Documents;
            foreach (var layer in current)
            {
                if (ReferenceEquals(layer, document))
                {
                    throw new ArgumentException("The document is already a layer of this token set.", nameof(document));
                }
            }

            var documents = new TokenDocument[current.Length + 1];
            Array.Copy(current, documents, current.Length);
            documents[current.Length] = document;
            snapshot = Snapshot.Build(documents);
        }
    }

    /// <summary>Reads a <c>number</c> token's value as a <see cref="double"/>.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and has no value.</exception>
    public double GetDouble(string path) => Number(path);

    /// <summary>Tries to read a <c>number</c> token's value as a <see cref="double"/>.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value, or 0 when the method returns false.</param>
    /// <returns>False when no token has the path, or it is not a <c>number</c>, or it is in error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetDouble(string path, out double value)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (snapshot.Find(path)?.Token is { IsBroken: false, Kind: TokenValueKind.Number } token)
        {
            value = token.Number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Reads a <c>number</c> token's value as a <see cref="float"/>, rounded to the nearest one.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and has no value.</exception>
    /// <exception cref="FormatException">The number is beyond the finite range of <see cref="float"/>.</exception>
    public float GetSingle(string path)
    {
        var single = (float)Number(path);
        return float.IsInfinity(single)
            ? throw new FormatException($"The number '{path}' is beyond the range of a float; read it with GetDouble.")
            : single;
    }

    /// <summary>Tries to read a <c>number</c> token's value as a <see cref="float"/>, rounded to the nearest one.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value, or 0 when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>number</c>, it is in error, or it is beyond <see cref="float"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetSingle(string path, out float value)
    {
        if (TryGetDouble(path, out var number) && !float.IsInfinity((float)number))
        {
            value = (float)number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Reads a <c>number</c> token's value as an <see cref="int"/>; never truncates.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and has no value.</exception>
    /// <exception cref="FormatException">The number is not a whole number, or is beyond the range of <see cref="int"/>.</exception>
    public int GetInt32(string path)
    {
        var number = Number(path);
        return IsInt32(number)
            ? (int)number
            : throw new FormatException($"The number '{path}' is not a whole number within the range of an int; read it with GetDouble.");
    }

    /// <summary>Tries to read a <c>number</c> token's value as an <see cref="int"/>; never truncates.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value, or 0 when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>number</c>, it is in error, or it is no whole <see cref="int"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetInt32(string path, out int value)
    {
        if (TryGetDouble(path, out var number) && IsInt32(number))
        {
            value = (int)number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Reads a token's value as written where it resolves, for any type: the end of its alias chain, or the place a
    /// <c>$ref</c> points to (spec 7.2.2, 7.3), with the token's type.
    /// </summary>
    /// <param name="path">The dot path, such as <c>color.accent.$root</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is in error and has no value.</exception>
    public RawTokenValue GetRaw(string path)
    {
        var current = snapshot;
        var token = current.Token(path);
        return token is { IsBroken: false, Value: { } value } ? value : throw current.InError(path, token);
    }

    /// <summary>Tries to read a token's value as written where it resolves, for any type.</summary>
    /// <param name="path">The dot path, such as <c>color.accent.$root</c>.</param>
    /// <param name="value">The value, or the default when the method returns false.</param>
    /// <returns>False when no token has the path, or it is in error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetRaw(string path, out RawTokenValue value)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (snapshot.Find(path)?.Token is { IsBroken: false, Value: { } raw })
        {
            value = raw;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Lists every token and group of the merged layers, for a picker or an editor's tree: each group before what it holds,
    /// in document order (the first layer's order, then the paths later layers add; an extending group's own members before
    /// those it inherits). The root group is not listed.
    /// </summary>
    public IReadOnlyList<TokenInfo> GetTokens() => snapshot.Listing;

    /// <summary>Lists the tokens whose determined type is <paramref name="type"/>, compared ordinally; groups are not listed.</summary>
    /// <param name="type">The type as written, such as <c>number</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<TokenInfo> GetTokens(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var found = new List<TokenInfo>();
        foreach (var info in snapshot.Listing)
        {
            if (!info.IsGroup && string.Equals(info.Type, type, StringComparison.Ordinal))
            {
                found.Add(info);
            }
        }

        return found.AsReadOnly();
    }

    private double Number(string path)
    {
        var current = snapshot;
        var token = current.Token(path);
        if (token.Type is { } type && type != NumberType)
        {
            throw new InvalidOperationException($"The token '{path}' has the type '{type}', not number.");
        }

        return token is { IsBroken: false, Kind: TokenValueKind.Number } ? token.Number : throw current.InError(path, token);
    }

    private static bool IsInt32(double number) =>
        number >= int.MinValue && number <= int.MaxValue && Math.Floor(number) == number;

    /// <summary>One state of the set: its layers, what resolving them found, and the listing, built on first use.</summary>
    private sealed class Snapshot
    {
        public static readonly Snapshot Empty = new([], TokenResolver.Resolve(Array.Empty<ResolveLayer>()), []);

        private readonly ResolvedTokens resolved;
        private IReadOnlyList<TokenInfo>? listing;

        private Snapshot(TokenDocument[] documents, ResolvedTokens resolved, IReadOnlyList<TokenError> errors)
        {
            Documents = documents;
            this.resolved = resolved;
            Errors = errors;
        }

        public TokenDocument[] Documents { get; }

        public IReadOnlyList<TokenError> Errors { get; }

        public IReadOnlyList<TokenInfo> Listing
        {
            get
            {
                if (Volatile.Read(ref listing) is { } built)
                {
                    return built;
                }

                built = BuildListing();
                Volatile.Write(ref listing, built);
                return built;
            }
        }

        public static Snapshot Build(TokenDocument[] documents)
        {
            var layers = new ResolveLayer[documents.Length];
            var loadErrors = new IReadOnlyList<TokenError>[documents.Length];
            for (var i = 0; i < documents.Length; i++)
            {
                layers[i] = documents[i].ToLayer(out loadErrors[i]);
            }

            var resolved = TokenResolver.Resolve(layers);
            var errors = new List<TokenError>();
            for (var i = 0; i < documents.Length; i++)
            {
                // A layer's load errors, then its resolution findings, ordered by position; at one position, load errors first.
                var layerErrors = new List<TokenError>();
                foreach (var error in loadErrors[i])
                {
                    layerErrors.Add(error.InLayer(documents[i], i));
                }

                foreach (var error in resolved.LayerErrors[i])
                {
                    layerErrors.Add(error.InLayer(documents[i], i));
                }

                errors.AddRange(StableByPosition(layerErrors));
            }

            return new Snapshot(documents, resolved, errors.AsReadOnly());
        }

        // What a dot path names, found name by name over slices of the path: nothing is allocated, and a long group name is
        // never copied into a key. An empty name finds nothing (spec 5.1.1).
        public EffectiveEntry? Find(string path)
        {
            var group = resolved.Root;
            var start = 0;
            while (group is not null)
            {
                var end = path.IndexOf('.', start);
                var name = end < 0 ? path.AsSpan(start) : path.AsSpan(start, end - start);
                if (name.Length == 0 || group.Find(name) is not { } entry)
                {
                    return null;
                }

                if (end < 0)
                {
                    return entry;
                }

                group = entry.Group;
                start = end + 1;
            }

            return null;
        }

        public ResolvedToken Token(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            var entry = Find(path);
            if (entry?.Token is { } token)
            {
                return token;
            }

            if (entry?.Group is { } group)
            {
                var root = group.Find("$root")?.Token is not null
                    ? $" Its root token is '{path}.$root' (spec 6.2)."
                    : string.Empty;
                throw new KeyNotFoundException($"'{path}' is a group, not a token.{root}");
            }

            throw new KeyNotFoundException($"No token has the path '{path}'.");
        }

        // A token in error: the exception names the error reported at its path, which says why it has no value.
        public InvalidOperationException InError(string path, ResolvedToken token)
        {
            foreach (var error in Errors)
            {
                if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
                {
                    return new InvalidOperationException($"The token '{path}' has no value: {error.Kind}: {error.Message}");
                }
            }

            return new InvalidOperationException(token.Type is null
                ? $"The token '{path}' has no value: its type cannot be determined."
                : $"The token '{path}' has no value: it is in error.");
        }

        private static List<TokenError> StableByPosition(List<TokenError> errors)
        {
            var order = new int[errors.Count];
            for (var i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) =>
            {
                var x = errors[a];
                var y = errors[b];
                var compared = x.Line.CompareTo(y.Line);
                compared = compared != 0 ? compared : x.Column.CompareTo(y.Column);
                return compared != 0 ? compared : a.CompareTo(b);
            });

            var sorted = new List<TokenError>(order.Length);
            foreach (var i in order)
            {
                sorted.Add(errors[i]);
            }

            return sorted;
        }

        // Every group and token of the merged view, each group before what it holds (the order resolution collected the
        // tokens in). No path is built here; each entry builds its own when read.
        private IReadOnlyList<TokenInfo> BuildListing()
        {
            var list = new List<TokenInfo>();
            if (resolved.Root is not { } root)
            {
                return list.AsReadOnly();
            }

            // Groups an error names, found by walking each error's path, so no group's path is built to compare.
            var groupsInError = new HashSet<EffectiveGroup>();
            foreach (var error in Errors)
            {
                if (error.Severity == TokenErrorSeverity.Error && error.Path is { } path && Find(path)?.Group is { } named)
                {
                    groupsInError.Add(named);
                }
            }

            var open = new List<(EffectiveGroup Group, int Next)> { (root, 0) };
            while (open.Count > 0)
            {
                var (group, next) = open[open.Count - 1];
                if (next == group.Children.Count)
                {
                    open.RemoveAt(open.Count - 1);
                    continue;
                }

                open[open.Count - 1] = (group, next + 1);
                var entry = group.Children[next];
                if (entry.Group is { } child)
                {
                    var (deprecated, reason) = Deprecation(null, child);
                    list.Add(new TokenInfo(
                        child, child.Type?.Member.Text, child.Description?.Member.Text, deprecated, reason,
                        Raw(child.Extensions), child.Layer, isInherited: child.Local is null, groupsInError.Contains(child)));
                    open.Add((child, 0));
                }
                else if (entry.Token is { } token)
                {
                    var node = token.Node;
                    var (deprecated, reason) = Deprecation(node.DeprecatedMember, group);
                    list.Add(new TokenInfo(
                        token, token.Type, token.Kind, node.Description, deprecated, reason,
                        node.Extensions, token.Layer, token.IsInherited, token.IsBroken));
                }
            }

            return list.AsReadOnly();
        }

        private static RawTokenValue? Raw(LayerMember? member) => member is { } written ? written.Node.Raw(written.Member) : null;

        // Spec 5.2.4, 6.3.1: the nearest valid $deprecated, the token's own first, then each group up the merged view, so a
        // group's flag reaches what it holds and a child's own false overrides it.
        private static (bool Deprecated, string? Reason) Deprecation(Member? own, EffectiveGroup? group)
        {
            if (Decide(own) is { } decided)
            {
                return decided;
            }

            for (; group is not null; group = group.Parent)
            {
                if (Decide(group.Deprecated?.Member) is { } inherited)
                {
                    return inherited;
                }
            }

            return (false, null);
        }

        private static (bool, string?)? Decide(Member? member) => member?.ValueKind switch
        {
            RawValueKind.True => (true, null),
            RawValueKind.False => (false, null),
            RawValueKind.String => (true, member.Text),
            _ => null,
        };
    }
}
