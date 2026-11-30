using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Internal.Numbers;
using AmberIndex.Reading;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenDocument
{
    private const string NumberType = "number";

    // Where a token's type comes from, as far as an edit can tell without the resolver.
    private enum TypeSource
    {
        // A string $type decides.
        Found,

        // The deciding $type is not a string.
        NotString,

        // No $type on the token or any group above it.
        None,

        // A group's $extends, an alias cycle, a missing or non-token alias target, or a $ref target would decide it.
        Undetermined,
    }

    /// <summary>Sets a <c>number</c> token's value, replacing only the text of its <c>$value</c>.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="value">The new value, written as the shortest text that reads back as the same <see cref="double"/>.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token
    /// has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path is written more than once
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when the token is not a <c>number</c> token or takes its value
    /// from a <c>$ref</c> pointer (<see cref="TokenErrorKind.TypeMismatch"/>), when its type cannot be determined or it
    /// would have none (<see cref="TokenErrorKind.MissingType"/>), when <paramref name="value"/> is NaN or an infinity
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

            return Apply(current, span, replacement);
        }
    }

    private TokenEditResult SetNumber(string path, byte[]? text, bool integer)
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

            if (value.ValueKind == RawValueKind.Number && IsUnchanged(current.Source.AsSpan(span.Start, span.Length), text, integer))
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

    // The token must be a number token before the edit and after it. Before: its own $type, else its alias target's type,
    // else the nearest group's (spec 5.2.2, matrix A05). After: its value is a literal, so its own $type, else the nearest
    // group's. INTERIM: this walks aliases and groups without the resolver. F02.3 and F02.4 type determination replaces it,
    // and with it the MissingType refusals for an alias cycle, a missing or non-token target, a $ref target and an
    // $extends group, which stand in for the findings Phase 02 will report (CircularAlias, MissingAliasTarget and others).
    private static TokenError? CheckNumberType(DocumentState current, string path, ObjectNode token, Member value)
    {
        var offset = value.ValueSpan.Start;
        var after = GroupType(token, out var literalType);
        if (after != TypeSource.Found || literalType != NumberType)
        {
            return TypeRefusal(current, path, after, offset);
        }

        if (token.TypeMember is null && IsWholeValueAlias(current.Source, value, out _))
        {
            var before = AliasChainType(current, token, out var aliasType);
            if (before != TypeSource.Found || aliasType != NumberType)
            {
                return TypeRefusal(current, path, before, offset);
            }
        }

        return null;
    }

    private static TokenError TypeRefusal(DocumentState current, string path, TypeSource source, int offset) => source switch
    {
        TypeSource.Found => Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{path}' is not a number token, so a number cannot be set.", offset),
        TypeSource.NotString => Refusal(current, TokenErrorKind.MissingType, path, $"The $type that applies to '{path}' is not a string, so the token has no type for a number.", offset),
        TypeSource.None => Refusal(current, TokenErrorKind.MissingType, path, $"Neither '{path}' nor a group above it has a $type, so a number set on it would have no type.", offset),
        _ => Refusal(current, TokenErrorKind.MissingType, path, $"The type of '{path}' depends on an alias cycle, a missing alias target, a $ref or an $extends, which edits cannot follow yet.", offset),
    };

    // The type of the token an alias chain ends at, starting from a token whose value is a whole-value alias.
    private static TypeSource AliasChainType(DocumentState current, ObjectNode token, out string? type)
    {
        type = null;
        var visited = new HashSet<ObjectNode>();
        for (var node = token; visited.Add(node);)
        {
            if (node.TypeMember is not null)
            {
                return GroupType(node, out type);
            }

            if (node.Kind == NodeKind.Reference)
            {
                return TypeSource.Undetermined;
            }

            if (!IsWholeValueAlias(current.Source, node.ValueMember!, out var target))
            {
                return GroupType(node, out type);
            }

            var next = FindNode(current.Root, target);
            if (next is null || next.Kind == NodeKind.Group)
            {
                return TypeSource.Undetermined;
            }

            node = next;
        }

        return TypeSource.Undetermined;
    }

    // A node's own $type, else the nearest group's (spec 6.3). A group's $extends can supply its $type (spec 6.4.2, matrix
    // A12) and edits do not resolve $extends (F02.6), so a group with $extends and no $type of its own leaves it undetermined.
    private static TypeSource GroupType(ObjectNode token, out string? type)
    {
        type = null;
        for (var node = token; node is not null; node = node.Parent)
        {
            if (node.TypeMember is { } member)
            {
                type = member.Text;
                return type is null ? TypeSource.NotString : TypeSource.Found;
            }

            if (node.ExtendsMember is not null)
            {
                return TypeSource.Undetermined;
            }
        }

        return TypeSource.None;
    }

    // Whether a $value is a string that is wholly one well-formed curly-brace reference (spec 7.1.1). Malformed braces name
    // no target, so such a token is typed as if its value were plain text.
    private static bool IsWholeValueAlias(byte[] source, Member value, out string target)
    {
        target = string.Empty;
        if (value.ValueKind != RawValueKind.String)
        {
            return false;
        }

        var reader = new Utf8JsonReader(source.AsSpan(value.ValueSpan.Start, value.ValueSpan.Length));
        reader.Read();
        string text;
        try
        {
            text = reader.GetString()!;
        }
        catch (InvalidOperationException)
        {
            // An escaped unpaired surrogate has no string form, so it names no target.
            return false;
        }

        if (AliasSyntax.Parse(text, out var path, out _) != CurlyReferenceKind.Reference)
        {
            return false;
        }

        target = path.Text;
        return true;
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
