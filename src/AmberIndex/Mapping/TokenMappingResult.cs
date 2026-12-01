using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace AmberIndex.Mapping;

/// <summary>
/// The members a generated mapper reads for one type (for generated code): each member (as <c>Type.Member</c>) with the
/// token or group name it reads below its group and, for a member that reads a group, that group's shape.
/// </summary>
/// <remarks>
/// Every member of the whole tree has an ordinal: members in order, each followed by the members of its group's shape.
/// Generated mappers pass these ordinals to <see cref="TokenMappingCollector"/>.
/// </remarks>
public sealed class TokenMappingShape
{
    /// <summary>Creates a shape.</summary>
    /// <param name="members">Every mapped member, as <c>Type.Member</c>, in order.</param>
    /// <param name="names">The name each member reads in its group, or <see langword="null"/> for one read from an absolute path.</param>
    /// <param name="alternatives">The name each member reads when its own name is absent (its naming-policy name), or <see langword="null"/>.</param>
    /// <param name="groups">For a member that reads a group as an object, that group's shape; else <see langword="null"/>.</param>
    /// <param name="ignoreCase">Whether names also match ignoring case when neither name is present.</param>
    /// <exception cref="ArgumentNullException">An array is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The arrays differ in length.</exception>
    public TokenMappingShape(string[] members, string?[] names, string?[] alternatives, TokenMappingShape?[] groups, bool ignoreCase)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(alternatives);
        ArgumentNullException.ThrowIfNull(groups);
        if (names.Length != members.Length || alternatives.Length != members.Length || groups.Length != members.Length)
        {
            throw new ArgumentException("A shape needs one name, alternative and group shape per member.", nameof(names));
        }

        Members = Array.AsReadOnly((string[])members.Clone());
        Names = (string?[])names.Clone();
        Alternatives = (string?[])alternatives.Clone();
        Groups = (TokenMappingShape?[])groups.Clone();
        IgnoreCase = ignoreCase;
        var all = new List<string>();
        var ends = new List<int>();
        Flatten(this, all, ends);
        All = Array.AsReadOnly(all.ToArray());
        Ends = ends.ToArray();
    }

    /// <summary>Gets the type's own mapped members, as <c>Type.Member</c>, in order.</summary>
    public ReadOnlyCollection<string> Members { get; }

    internal string?[] Names { get; }

    internal string?[] Alternatives { get; }

    internal TokenMappingShape?[] Groups { get; }

    internal bool IgnoreCase { get; }

    // Every member of the tree by ordinal, and for each the ordinal after its group's members.
    internal ReadOnlyCollection<string> All { get; }

    internal int[] Ends { get; }

    private static void Flatten(TokenMappingShape shape, List<string> all, List<int> ends)
    {
        for (var i = 0; i < shape.Members.Count; i++)
        {
            var own = all.Count;
            all.Add(shape.Members[i]);
            ends.Add(0);
            if (shape.Groups[i] is { } group)
            {
                // A child shape is complete before its parent is created, so this copies, never recurses without end.
                foreach (var name in group.All)
                {
                    all.Add(name);
                }

                foreach (var end in group.Ends)
                {
                    ends.Add(end + own + 1);
                }
            }

            ends[own] = all.Count;
        }
    }
}

