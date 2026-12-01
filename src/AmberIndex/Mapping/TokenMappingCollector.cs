using System;
using System.Collections.Generic;
using System.Globalization;
using AmberIndex.Internal.Numbers;

namespace AmberIndex.Mapping;

/// <summary>
/// The reads and checks of a generated token-to-object mapper, and what it collects while it reads (for generated
/// code): a value type, so a mapping in which every member reads its token allocates nothing for its report.
/// </summary>
/// <remarks>
/// Every method that reads a member reports why it could not, and returns false so that the member keeps its value.
/// <c>ordinal</c> is the member's ordinal in its <see cref="TokenMappingShape"/>, or negative for a dictionary entry.
/// </remarks>
public struct TokenMappingCollector
{
    private readonly TokenSetChangedEventArgs? changes;
    private List<int>? notApplied;
    private List<string>? unmatchedMembers;
    private List<TokenMappingError>? errors;

    /// <summary>Creates a collector that reads only the members whose tokens a change touched (a live binding).</summary>
    /// <param name="changes">The change; <see langword="null"/> reads every member.</param>
    public TokenMappingCollector(TokenSetChangedEventArgs? changes)
    {
        this.changes = changes;
        notApplied = null;
        unmatchedMembers = null;
        errors = null;
    }

    /// <summary>
    /// Finds the token or group a member reads in <paramref name="scope"/>: <paramref name="name"/>, else
    /// <paramref name="alternative"/>, else (when <paramref name="ignoreCase"/>) the one name that matches either ignoring
    /// case. Records a missing member as unmatched, or as an error when <paramref name="required"/>.
    /// </summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="alternative">The member's naming-policy name, or <see langword="null"/>.</param>
    /// <param name="ignoreCase">Whether to match ignoring case when neither name is present.</param>
    /// <param name="required">Whether a missing token is an error.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="found">The name found, else <paramref name="name"/>.</param>
    /// <returns>True when the member should be read from <paramref name="found"/>.</returns>
    public bool Find(TokenScope scope, string name, string? alternative, bool ignoreCase, bool required, int ordinal, string member, out string found)
    {
        var outcome = Resolve(scope, name, alternative, ignoreCase, out found);
        if (changes is not null && !Touches(changes.Changes, scope.Path, found))
        {
            Skip(ordinal);
            return false;
        }

        switch (outcome)
        {
            case 1:
                return true;
            case 2:
                Error(ordinal, TokenMappingErrorKind.Ambiguous, scope, name, member, "More than one token or group matches '" + name + "' ignoring case.");
                return false;
            default:
                if (required)
                {
                    Error(ordinal, TokenMappingErrorKind.MissingRequired, scope, name, member, "The required token is missing.");
                }
                else
                {
                    Unmatched(ordinal, member);
                }

                return false;
        }
    }

    /// <summary>Reads a <c>number</c> token.</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>True when the value was read.</returns>
    public bool ReadNumber(TokenScope scope, string name, int ordinal, string member, out double value)
    {
        value = 0;
        if (!Usable(scope, name, ordinal, member, out var type))
        {
            return false;
        }

        if (scope.TryGetDouble(name, out value))
        {
            return true;
        }

        Mismatch(scope, name, ordinal, member, type, "number");
        return false;
    }

    /// <summary>Reads a typed token, such as a <see cref="TokenDimension"/>.</summary>
    /// <typeparam name="T">The value type: one of the DTCG value types (<see cref="TokenDimension"/> to <see cref="TokenTypography"/>).</typeparam>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>True when the value was read.</returns>
    public bool Read<T>(TokenScope scope, string name, int ordinal, string member, out T value)
        where T : struct
    {
        value = default;
        if (!Usable(scope, name, ordinal, member, out var type))
        {
            return false;
        }

        if (scope.TryGet(name, out value))
        {
            return true;
        }

        Mismatch(scope, name, ordinal, member, type, TypeOf<T>());
        return false;
    }

    /// <summary>Reads a token as written where it resolves, whatever its type.</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>True when the value was read.</returns>
    public bool ReadRaw(TokenScope scope, string name, int ordinal, string member, out RawTokenValue value)
    {
        value = default;
        if (!Usable(scope, name, ordinal, member, out _))
        {
            return false;
        }

        if (scope.TryGetRaw(name, out value))
        {
            return true;
        }

        Failed(scope, name, ordinal, member, "The token has no value.");
        return false;
    }

