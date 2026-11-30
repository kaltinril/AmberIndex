using System;
using AmberIndex.Internal.Numbers;
using AmberIndex.Reading;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenDocument
{
    private const string NumberType = "number";

    // Whether a number lexeme already holds the value being set, compared the way the value would be read back.
    private delegate bool HoldsValue(ReadOnlySpan<byte> lexeme);

    /// <summary>Sets a <c>number</c> token's value, replacing only the text of its <c>$value</c>.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value, written as the shortest text that reads back as the same <see cref="double"/>.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token
    /// has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path is written more than once
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when the token is not a <c>number</c> token or takes its value
    /// from a <c>$ref</c> pointer (<see cref="TokenErrorKind.TypeMismatch"/>), when it would have no type
    /// (<see cref="TokenErrorKind.MissingType"/>), when <paramref name="value"/> is NaN or an infinity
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
    /// A token's type is its own <c>$type</c>, else the nearest group's: a value that was an alias is replaced, so the
    /// alias target's type no longer applies. When the token already holds the value (<c>1.50</c> and <c>1.5</c>), the
    /// edit is applied without changing any text, so <see cref="Version"/> stays the same.
    /// </para>
    /// </remarks>
    public TokenEditResult SetValue(string path, double value)
    {
        ArgumentNullException.ThrowIfNull(path);
        JsonNumber.TryFormatDoubleUtf8(value, out var text);
        return SetNumber(path, text, lexeme => JsonNumber.TryParseDouble(lexeme, out var current) && current.Equals(value));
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
    /// Layout, typing and the unchanged-value rule are those of <see cref="SetValue(string, double)"/>; the current text
    /// holds the value when it reads as the same <see cref="float"/>.
    /// </remarks>
    public TokenEditResult SetValue(string path, float value)
    {
        ArgumentNullException.ThrowIfNull(path);
        JsonNumber.TryFormatSingleUtf8(value, out var text);
        return SetNumber(path, text, lexeme => JsonNumber.TryParseSingle(lexeme, out var current) && current.Equals(value));
    }

    /// <summary>Sets a <c>number</c> token's value to an integer, written as plain decimal digits (<c>-2147483648</c>).</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, double)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>Typing and the unchanged-value rule are those of <see cref="SetValue(string, double)"/>.</remarks>
    public TokenEditResult SetValue(string path, int value) => SetValue(path, (long)value);

    /// <summary>Sets a <c>number</c> token's value to an integer, written as plain decimal digits, every digit kept.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, double)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Typing is that of <see cref="SetValue(string, double)"/>. Token values are read as <see cref="double"/>, so the
    /// current text holds the value when it reads as the same <see cref="double"/> as <paramref name="value"/>; beyond
    /// 2^53 in magnitude neighbouring integers read the same.
    /// </remarks>
    public TokenEditResult SetValue(string path, long value)
    {
        ArgumentNullException.ThrowIfNull(path);
        double asDouble = value;
        return SetNumber(path, JsonNumber.FormatInt64Utf8(value), lexeme => JsonNumber.TryParseDouble(lexeme, out var current) && current.Equals(asDouble));
    }

    /// <summary>
    /// Replaces one span of the current text and applies the result as the next version, or refuses it with the document
    /// unchanged. Every edit goes through here.
    /// </summary>
    internal TokenEditResult ReplaceText(TextSpan span, byte[] replacement)
    {
        lock (editLock)
        {
            return Apply(state, span, replacement);
        }
    }

    private TokenEditResult SetNumber(string path, byte[]? text, HoldsValue holdsValue)
    {
        lock (editLock)
        {
            var current = state;
            var refusal = FindValue(current, path, out var token, out var value)
                ?? CheckNumberType(current, path, token!, value!);
            if (refusal is not null)
            {
                return TokenEditResult.Refused(refusal);
            }

            var span = value!.ValueSpan;
            if (text is null)
            {
                return Refuse(current, TokenErrorKind.NumberOutOfRange, path, $"A number set on '{path}' cannot be NaN or infinite, which JSON cannot represent.", span.Start);
            }

            if (value.ValueKind == RawValueKind.Number && holdsValue(current.Source.AsSpan(span.Start, span.Length)))
            {
                return TokenEditResult.Success;
            }

            return Apply(current, span, text);
        }
    }

    // Finds the $value member of the token at path, or the reason no edit can address it.
    private static TokenError? FindValue(DocumentState current, string path, out ObjectNode? token, out Member? value)
    {
        token = null;
        value = null;
        if (current.Root is null)
        {
            // A document that could not be read holds exactly that one error (object model section 2).
            return current.Errors[0];
        }

        token = FindNode(current.Root, path);
        if (token is null || token.Kind == NodeKind.Group)
        {
            var message = token is null
                ? $"No token has the path '{path}'."
                : $"The path '{path}' names a group; only a token has a value.";
            return new TokenError(TokenErrorKind.PathNotFound, TokenErrorSeverity.Error, path, message, line: 0, column: 0);
        }

        // An edit to a duplicated path is refused rather than guessing which occurrence's text to change (D-07).
        for (var node = token; node.Holder is { } holder; node = node.Parent!)
        {
            if (holder.Supersedes is not null)
            {
                return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The name of '{node.Path}' is written more than once in its group, so the edit to '{path}' cannot tell which to change.", holder.KeySpan.Start);
            }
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

    // The token's type once its value is a literal number: its own $type, else the nearest group's (spec 5.2.2, 6.3). A
    // group's $extends can supply its $type (spec 6.4.2, matrix A12), and edits do not resolve $extends yet (F02.6), so a
    // group with $extends and no $type of its own leaves the type undecided and the edit is refused.
    private static TokenError? CheckNumberType(DocumentState current, string path, ObjectNode token, Member value)
    {
        for (var node = token; node is not null; node = node.Parent)
        {
            if (node.TypeMember is { } type)
            {
                if (type.Text == NumberType)
                {
                    return null;
                }

                return type.Text is null
                    ? Refusal(current, TokenErrorKind.MissingType, path, $"The $type that applies to '{path}' is not a string, so the token has no type for a number.", type.ValueSpan.Start)
                    : Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{path}' is not a number token, so a number cannot be set.", value.ValueSpan.Start);
            }

            if (node.ExtendsMember is not null)
            {
                return Refusal(current, TokenErrorKind.MissingType, path, $"The type of '{path}' would come through the $extends of '{node.Path}', which edits do not resolve yet.", value.ValueSpan.Start);
            }
        }

        return Refusal(current, TokenErrorKind.MissingType, path, $"Neither '{path}' nor a group above it has a $type, so a number set on it would have no type.", value.ValueSpan.Start);
    }

    private TokenEditResult Apply(DocumentState current, TextSpan span, byte[] replacement)
    {
        var edited = TextSplice.Replace(current.Source, span, replacement);

        // Re-reading the whole edited text costs what the copy-on-write copy already costs, gives every later span its new
        // offset and every finding its new line and column, and is the post-edit validation: text that no longer reads as a
        // document is refused. The dangling-alias check waits for alias resolution (F02.4).
        var (errors, root) = DocumentReader.Read(edited, strict);
        if (root is null)
        {
            return TokenEditResult.Refused(errors[0]);
        }

        state = new DocumentState(edited, errors, root, current.Version + 1);
        return TokenEditResult.Success;
    }

    private static TokenEditResult Refuse(DocumentState current, TokenErrorKind kind, string path, string message, int offset) =>
        TokenEditResult.Refused(Refusal(current, kind, path, message, offset));

    private static TokenError Refusal(DocumentState current, TokenErrorKind kind, string path, string message, int offset)
    {
        var (line, column) = DocumentReader.PositionOf(current.Source, offset);
        return new TokenError(kind, TokenErrorSeverity.Error, path, message, line, column);
    }
}
