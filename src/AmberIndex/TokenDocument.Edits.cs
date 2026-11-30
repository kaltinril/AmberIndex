using System;
using System.Collections.Generic;
using System.Threading;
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
    /// (<see cref="TokenErrorKind.MissingType"/>), when its value is an alias that gives no type (the kind of the error the
    /// alias chain stops at: <see cref="TokenErrorKind.CircularAlias"/>, <see cref="TokenErrorKind.MissingAliasTarget"/>,
    /// <see cref="TokenErrorKind.AliasToGroup"/>, <see cref="TokenErrorKind.InvalidAliasSyntax"/>, or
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
    /// when its value is an alias, the type of the token the alias chain ends at, else the nearest group's (spec 5.2.2).
    /// After the edit its value is a literal, so its type is its own <c>$type</c>, else the nearest group's.
    /// </para>
    /// <para>
    /// When the current text reads as the same <see cref="double"/> as the new text, bit for bit (<c>1.50</c> and
    /// <c>1.5</c>, but not <c>-0</c> and <c>0</c>), the edit is applied without changing any text, so
    /// <see cref="Version"/> stays the same.
    /// </para>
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
    /// <remarks>Typing and the unchanged-value rule are those of <see cref="SetValue(string, long)"/>.</remarks>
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
    /// </remarks>
    public TokenEditResult SetValue(string path, long value)
    {
        ArgumentNullException.ThrowIfNull(path);
        return SetNumber(path, JsonNumber.FormatInt64Utf8(value), integer: true);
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
        lock (editLock)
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
        lock (editLock)
        {
            var current = state;
            var refusal = FindValue(current, path, out var token, out var value)
                ?? CheckNumberType(current, path, token!, value!, strict);
            if (refusal is not null)
            {
                return TokenEditResult.Refused(refusal);
            }

            var span = value!.ValueSpan;
            if (text is null)
            {
                return Refuse(current, TokenErrorKind.NumberOutOfRange, path, $"A number set on '{path}' cannot be NaN or infinite, which JSON cannot represent.", span.Start);
            }

            if (value.ValueKind == RawValueKind.Number && IsUnchanged(current.Source.AsSpan(span.Start, span.Length), text, integer))
            {
                return TokenEditResult.Success;
            }

            return Apply(path, current, [new Splice(span, text)], verify: null);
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
            return PathNotFound(path, $"The path '{path}' names a group; only a token has a value.");
        }

        if (token.Kind == NodeKind.Reference)
        {
            return Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{path}' takes its value from a $ref pointer; only a $value can be set.", token.Span.Start);
        }

        value = token.ValueMember!;
        if (value.Supersedes is not null)
        {
            return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The token '{path}' has more than one $value, so the edit cannot tell which to change.", value.KeySpan.Start);
        }

        return null;
    }

    // The token must be a number token before the edit and after it. Before: its type as type determination resolves it,
    // its own $type, else its alias target's, else the nearest group's (spec 5.2.2, matrix A05). After: its value is a
    // literal, so its own $type, else the nearest group's. A type that comes through a group's $extends (spec 6.4.2, matrix
    // A12) is not followed yet (F02.6), so such a token is refused as having no type.
    private static TokenError? CheckNumberType(DocumentState current, string path, ObjectNode token, Member value, bool strict)
    {
        var offset = value.ValueSpan.Start;
        var declaring = TypeDetermination.DeclaringNode(token);
        if (ExtendingGroup(token, declaring) is { } extending)
        {
            return Refusal(current, TokenErrorKind.MissingType, path, $"The type of '{path}' would come through the $extends of '{extending.Path}', which edits do not follow yet.", offset);
        }

        if (declaring is null)
        {
            return Refusal(current, TokenErrorKind.MissingType, path, $"Neither '{path}' nor a group above it has a $type, so a number set on it would have no type.", offset);
        }

        if (declaring.TypeMember!.Text is not { } literalType)
        {
            return Refusal(current, TokenErrorKind.MissingType, path, $"The $type that applies to '{path}' is not a string, so the token has no type for a number.", offset);
        }

        if (literalType != NumberType)
        {
            return NotANumber(current, path, offset);
        }

        if (token.TypeMember is not null || value.Text is null)
        {
            return null;
        }

        // The current value may be an alias, whose target's type is the token's type now.
        var resolved = TokenResolver.Resolve(current.Source, current.Root, strict);
        if (!resolved.TryGet(path, out var now))
        {
            return new TokenError(TokenErrorKind.PathNotFound, TokenErrorSeverity.Error, path, $"No token has the path '{path}'.", line: 0, column: 0);
        }

        if (now.Type is null)
        {
            var cause = now.BrokenBy!;
            foreach (var error in resolved.Errors)
            {
                if (error.Path == cause.Path && error.Severity == TokenErrorSeverity.Error && error.Kind != TokenErrorKind.DependsOnBrokenToken)
                {
                    return Refusal(current, error.Kind, path, $"The token '{path}' takes its type from its alias, which gives none: {error.Message}", offset);
                }
            }

            return Refusal(current, TokenErrorKind.MissingType, path, $"The token '{path}' takes its type from its alias, and '{cause.Path}' has no type.", offset);
        }

        // The token whose $type decides, at the end of the untyped part of the chain.
        var decider = now;
        while (decider.TypeSource == TypeSource.Reference)
        {
            decider = decider.Target!;
        }

        if (decider.TypeSource == TypeSource.Group)
        {
            // Matrix A05: a $ref token's pointer target types it before its group does, and pointers are not followed yet
            // (F02.5), so the group's $type is not its type.
            if (decider.Node.Kind == NodeKind.Reference)
            {
                return Refusal(current, TokenErrorKind.MissingType, path, $"The type of '{path}' comes through its alias from the $ref of '{decider.Path}', which edits do not follow yet.", offset);
            }

            if (ExtendingGroup(decider.Node, TypeDetermination.DeclaringNode(decider.Node)) is { } through)
            {
                return Refusal(current, TokenErrorKind.MissingType, path, $"The type of '{path}' comes through its alias from the $extends of '{through.Path}', which edits do not follow yet.", offset);
            }
        }

        return now.Type != NumberType ? NotANumber(current, path, offset) : null;
    }

    private static TokenError NotANumber(DocumentState current, string path, int offset) =>
        Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{path}' is not a number token, so a number cannot be set.", offset);

    // The first group with $extends between a token and the object whose $type types it (the root when none does).
    private static ObjectNode? ExtendingGroup(ObjectNode token, ObjectNode? declaring)
    {
        for (var node = token; node is not null && node != declaring; node = node.Parent)
        {
            if (node.ExtendsMember is not null)
            {
                return node;
            }
        }

        return null;
    }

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
            return PathNotFound(path, $"No token or group has the path '{path}'.");
        }

        // An edit to a duplicated path is refused rather than guessing which occurrence's text to change (D-07).
        for (var at = node; at.Holder is { } holder; at = at.Parent!)
        {
            if (holder.Supersedes is not null)
            {
                return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The name of '{at.Path}' is written more than once in its group, so the edit to '{path}' cannot tell which to change.", holder.KeySpan.Start);
            }
        }

        return null;
    }

    private static TokenError PathNotFound(string path, string message) =>
        new(TokenErrorKind.PathNotFound, TokenErrorSeverity.Error, path, message, line: 0, column: 0);

    // Applies the splices as the next version, unless the edited text no longer reads as a document, reading it finds more
    // errors than the current version holds, or verify, given the edited version, returns a refusal.
    private TokenEditResult Apply(string? path, DocumentState current, IReadOnlyList<Splice> splices, Func<DocumentState, TokenError?>? verify)
    {
        var edited = TextSplice.Replace(current.Source, splices);

        // Re-reading the whole edited text costs what the copy-on-write copy already costs, gives every later span its new
        // offset and every finding its new line and column, and is the post-edit validation: text that no longer reads as a
        // document is refused.
        var (errors, root) = DocumentReader.Read(edited, strict);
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
        if (verify?.Invoke(next) is { } refusal)
        {
            return TokenEditResult.Refused(refusal);
        }

        state = next;
        return TokenEditResult.Success;
    }

    // The first error-severity finding of after that before does not hold, when after holds more of them. Findings are in
    // source order and an edit changes one place, so the two lists pair up in order by kind and path.
    private static TokenError? FirstNewError(IReadOnlyList<TokenError> before, IReadOnlyList<TokenError> after)
    {
        if (CountErrors(after) <= CountErrors(before))
        {
            return null;
        }

        var i = 0;
        TokenError? last = null;
        foreach (var error in after)
        {
            if (error.Severity != TokenErrorSeverity.Error)
            {
                continue;
            }

            while (i < before.Count && before[i].Severity != TokenErrorSeverity.Error)
            {
                i++;
            }

            if (i < before.Count && before[i].Kind == error.Kind && before[i].Path == error.Path)
            {
                i++;
                last = error;
                continue;
            }

            return error;
        }

        return last;
    }

    private static int CountErrors(IReadOnlyList<TokenError> errors)
    {
        var count = 0;
        foreach (var error in errors)
        {
            count += error.Severity == TokenErrorSeverity.Error ? 1 : 0;
        }

        return count;
    }

    // The resolution of a version, computed once: versions are immutable, so a racing second computation gives an equal
    // result, and whichever is published first is kept.
    private ResolvedTokens ResolvedOf(DocumentState version) =>
        LazyInitializer.EnsureInitialized(ref version.Resolved, () => TokenResolver.Resolve(version.Source, version.Root, strict))!;

    private static TokenEditResult Refuse(DocumentState current, TokenErrorKind kind, string path, string message, int offset) =>
        TokenEditResult.Refused(Refusal(current, kind, path, message, offset));

    private static TokenError Refusal(DocumentState current, TokenErrorKind kind, string path, string message, int offset)
    {
        var (line, column) = DocumentReader.PositionOf(current.Source, offset);
        return new TokenError(kind, TokenErrorSeverity.Error, path, message, line, column);
    }
}