    /// <summary>Reads a <c>duration</c> token as a <see cref="TimeSpan"/>, rounded to the nearest tick.</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The value.</param>
    /// <returns>True when the value was read and fits a <see cref="TimeSpan"/>.</returns>
    public bool ReadTimeSpan(TokenScope scope, string name, int ordinal, string member, out TimeSpan value)
    {
        value = default;
        if (!Read<TokenDuration>(scope, name, ordinal, member, out var duration))
        {
            return false;
        }

        // Ticks, not TimeSpan.FromMilliseconds: on .NET Framework that rounds to whole milliseconds.
        var milliseconds = duration.Unit == TokenDurationUnit.Seconds ? duration.Value * 1000 : duration.Value;
        var ticks = Math.Round(milliseconds * TimeSpan.TicksPerMillisecond);
        if (ticks >= -9223372036854775808d && ticks < 9223372036854775808d)
        {
            value = new TimeSpan((long)ticks);
            return true;
        }

        Failed(scope, name, ordinal, member, "The duration does not fit a TimeSpan.");
        return false;
    }

    /// <summary>Reads a <c>fontFamily</c> token of one name as that name (a <c>[TokenType("fontFamily")]</c> string member).</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The font name.</param>
    /// <returns>True when the token holds one name.</returns>
    public bool ReadFontName(TokenScope scope, string name, int ordinal, string member, out string value)
    {
        value = string.Empty;
        if (!Read<TokenFontFamily>(scope, name, ordinal, member, out var family))
        {
            return false;
        }

        if (family.Names.Count == 1)
        {
            value = family.Names[0];
            return true;
        }

        Failed(scope, name, ordinal, member, "The font family has " + family.Names.Count.ToString(CultureInfo.InvariantCulture) + " names; a string member takes one.");
        return false;
    }

    /// <summary>Opens the group a member reads as an object.</summary>
    /// <param name="scope">The member's parent group.</param>
    /// <param name="name">The group's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="group">The group.</param>
    /// <returns>False when <paramref name="name"/> is a token, not a group.</returns>
    public bool Group(TokenScope scope, string name, int ordinal, string member, out TokenScope group)
    {
        group = scope.Group(name);
        if (group.Exists)
        {
            return true;
        }

        Failed(scope, name, ordinal, member, "This is a token; the member reads a group.");
        return false;
    }

    /// <summary>Checks that a number is whole and in <c>[min, maxExclusive)</c>, for an integer or enum member; never truncates.</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The number.</param>
    /// <param name="min">The smallest value the member holds.</param>
    /// <param name="maxExclusive">One more than the largest value the member holds.</param>
    /// <param name="type">The member's type, for the message.</param>
    /// <returns>True when the number fits.</returns>
    public bool Whole(TokenScope scope, string name, int ordinal, string member, double value, double min, double maxExclusive, string type)
    {
        if (value >= min && value < maxExclusive && Math.Floor(value) == value)
        {
            return true;
        }

        Failed(scope, name, ordinal, member, Text(value) + " is not a whole number a '" + type + "' holds.");
        return false;
    }

    /// <summary>Checks that a number's magnitude is at most <paramref name="limit"/>, for a <c>float</c> or <c>decimal</c> member.</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="value">The number.</param>
    /// <param name="limit">The largest magnitude the member holds.</param>
    /// <param name="type">The member's type, for the message.</param>
    /// <returns>True when the number fits.</returns>
    public bool Within(TokenScope scope, string name, int ordinal, string member, double value, double limit, string type)
    {
        if (Math.Abs(value) <= limit)
        {
            return true;
        }

        Failed(scope, name, ordinal, member, Text(value) + " is out of the range of a '" + type + "'.");
        return false;
    }

    /// <summary>Records a member whose token does not convert to its type.</summary>
    /// <param name="scope">The member's group.</param>
    /// <param name="name">The token's name.</param>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="message">Why, for a person.</param>
    public void Failed(TokenScope scope, string name, int ordinal, string member, string message) =>
        Error(ordinal, TokenMappingErrorKind.ConversionFailed, scope, name, member, message);

    /// <summary>Records a member that keeps its value although its token may exist: it is read-only, or a null group object the mapper cannot create.</summary>
    /// <param name="ordinal">The member's ordinal.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    public void Unmatched(int ordinal, string member)
    {
        Skip(ordinal);
        (unmatchedMembers ??= []).Add(member);
    }

