using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using AmberIndex.Internal;
using AmberIndex.Internal.Numbers;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenDocument
{
    private const string NumberType = "number";

    /// <summary>Sets a <c>number</c> token's value, replacing only the text of its <c>$value</c>.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value, written as the shortest text that reads back as the same <see cref="double"/>.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token
    /// has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path is written more than once
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when the token is not a <c>number</c> token or takes its value
    /// from a <c>$ref</c> pointer (<see cref="TokenErrorKind.TypeMismatch"/>), when it would have no type after the edit
    /// (<see cref="TokenErrorKind.MissingType"/>), when its value is an alias or a <c>$ref</c> object that gives no type
    /// (the kind of the error the reference chain stops at, such as <see cref="TokenErrorKind.CircularAlias"/>,
    /// <see cref="TokenErrorKind.MissingAliasTarget"/>, <see cref="TokenErrorKind.MissingPointerTarget"/> or
    /// <see cref="TokenErrorKind.MissingType"/>), when <paramref name="value"/> is NaN or an infinity
    /// (<see cref="TokenErrorKind.NumberOutOfRange"/>), or, with the document's own load error, when the document could
    /// not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// The number is written in invariant culture, laid out like JavaScript's <c>Number.prototype.toString</c>: plain
    /// digits from 1e-6 up to 1e21 (<c>0.35</c>, <c>140</c>), otherwise an exponent (<c>1e+21</c>, <c>1e-7</c>), and
    /// <c>-0</c> as <c>0</c>. The text is the same on every target framework.
    /// </para>
    /// <para>
    /// The token must be a <c>number</c> token both now and after the edit. Now, its type is its own <c>$type</c>, else,
    /// when its value is an alias or a <c>$ref</c> to a whole token, that token's type, else the nearest group's (spec
    /// 5.2.2).
    /// After the edit its value is a literal, so its type is its own <c>$type</c>, else the nearest group's.
    /// </para>
    /// <para>
    /// When the current text reads as the same <see cref="double"/> as the new text, bit for bit (<c>1.50</c> and
    /// <c>1.5</c>, but not <c>-0</c> and <c>0</c>), the edit is applied without changing any text, so
    /// <see cref="Version"/> stays the same.
    /// </para>
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetValue(string path, double value)
    {
        ArgumentNullException.ThrowIfNull(path);
        JsonNumber.TryFormatDoubleUtf8(value, out var text);
        return SetNumber(path, text, integer: false);
    }

    /// <summary>
    /// Sets a <c>number</c> token's value, replacing only the text of its <c>$value</c>, with the shortest text that reads
    /// back as the same <see cref="float"/>: <c>0.1f</c> is written <c>0.1</c>, not the digits of the nearest
    /// <see cref="double"/>.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, double)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Layout, typing and the unchanged-value rule are those of <see cref="SetValue(string, double)"/>, applied to the text
    /// this overload writes: <c>0.1</c> stays as it is, and <c>0.10000000149011612</c> becomes <c>0.1</c>.
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetValue(string path, float value)
    {
        ArgumentNullException.ThrowIfNull(path);
        JsonNumber.TryFormatSingleUtf8(value, out var text);
        return SetNumber(path, text, integer: false);
    }

    /// <summary>Sets a <c>number</c> token's value to an integer, written as plain decimal digits (<c>-2147483648</c>).</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, double)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>Typing and the unchanged-value rule are those of <see cref="SetValue(string, long)"/>.<para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para></remarks>
    public TokenEditResult SetValue(string path, int value) => SetValue(path, (long)value);

    /// <summary>Sets a <c>number</c> token's value to an integer, written as plain decimal digits, every digit kept.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, double)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Typing is that of <see cref="SetValue(string, double)"/>. When the current text is a plain integer, it is
    /// unchanged only when its digits are the new digits, so <c>9007199254740992</c> becomes <c>9007199254740993</c> even
    /// though both read as the same <see cref="double"/>; other number text (<c>1e3</c>, <c>-0</c> aside) follows the
    /// <see cref="SetValue(string, double)"/> rule.
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetValue(string path, long value)
    {
        ArgumentNullException.ThrowIfNull(path);
        return SetNumber(path, JsonNumber.FormatInt64Utf8(value), integer: true);
    }

    /// <summary>
    /// Sets a <c>number</c> token's value to an unsigned integer, written as plain decimal digits, every digit kept
    /// (<c>18446744073709551615</c>). Without it a <see cref="ulong"/> argument would bind the <see cref="float"/> overload.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, double)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>Typing and the unchanged-value rule are those of <see cref="SetValue(string, long)"/>.<para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para></remarks>
    public TokenEditResult SetValue(string path, ulong value)
    {
        ArgumentNullException.ThrowIfNull(path);
        return SetNumber(path, JsonText.Utf8(value.ToString(CultureInfo.InvariantCulture)), integer: true);
    }

    /// <summary>
    /// Replaces one span of the current text and applies the result as the next version, or refuses it with the document
    /// unchanged. <paramref name="span"/> must come from version <paramref name="expectedVersion"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The document is no longer at <paramref name="expectedVersion"/>, so the span may point at other text. That is a bug
    /// in the calling code, never a content problem, so it throws rather than being refused.
    /// </exception>
    internal TokenEditResult ReplaceText(int expectedVersion, TextSpan span, byte[] replacement)
    {
        using (EnterEdit())
        {
            var current = state;
            if (current.Version != expectedVersion)
            {
                throw new InvalidOperationException("The span was taken from another version of the document.");
            }

            return Apply(null, current, [new Splice(span, replacement)], verify: null);
        }
    }

    private TokenEditResult SetNumber(string path, byte[]? text, bool integer)
    {
        using (EnterEdit())
        {
            var current = state;
            var refusal = FindValue(current, path, out var token, out var value)
                ?? CheckValueType(current, path, token!, value!, NumberType);
            if (refusal is not null)
            {
                return TokenEditResult.Refused(refusal);
            }

            var span = value!.ValueSpan;
            if (text is null)
            {
                return Refuse(current, TokenErrorKind.NumberOutOfRange, path, $"A number set on '{Excerpt.Of(path)}' cannot be NaN or infinite, which JSON cannot represent.", span.Start);
            }

            if (value.ValueKind == RawValueKind.Number && IsUnchanged(current.Source.AsSpan(span.Start, span.Length), text, integer))
            {
                return TokenEditResult.Success;
            }

            // A number over anything but a number can change how the token, and its copies inherited through $extends in
            // this or another layer, are typed and checked (an alias or $ref gave it its target's type; a value that was no
            // number left it in error), which can break a reference to it or add an error, so the document, or the set's
            // layers merged, are resolved and the tokens paired by path, as for SetRawValue. A number over a number changes
            // neither and never resolves (a slider moved every frame).
            if (value.ValueKind != RawValueKind.Number)
            {
                return Apply(path, current, [new Splice(span, text)], views => VerifyValueEdit(views, path, span.Start), resolves: true);
            }

            var applied = Apply(path, current, [new Splice(span, text)], verify: null);
            if (applied.Applied && editApplied)
            {
                editNumberPath = path;
            }

            return applied;
        }
    }

    // Finds the $value member of the token at path, or the reason no edit can address it.
    private static TokenError? FindValue(DocumentState current, string path, out ObjectNode? token, out Member? value)
    {
        value = null;
        if (FindObject(current, path, out token) is { } refusal)
        {
            return refusal;
        }

        if (token!.Kind == NodeKind.Group)
        {
            return PathNotFound(path, $"The path '{Excerpt.Of(path)}' names a group; only a token has a value.");
        }

        if (token.Kind == NodeKind.Reference)
        {
            return Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{Excerpt.Of(path)}' takes its value from a $ref pointer; only a $value can be set.", token.Span.Start);
        }

        value = token.ValueMember!;
        if (value.Supersedes is not null)
        {
            return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The token '{Excerpt.Of(path)}' has more than one $value, so the edit cannot tell which to change.", value.KeySpan.Start);
        }

        return null;
    }

    // The token must be a number token before the edit and after it, typed as type determination types it in the merged
    // view. Before: its own $type, else its reference target's, else the nearest group's (spec 5.2.2, matrix A05). After:
    // its value is a literal, so its own $type, else the nearest group's after $extends (spec 6.7.3, matrix A12).
    private TokenError? CheckValueType(DocumentState current, string path, ObjectNode token, Member value, string type)
    {
        var offset = value.ValueSpan.Start;

        // A token's own $type decides before and after the edit alike, so the document is not resolved for it.
        if (token.TypeMember is { } own)
        {
            return own.Text is null
                ? Refusal(current, TokenErrorKind.MissingType, path, $"The $type of '{Excerpt.Of(path)}' is not a string, so the token has no type for {Noun(type)}.", offset)
                : own.Text != type ? NotOfType(current, path, offset, type) : null;
        }

        // A literal value (no alias, no $ref object) with no $extends above it is typed by the written tree alone, so the common
        // group-typed edit, such as a slider moved every frame, does not resolve the document, which can cost far more
        // than the edit (a large $extends merge). Through an $extends the merge decides (spec 6.4.2, 6.7.3).
        if (value.Text is null && value.ValueKind != RawValueKind.Object && WrittenGroupType(current, token, out var written))
        {
            if (written is null)
            {
                return Refusal(current, TokenErrorKind.MissingType, path, $"Neither '{Excerpt.Of(path)}' nor a group above it has a $type, so {Noun(type)} set on it would have no type.", offset);
            }

            if (written.Text is null)
            {
                return Refusal(current, TokenErrorKind.MissingType, path, $"The $type that applies to '{Excerpt.Of(path)}' is not a string, so the token has no type for {Noun(type)}.", offset);
            }

            return written.Text != type ? NotOfType(current, path, offset, type) : null;
        }

        // In a token set the merged layers type the token: a group's $type may come from another layer (D-05).
        var resolved = new CheckViews(this, current, current).Before;
        if (!resolved.TryGet(path, out var now))
        {
            return new TokenError(TokenErrorKind.PathNotFound, TokenErrorSeverity.Error, path, $"No token has the path '{Excerpt.Of(path)}'.", line: 0, column: 0);
        }

        var literalType = now.NearestGroupType()?.Member;
        if (literalType is null)
        {
            return Refusal(current, TokenErrorKind.MissingType, path, $"Neither '{Excerpt.Of(path)}' nor a group above it has a $type, so {Noun(type)} set on it would have no type.", offset);
        }

        if (literalType.Text is null)
        {
            return Refusal(current, TokenErrorKind.MissingType, path, $"The $type that applies to '{Excerpt.Of(path)}' is not a string, so the token has no type for {Noun(type)}.", offset);
        }

        if (literalType.Text != type)
        {
            return NotOfType(current, path, offset, type);
        }

        if (value.Text is null && value.ValueKind != RawValueKind.Object)
        {
            return null;
        }

        // The current value may be an alias or a $ref object (matrix A05), whose target's type is the token's type now.
        if (now.Type is null)
        {
            var cause = now.BrokenBy!;
            foreach (var error in resolved.Errors)
            {
                if (error.Path == cause.Path && error.Severity == TokenErrorSeverity.Error && error.Kind != TokenErrorKind.DependsOnBrokenToken)
                {
                    return Refusal(current, error.Kind, path, $"The token '{Excerpt.Of(path)}' takes its type from its reference, which gives none: {error.Message}", offset);
                }
            }

            return Refusal(current, TokenErrorKind.MissingType, path, $"The token '{Excerpt.Of(path)}' takes its type from its reference, and '{Excerpt.Of(cause.Path)}' has no type.", offset);
        }

        return now.Type != type ? NotOfType(current, path, offset, type) : null;
    }

    // The $type of the nearest group above token, read from the written groups of the document, or of every layer of its
    // token set (a group's properties are later-layer-wins, D-05), without resolving; null when none has one. False when
    // the merge may decide instead: the parent's own $type always applies, but past it a group without $type takes one
    // inherited by path from the group its ancestor extends (spec 6.4.2), so any $extends on the path, in any layer, leaves
    // the type to resolution.
    private bool WrittenGroupType(DocumentState current, ObjectNode token, out Member? type)
    {
        var names = new List<string>();
        for (var node = token.Parent; node?.Holder is { } holder; node = node.Parent)
        {
            names.Add(holder.Name);
        }

        names.Reverse();
        var types = new Member?[names.Count + 1];
        var extends = false;
        var (layers, index) = SetLayers();
        for (var i = 0; i < (layers?.Length ?? 1); i++)
        {
            var node = layers is null || i == index ? current.Root : layers[i].Root;
            for (var depth = 0; node is not null && depth <= names.Count; depth++)
            {
                types[depth] = node.TypeMember ?? types[depth];
                extends |= node.ExtendsMember is not null;
                node = depth < names.Count ? node.FindChild(names[depth]) : null;
            }
        }

        type = types[names.Count];
        if (type is not null)
        {
            return true;
        }

        if (extends)
        {
            return false;
        }

        for (var depth = names.Count - 1; depth >= 0 && type is null; depth--)
        {
            type = types[depth];
        }

        return true;
    }

    private static TokenError NotOfType(DocumentState current, string path, int offset, string type) =>
        Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{Excerpt.Of(path)}' is not a {type} token, so {Noun(type)} cannot be set.", offset);

    private static string Noun(string type) => type == NumberType ? "a number" : $"a {type} value";

    // Whether the current number text already says what the new text says. Integer text against integer text compares
    // digits, since neighbouring integers beyond 2^53 read as one double; otherwise both must read as the same double, bit
    // for bit, so -0 and 0 differ.
    private static bool IsUnchanged(ReadOnlySpan<byte> lexeme, byte[] text, bool integer)
    {
        if (integer && IsPlainInteger(lexeme))
        {
            return lexeme.SequenceEqual(text);
        }

        return JsonNumber.TryParseDouble(lexeme, out var old)
            && JsonNumber.TryParseDouble(text, out var replacement)
            && BitConverter.DoubleToInt64Bits(old) == BitConverter.DoubleToInt64Bits(replacement);
    }

    private static bool IsPlainInteger(ReadOnlySpan<byte> lexeme)
    {
        var start = lexeme.Length > 0 && lexeme[0] == (byte)'-' ? 1 : 0;
        if (start == lexeme.Length)
        {
            return false;
        }

        for (var i = start; i < lexeme.Length; i++)
        {
            if (lexeme[i] is < (byte)'0' or > (byte)'9')
            {
                return false;
            }
        }

        return true;
    }

    // Finds the token or group at path (the empty path is the root group), or the reason no edit can address it.
    private static TokenError? FindObject(DocumentState current, string path, out ObjectNode? node)
    {
        node = null;
        if (current.Root is null)
        {
            // A document that could not be read holds exactly that one error (object model section 2).
            return current.Errors[0];
        }

        node = FindNode(current.Root, path);
        if (node is null)
        {
            return PathNotFound(path, $"No token or group has the path '{Excerpt.Of(path)}'.");
        }

        // An edit to a duplicated path is refused rather than guessing which occurrence's text to change (D-07).
        for (var at = node; at.Holder is { } holder; at = at.Parent!)
        {
            if (holder.Supersedes is not null)
            {
                return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The name of '{Excerpt.Of(at.Path)}' is written more than once in its group, so the edit to '{Excerpt.Of(path)}' cannot tell which to change.", holder.KeySpan.Start);
            }
        }

        return null;
    }

    private static TokenError PathNotFound(string path, string message) =>
        new(TokenErrorKind.PathNotFound, TokenErrorSeverity.Error, path, message, line: 0, column: 0);

    // Applies the splices as the next version, unless the edited text no longer reads as a document, reading it finds more
    // errors than the current version holds, verify, given the edited version, returns a refusal, or, for an edit that
    // can change resolution (resolves), resolving it finds more errors. The others never resolve the document, which can
    // cost much more than the edit (a large $extends merge).
    private TokenEditResult Apply(string? path, DocumentState current, IReadOnlyList<Splice> splices, Func<CheckViews, TokenError?>? verify, bool resolves = false, bool structural = false)
    {
        var edited = TextSplice.Replace(current.Source, splices);

        // Re-reading the whole edited text costs what the copy-on-write copy already costs, gives every later span its new
        // offset and every finding its new line and column, and is the post-edit validation: text that no longer reads as a
        // document is refused.
        var (errors, root) = DocumentReader.Read(edited, strict, maxFileSize);
        if (root is null)
        {
            return TokenEditResult.Refused(errors[0]);
        }

        // The backstop behind every edit's own checks: an edit never adds an error to what loading the file reports.
        if (FirstNewError(current.Errors, errors) is { } added)
        {
            return TokenEditResult.Refused(new TokenError(added.Kind, TokenErrorSeverity.Error, path, $"The edit would add an error to the document: {added.Message}", line: 0, column: 0));
        }

        var next = new DocumentState(edited, errors, root, current.Version + 1);
        var views = new CheckViews(this, current, next);
        if (verify?.Invoke(views) is { } refusal)
        {
            return TokenEditResult.Refused(refusal);
        }

        // The same backstop for resolution: no edit adds a type or reference error (a pointer or $extends left naming
        // nothing, a reference that no longer fits), whatever the edit's own checks covered. A structural edit adds or
        // removes tokens, so its tokens are paired by path, written and inherited alike: one that resolved before and is
        // broken after refuses it, even when the edit also fixes another.
        if (resolves)
        {
            var before = views.Before;
            var after = views.After;
            if (structural && FirstNewlyBrokenByPath(before, after) is { } other)
            {
                var cause = BreakingError(after, other);
                return TokenEditResult.Refused(new TokenError(cause.Kind, TokenErrorSeverity.Error, path, $"The edit to '{Excerpt.Of(path)}' would stop '{Excerpt.Of(other.Path)}' from resolving: {cause.Message}", line: 0, column: 0));
            }

            // Past the $extends path budget, which inherited copies are listed depends on how much budget other paths use,
            // so a fix can list copies whose errors they always had; those are left to the path pairing above.
            Func<TokenError, bool>? inherited = HasError(before.Errors, TokenErrorKind.ExtendsTooLarge)
                ? error => error.Path is { } errorPath && FindNode(next.Root, errorPath) is null
                : null;
            if (FirstNewError(before.Errors, after.Errors, inherited) is { } broken)
            {
                return TokenEditResult.Refused(new TokenError(broken.Kind, TokenErrorSeverity.Error, path, $"The edit would add an error to the resolved tokens: {broken.Message}", line: 0, column: 0));
            }
        }

        state = next;
        editApplied = true;
        return TokenEditResult.Success;
    }

    // The first error-severity finding of after that before does not hold, matched by kind and path (each finding of
    // before matches one of after), so an edit that fixes one error and makes another is seen. The paths are the ones the
    // findings already carry.
    internal static TokenError? FirstNewError(IReadOnlyList<TokenError> before, IReadOnlyList<TokenError> after, Func<TokenError, bool>? ignore = null, Func<string, string>? map = null)
    {
        var held = new Dictionary<string, List<TokenErrorKind>>(StringComparer.Ordinal);
        foreach (var error in before)
        {
            if (error.Severity != TokenErrorSeverity.Error)
            {
                continue;
            }

            var key = error.Path is { } errorPath && map is not null ? map(errorPath) : error.Path ?? string.Empty;
            if (!held.TryGetValue(key, out var kinds))
            {
                held[key] = kinds = [];
            }

            kinds.Add(error.Kind);
        }

        foreach (var error in after)
        {
            if (error.Severity == TokenErrorSeverity.Error
                && !(held.TryGetValue(error.Path ?? string.Empty, out var kinds) && kinds.Remove(error.Kind))
                && ignore?.Invoke(error) != true)
            {
                return error;
            }
        }

        return null;
    }

    internal static bool HasError(IReadOnlyList<TokenError> errors, TokenErrorKind kind)
    {
        foreach (var error in errors)
        {
            if (error.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    // The first token of the merged view that resolves before an edit and is broken after it, the two versions paired by
    // path: groups name by name from the root, so a token is matched through its group, written or inherited, and no
    // path is built. Linear in the merged view.
    internal static ResolvedToken? FirstNewlyBrokenByPath(ResolvedTokens before, ResolvedTokens after) =>
        before.Root is null || after.Root is null ? null : FirstNewlyBroken(before.Root, after.Root);

    // The same pairing for one entry against another, such as an item before a rename and the same item at its new path.
    internal static ResolvedToken? FirstNewlyBroken(EffectiveEntry before, EffectiveEntry after)
    {
        if (before.Group is { } oldGroup && after.Group is { } newGroup)
        {
            return FirstNewlyBroken(oldGroup, newGroup);
        }

        return before.Token is { IsBroken: false } && after.Token is { IsBroken: true } broken ? broken : null;
    }

    private static ResolvedToken? FirstNewlyBroken(EffectiveGroup beforeRoot, EffectiveGroup afterRoot)
    {
        var open = new Stack<(EffectiveGroup Before, EffectiveGroup After)>();
        open.Push((beforeRoot, afterRoot));
        while (open.Count > 0)
        {
            var (old, now) = open.Pop();
            foreach (var entry in old.Children)
            {
                if (now.Find(entry.Name) is not { } match)
                {
                    continue;
                }

                if (entry.Group is { } oldGroup && match.Group is { } newGroup)
                {
                    open.Push((oldGroup, newGroup));
                }
                else if (entry.Token is { IsBroken: false } && match.Token is { IsBroken: true } broken)
                {
                    return broken;
                }
            }
        }

        return null;
    }

    // The first token, paired name by name as FirstNewlyBroken pairs them, whose type the edit changed from one type to
    // another (a move into a group with another $type; accepted by default, 2026-11-30: a move never retypes a token). A
    // token that gains a type it lacked, or loses one (then it is broken), is not retyped.
    internal static (ResolvedToken Before, ResolvedToken After)? FirstRetyped(EffectiveEntry before, EffectiveEntry after)
    {
        if (before.Group is { } oldGroup && after.Group is { } newGroup)
        {
            return FirstRetyped(oldGroup, newGroup);
        }

        return before.Token is { } old && after.Token is { } now && Retyped(old, now) ? (old, now) : null;
    }

    internal static (ResolvedToken Before, ResolvedToken After)? FirstRetyped(EffectiveGroup beforeRoot, EffectiveGroup afterRoot)
    {
        var open = new Stack<(EffectiveGroup Before, EffectiveGroup After)>();
        open.Push((beforeRoot, afterRoot));
        while (open.Count > 0)
        {
            var (old, now) = open.Pop();
            foreach (var entry in old.Children)
            {
                if (now.Find(entry.Name) is not { } match)
                {
                    continue;
                }

                if (entry.Group is { } oldGroup && match.Group is { } newGroup)
                {
                    open.Push((oldGroup, newGroup));
                }
                else if (entry.Token is { } token && match.Token is { } moved && Retyped(token, moved))
                {
                    return (token, moved);
                }
            }
        }

        return null;
    }

    private static bool Retyped(ResolvedToken before, ResolvedToken after) =>
        before.Type is { } was && after.Type is { } now && !string.Equals(was, now, StringComparison.Ordinal);

    // Enters the locks an edit holds while it is checked and published. For a layer of a token set with two or more
    // layers, the set's layer lock first, then this document's edit lock, the order TokenSet.Relocate takes them in, so
    // edits to two layers of one set are checked one at a time against each other's current text; the layer lock is
    // never taken while a document's edit lock is held. Otherwise this document's edit lock alone.
    private EditScope EnterEdit()
    {
        var layers = owner is { } set && set.LayerDocuments.Length > 1 ? set.LayerLock : null;
        if (layers is not null)
        {
            Monitor.Enter(layers);
        }

        Monitor.Enter(editLock);
        return new EditScope(this, layers);
    }

    // This document's token set's layers and its index among them, when it is one of two or more layers; otherwise no
    // layers, and the document is checked alone.
    private (TokenDocument[]? Layers, int Index) SetLayers()
    {
        if (owner?.LayerDocuments is { Length: > 1 } layers)
        {
            var index = Array.IndexOf(layers, this);
            if (index >= 0)
            {
                return (layers, index);
            }
        }

        return (null, 0);
    }

    // The resolution of a version, computed once: versions are immutable, so a racing second computation gives an equal
    // result, and whichever is published first is kept.
    private ResolvedTokens ResolvedOf(DocumentState version) =>
        LazyInitializer.EnsureInitialized(ref version.Resolved, () => TokenResolver.Resolve(version.Source, version.Root, strict, maxAliasChainLength))!;

    private static TokenEditResult Refuse(DocumentState current, TokenErrorKind kind, string path, string message, int offset) =>
        TokenEditResult.Refused(Refusal(current, kind, path, message, offset));

    private static TokenError Refusal(DocumentState current, TokenErrorKind kind, string path, string message, int offset)
    {
        var (line, column) = DocumentReader.PositionOf(current.Source, offset);
        return new TokenError(kind, TokenErrorSeverity.Error, path, message, line, column);
    }

    // The resolutions an edit is checked against: the document alone, or, when it is a layer of a token set, merged with
    // the set's other layers at their current versions (public API draft, section 3: the check covers the whole set the
    // document belongs to, evaluated at apply time). Each is resolved once, on first use; the document alone is cached on
    // its version.
    private sealed class CheckViews
    {
        private readonly TokenDocument document;
        private readonly TokenDocument[]? layers;
        private ResolvedTokens? before;
        private ResolvedTokens? after;

        public CheckViews(TokenDocument document, DocumentState current, DocumentState edited)
        {
            this.document = document;
            Current = current;
            Edited = edited;
            (layers, Layer) = document.SetLayers();
        }

        public DocumentState Current { get; }

        public DocumentState Edited { get; }

        // The document's index among the merged layers; 0 when it is checked alone.
        public int Layer { get; }

        public ResolvedTokens Before => before ??= Resolve(Current);

        public ResolvedTokens After => after ??= Resolve(Edited);

        private ResolvedTokens Resolve(DocumentState version)
        {
            if (layers is null)
            {
                return document.ResolvedOf(version);
            }

            var merged = new ResolveLayer[layers.Length];
            for (var i = 0; i < layers.Length; i++)
            {
                merged[i] = i == Layer ? new ResolveLayer(version.Source, version.Root, document.strict, document.maxAliasChainLength) : layers[i].ToLayer(out _);
            }

            return TokenResolver.Resolve(merged);
        }
    }

    // The locks EnterEdit took, released in the reverse order. Then, if an edit applied, the owner set is told (F07.5), so
    // the set commits and raises its events with no lock of this scope held: a handler may edit again, and the set's
    // layer lock is never taken while a document's edit lock is held.
    private readonly struct EditScope : IDisposable
    {
        private readonly TokenDocument document;
        private readonly object? layers;

        public EditScope(TokenDocument document, object? layers)
        {
            this.document = document;
            this.layers = layers;
        }

        public void Dispose()
        {
            var applied = document.editApplied;
            var numberPath = document.editNumberPath;
            document.editApplied = false;
            document.editNumberPath = null;
            Monitor.Exit(document.editLock);
            if (layers is not null)
            {
                Monitor.Exit(layers);
            }

            if (applied)
            {
                document.Owner?.DocumentEdited(document, numberPath);
            }
        }
    }
}