/// <summary>
/// The report of mapping tokens into an object: the members read, the members with no token, the tokens no member reads,
/// and the problems. Content problems are reported here, never thrown; <see cref="ThrowIfFailed"/> throws on request.
/// </summary>
public readonly struct TokenMappingResult
{
    private static readonly ReadOnlyCollection<string> NoNames = Array.AsReadOnly(Array.Empty<string>());
    private static readonly ReadOnlyCollection<TokenMappingError> NoErrors = Array.AsReadOnly(Array.Empty<TokenMappingError>());

    private readonly TokenMappingShape? shape;
    private readonly TokenScope scope;
    private readonly List<int>? notApplied;
    private readonly List<string>? unmatchedMembers;
    private readonly List<TokenMappingError>? errors;

    internal TokenMappingResult(TokenMappingShape shape, TokenScope scope, List<int>? notApplied, List<string>? unmatchedMembers, List<TokenMappingError>? errors)
    {
        this.shape = shape;
        this.scope = scope;
        this.notApplied = notApplied;
        this.unmatchedMembers = unmatchedMembers;
        this.errors = errors;
    }

    /// <summary>Gets whether no problem was found (members with no token are not problems).</summary>
    public bool Succeeded => errors is null || errors.Count == 0;

    /// <summary>Gets the members that were read, as <c>Type.Member</c>, nested members after their group's member.</summary>
    /// <remarks>After a live binding applies a change, only the members whose tokens changed.</remarks>
    public IReadOnlyList<string> AppliedMembers
    {
        get
        {
            if (shape is null)
            {
                return NoNames;
            }

            if (notApplied is null)
            {
                return shape.All;
            }

            var applied = new List<string>();
            for (var i = 0; i < shape.All.Count;)
            {
                if (notApplied.Contains(i))
                {
                    i = shape.Ends[i];
                    continue;
                }

                applied.Add(shape.All[i]);
                i++;
            }

            return applied.AsReadOnly();
        }
    }

    /// <summary>
    /// Gets the members that kept their value because their group has no token for them, or because they cannot take one
    /// (read-only, or a null group object the mapper cannot create), as <c>Type.Member</c>.
    /// </summary>
    public IReadOnlyList<string> UnmatchedMembers => unmatchedMembers?.AsReadOnly() ?? NoNames;

    /// <summary>Gets the problems, in member order.</summary>
    public IReadOnlyList<TokenMappingError> Errors => errors?.AsReadOnly() ?? NoErrors;

    /// <summary>Gets the dot paths of the tokens below the base path that no member reads, in listing order, computed when read.</summary>
    public IReadOnlyList<string> UnmatchedTokens
    {
        get
        {
            if (shape is null || !scope.Exists)
            {
                return NoNames;
            }

            var unmatched = new List<string>();
            var picked = new Dictionary<string, int>(StringComparer.Ordinal);
            // Pushed in reverse and popped in order, so the paths come out in listing order (groups in place).
            var open = new Stack<(TokenScope Scope, TokenMappingShape? Shape, string? Path)>();
            open.Push((scope, shape, null));
            while (open.Count > 0)
            {
                var (group, groupShape, path) = open.Pop();
                if (path is not null)
                {
                    unmatched.Add(path);
                    continue;
                }

                picked.Clear();
                if (groupShape is not null)
                {
                    for (var i = 0; i < groupShape.Names.Length; i++)
                    {
                        if (groupShape.Names[i] is { } name
                            && TokenMappingCollector.Resolve(group, name, groupShape.Alternatives[i], groupShape.IgnoreCase, out var found) == 1)
                        {
                            picked[found] = i;
                        }
                    }
                }

                var names = group.GetNames();
                for (var i = names.Count - 1; i >= 0; i--)
                {
                    var name = names[i];
                    var read = picked.TryGetValue(name, out var index);
                    if (group.HasGroup(name))
                    {
                        if (!read || groupShape!.Groups[index] is not null)
                        {
                            open.Push((group.Group(name), read ? groupShape!.Groups[index] : null, null));
                        }
                    }
                    else if (!read)
                    {
                        open.Push((default, null, group.Path.Length == 0 ? name : group.Path + "." + name));
                    }
                }
            }

            return unmatched.AsReadOnly();
        }
    }

    /// <summary>Throws when the mapping found a problem.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Succeeded"/> is false; the message lists the problems.</exception>
    public void ThrowIfFailed()
    {
        if (!Succeeded)
        {
            throw new InvalidOperationException("The tokens did not map: " + string.Join("; ", errors!));
        }
    }
}