    /// <summary>Returns the result of the mapping.</summary>
    /// <param name="shape">The mapped type's shape.</param>
    /// <param name="scope">The base group the mapping read.</param>
    /// <returns>The result.</returns>
    public readonly TokenMappingResult ToResult(TokenMappingShape shape, TokenScope scope)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return new(shape, scope, notApplied, unmatchedMembers, errors);
    }

    // 1 found, 2 ambiguous, 0 missing; the same rule decides which tokens a result lists as unmatched.
    internal static int Resolve(TokenScope scope, string name, string? alternative, bool ignoreCase, out string found)
    {
        found = name;
        if (scope.Contains(name))
        {
            return 1;
        }

        if (alternative is not null && scope.Contains(alternative))
        {
            found = alternative;
            return 1;
        }

        if (ignoreCase)
        {
            var count = scope.MatchIgnoringCase(name, out var match);
            if (count == 0 && alternative is not null)
            {
                count = scope.MatchIgnoringCase(alternative, out match);
            }

            if (count == 1)
            {
                found = match!;
                return 1;
            }

            if (count > 1)
            {
                return 2;
            }
        }

        return 0;
    }

    // Whether a change is at the path scopePath.name or below it, compared in place so that nothing is built.
    private static bool Touches(IReadOnlyList<TokenChange> changes, string scopePath, string name)
    {
        var start = scopePath.Length == 0 ? 0 : scopePath.Length + 1;
        for (var i = 0; i < changes.Count; i++)
        {
            var path = changes[i].Path;
            if (path.Length < start + name.Length
                || (start > 0 && (path[scopePath.Length] != '.' || string.CompareOrdinal(path, 0, scopePath, 0, scopePath.Length) != 0))
                || string.CompareOrdinal(path, start, name, 0, name.Length) != 0)
            {
                continue;
            }

            if (path.Length == start + name.Length || path[start + name.Length] == '.')
            {
                return true;
            }
        }

        return false;
    }

    private static string TypeOf<T>()
    {
        var type = typeof(T);
        return type == typeof(TokenDimension) ? "dimension"
            : type == typeof(TokenDuration) ? "duration"
            : type == typeof(TokenColor) ? "color"
            : type == typeof(TokenFontWeight) ? "fontWeight"
            : type == typeof(TokenFontFamily) ? "fontFamily"
            : type == typeof(TokenCubicBezier) ? "cubicBezier"
            : type == typeof(TokenStrokeStyle) ? "strokeStyle"
            : type == typeof(TokenBorder) ? "border"
            : type == typeof(TokenTransition) ? "transition"
            : type == typeof(TokenShadow) ? "shadow"
            : type == typeof(TokenGradient) ? "gradient"
            : type == typeof(TokenTypography) ? "typography"
            : type.Name;
    }

    // A token's number is always finite; a caller's need not be.
    private static string Text(double value) => double.IsNaN(value) || double.IsInfinity(value) ? "The value" : JsonNumber.FormatDouble(value);

    private static string Join(TokenScope scope, string name) => scope.Path.Length == 0 ? name : scope.Path + "." + name;

    // A token in error keeps the member's value (its last good value stays on the member, as on a handle).
    private bool Usable(TokenScope scope, string name, int ordinal, string member, out string? type)
    {
        if (!scope.TryGetToken(name, out type, out _, out var error))
        {
            Failed(scope, name, ordinal, member, "This is a group; the member reads a token.");
            return false;
        }

        if (error is not null)
        {
            Error(ordinal, TokenMappingErrorKind.TokenInError, scope, name, member, error.Message);
            return false;
        }

        return true;
    }

    private void Mismatch(TokenScope scope, string name, int ordinal, string member, string? type, string expected) =>
        Failed(scope, name, ordinal, member, type == expected
            ? "The '" + type + "' token has no typed value (see TokenSet.Errors)."
            : "The token is " + (type is null ? "of no determined type" : "a '" + type + "'") + "; the member reads a '" + expected + "'.");

    private void Error(int ordinal, TokenMappingErrorKind kind, TokenScope scope, string name, string member, string message)
    {
        Skip(ordinal);
        (errors ??= []).Add(new TokenMappingError(kind, Join(scope, name), member, message));
    }

    private void Skip(int ordinal)
    {
        if (ordinal >= 0)
        {
            (notApplied ??= []).Add(ordinal);
        }
    }
}

/// <summary>
/// A live mapping of tokens into an object (for generated <c>Bind</c> methods): after each change to its set it applies
/// the changed tokens again, on the thread that changed the set, until disposed.
/// </summary>
public sealed class TokenBinding : IDisposable
{
    private readonly TokenSet set;
    private readonly Action<TokenSetChangedEventArgs> handler;
    private int disposed;

    /// <summary>Creates a binding and starts listening to <paramref name="set"/>; generated <c>Bind</c> methods create them.</summary>
    /// <param name="set">The token set.</param>
    /// <param name="apply">What to run after each change: applies the members the change touched.</param>
    /// <param name="initial">The result of the first mapping.</param>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> or <paramref name="apply"/> is <see langword="null"/>.</exception>
    public TokenBinding(TokenSet set, Func<TokenSetChangedEventArgs, TokenMappingResult> apply, TokenMappingResult initial)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(apply);
        this.set = set;
        Initial = initial;
        Last = initial;
        handler = e => Last = apply(e);
        set.Changed += handler;
    }

    /// <summary>Gets the result of the first mapping.</summary>
    public TokenMappingResult Initial { get; }

    /// <summary>Gets the result of the latest mapping: the first, or the one after the latest change (only the members it touched).</summary>
    public TokenMappingResult Last { get; private set; }

    /// <summary>Stops applying changes.</summary>
    public void Dispose()
    {
        if (System.Threading.Interlocked.Exchange(ref disposed, 1) == 0)
        {
            set.Changed -= handler;
        }
    }
}
