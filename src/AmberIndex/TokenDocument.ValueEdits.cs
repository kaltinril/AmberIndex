using System;
using System.Collections.Generic;
using AmberIndex.Internal.Numbers;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenDocument
{
    /// <summary>Sets a token's value to a curly-brace alias of another token, replacing only the text of its <c>$value</c>.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="targetPath">The dot path of the token the alias names, such as <c>Base.Speed</c>; written as <c>"{Base.Speed}"</c>.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token
    /// has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path is written more than once
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when the token takes its value from a <c>$ref</c> pointer
    /// (<see cref="TokenErrorKind.TypeMismatch"/>), when <paramref name="targetPath"/> is not a valid token path
    /// (<see cref="TokenErrorKind.InvalidAliasSyntax"/>), when the alias would name no token
    /// (<see cref="TokenErrorKind.MissingAliasTarget"/>), name a group (<see cref="TokenErrorKind.AliasToGroup"/>), close
    /// a cycle (<see cref="TokenErrorKind.CircularAlias"/>), lead to a token in error
    /// (<see cref="TokenErrorKind.DependsOnBrokenToken"/>) or name a token of another type than the token's own
    /// <c>$type</c> (<see cref="TokenErrorKind.TypeMismatch"/>), when it would stop another token that resolves now from
    /// resolving (the kind of that token's error), or, with the document's own load error, when the document could not be
    /// read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="targetPath"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// The alias must resolve within this document. A token without its own <c>$type</c> takes the type of the token the
    /// alias names (spec 5.2.2), whatever its group's <c>$type</c> says.
    /// </para>
    /// <para>
    /// When the value is already this alias, however its string is escaped, the edit is applied without changing any
    /// text, so <see cref="Version"/> stays the same.
    /// </para>
    /// </remarks>
    public TokenEditResult SetAlias(string path, string targetPath)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(targetPath);
        return SetAliasText(path, targetPath);
    }

    /// <summary>Sets a token's value to a curly-brace alias of another token, replacing only the text of its <c>$value</c>.</summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <param name="target">The path of the token the alias names. The default path names no token.</param>
    /// <returns>The result, as for <see cref="SetAlias(string, string)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public TokenEditResult SetAlias(string path, TokenPath target)
    {
        ArgumentNullException.ThrowIfNull(path);
        return SetAliasText(path, target.Text);
    }

    /// <summary>
    /// Sets a token's value to JSON text, replacing only the text of its <c>$value</c>: the way to edit a value of a type
    /// the library keeps raw, such as <c>color</c> or a non-standard <c>boolean</c>.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>brand.primary</c>. Case-sensitive.</param>
    /// <param name="json">
    /// Exactly one JSON value, such as <c>true</c> or <c>{ "colorSpace": "srgb", "components": [1, 0, 0] }</c>, in strict
    /// JSON (no comments, no trailing commas). It is written as given, without its surrounding whitespace, and every line
    /// break inside it is written as the line break its neighbours use.
    /// </param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused for the
    /// reasons of <see cref="SetAlias(string, string)"/> that apply (a string that is wholly an alias is checked as one),
    /// when <paramref name="json"/> is not one strict JSON value (<see cref="TokenErrorKind.MalformedJson"/>) or holds an
    /// unpaired surrogate (<see cref="TokenErrorKind.InvalidUtf8"/>), when a <c>number</c> token would get a value that is
    /// not a number (<see cref="TokenErrorKind.TypeMismatch"/>) or one beyond the range of <see cref="double"/>
    /// (<see cref="TokenErrorKind.NumberOutOfRange"/>), when the token would have no type after the edit but has one now
    /// (<see cref="TokenErrorKind.MissingType"/>), and when an alias inside a composite value names no token
    /// (<see cref="TokenErrorKind.MissingAliasTarget"/>) or a group (<see cref="TokenErrorKind.AliasToGroup"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Except for a <c>number</c> token's value, the value is not checked against the token's type: types other than
    /// <c>number</c> are kept as raw JSON. When the new text is exactly the current text, the edit is applied without
    /// changing any text, so <see cref="Version"/> stays the same.
    /// </remarks>
    public TokenEditResult SetRawValue(string path, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);
        lock (editLock)
        {
            var current = state;
            if (FindValue(current, path, out var token, out var value) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var offset = value!.ValueSpan.Start;
            var newline = json.IndexOfAny(['\r', '\n']) >= 0
                ? DocumentFormatting.Infer(current.Source).ForInsertion(token!.Span.Start).Newline
                : "\n";
            switch (JsonText.TryReadRawValue(json, newline, out var text, out var kind, out var decoded))
            {
                case RawTextProblem.UnpairedSurrogate:
                    return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The value set on '{path}' holds an unpaired surrogate, which UTF-8 cannot encode.", offset);
                case RawTextProblem.NotOneValue:
                    return Refuse(current, TokenErrorKind.MalformedJson, path, $"The value set on '{path}' is not exactly one JSON value without comments or trailing commas.", offset);
            }

            if (CheckLiteral(current, path, token!, text, kind, decoded, offset) is { } mismatch)
            {
                return TokenEditResult.Refused(mismatch);
            }

            if (current.Source.AsSpan(value.ValueSpan.Start, value.ValueSpan.Length).SequenceEqual(text))
            {
                return TokenEditResult.Success;
            }

            return Apply(current, [new Splice(value.ValueSpan, text)], edited => VerifyValueEdit(current, edited, path, offset));
        }
    }

    /// <summary>
    /// Sets, replaces or removes the <c>$description</c> of a token or group: a change replaces only its string, a new one
    /// is written as a member formatted like its neighbours, and a removal takes its member, comma and line.
    /// </summary>
    /// <param name="path">The dot path of the token or group, such as <c>Enemy.Speed</c>; the empty string for the document's root group.</param>
    /// <param name="description">
    /// The text, escaped only where JSON requires it (quotes, backslashes and control characters), or
    /// <see langword="null"/> to remove the description.
    /// </param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token
    /// or group has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path or the <c>$description</c> member is
    /// written more than once (<see cref="TokenErrorKind.DuplicateKey"/>), when <paramref name="description"/> holds an
    /// unpaired surrogate (<see cref="TokenErrorKind.InvalidUtf8"/>), or, with the document's own load error, when the
    /// document could not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// A new description goes after the token's last member, or, in a group, before its first token or group. When the
    /// description is already this text, or there is none to remove, the edit is applied without changing any text, so
    /// <see cref="Version"/> stays the same.
    /// </remarks>
    public TokenEditResult SetDescription(string path, string? description)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (editLock)
        {
            var current = state;
            if (FindObject(current, path, out var node) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var existing = node!.DescriptionMember;
            if (existing?.Supersedes is not null)
            {
                return Refuse(current, TokenErrorKind.DuplicateKey, path, $"{Named(path)} has more than one $description, so the edit cannot tell which to change.", existing.KeySpan.Start);
            }

            if (description is null)
            {
                return existing is null
                    ? TokenEditResult.Success
                    : Apply(current, MemberWriter.Remove(current.Source, node, IndexOf(node, existing)), verify: null);
            }

            if (JsonText.QuoteOrNull(description) is not { } quoted)
            {
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The description set on {Named(path)} holds an unpaired surrogate, which UTF-8 cannot encode.", node.Span.Start);
            }

            if (existing is not null)
            {
                return existing.ValueKind == RawValueKind.String && existing.Text == description
                    ? TokenEditResult.Success
                    : Apply(current, [new Splice(existing.ValueSpan, JsonText.Utf8(quoted))], verify: null);
            }

            var position = node.Kind == NodeKind.Group ? FirstChild(node) : node.Members.Count;
            var format = DocumentFormatting.Infer(current.Source).ForInsertion(node.Span.Start);
            var member = "\"$description\"" + format.NameSeparator + quoted;
            return Apply(current, [MemberWriter.Insert(current.Source, node, position, format, member)], verify: null);
        }
    }

    private TokenEditResult SetAliasText(string path, string target)
    {
        lock (editLock)
        {
            var current = state;
            if (FindValue(current, path, out _, out var value) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var offset = value!.ValueSpan.Start;
            if (!TokenPath.TryParse(target, out _))
            {
                return Refuse(current, TokenErrorKind.InvalidAliasSyntax, path, $"The alias set on '{path}' does not name a valid token path: a dot path of token names, with no empty name, no brace, and no name starting with $ except a final $root (spec 7.1.1).", offset);
            }

            var alias = "{" + target + "}";
            if (value.ValueKind == RawValueKind.String && value.Text == alias)
            {
                return TokenEditResult.Success;
            }

            // A valid path holds no unpaired surrogate: TryParse rejects none, but the text came from a .NET string, and a
            // lone surrogate cannot be written as UTF-8.
            if (JsonText.QuoteOrNull(alias) is not { } quoted)
            {
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The alias set on '{path}' holds an unpaired surrogate, which UTF-8 cannot encode.", offset);
            }

            return Apply(current, [new Splice(value.ValueSpan, JsonText.Utf8(quoted))], edited => VerifyValueEdit(current, edited, path, offset));
        }
    }

    // A literal value must fit a number token (D-08 applies only to SetValue's own text): a JSON number within double range.
    // An alias is checked after the edit, by resolution.
    private static TokenError? CheckLiteral(DocumentState current, string path, ObjectNode token, byte[] text, RawValueKind kind, string? decoded, int offset)
    {
        if (kind == RawValueKind.String && decoded is not null && AliasSyntax.Parse(decoded, out _, out _) != CurlyReferenceKind.NotAReference)
        {
            return null;
        }

        if (TypeDetermination.DeclaringNode(token)?.TypeMember?.Text != NumberType)
        {
            return null;
        }

        if (kind != RawValueKind.Number)
        {
            return Refusal(current, TokenErrorKind.TypeMismatch, path, $"The token '{path}' is a number token, so its value must be a JSON number.", offset);
        }

        return JsonNumber.TryParseDouble(text, out _)
            ? null
            : Refusal(current, TokenErrorKind.NumberOutOfRange, path, $"The number set on '{path}' is beyond the range of a double.", offset);
    }

    // T03.3.2: a value edit must not leave the edited token with a broken alias, must not break a token that resolved before
    // it, and must not write an alias inside a composite value that names no token. A token that was already broken for
    // another reason (no type) may stay so; the edit does not make it worse. Tokens pair up by document order, which a
    // value edit never changes.
    private TokenError? VerifyValueEdit(DocumentState current, DocumentState edited, string path, int offset)
    {
        var before = TokenResolver.Resolve(current.Source, current.Root, strict);
        var after = TokenResolver.Resolve(edited.Source, edited.Root, strict);
        if (!after.TryGet(path, out var token) || !before.TryGet(path, out var old))
        {
            return null;
        }

        if (token.IsBroken)
        {
            var cause = BreakingError(after, token);
            if (!old.IsBroken || cause.Kind is not TokenErrorKind.MissingType)
            {
                return Refusal(current, cause.Kind, path, $"The edit to '{path}' is refused: {cause.Message}", offset);
            }
        }

        if (before.Tokens.Count == after.Tokens.Count)
        {
            for (var i = 0; i < before.Tokens.Count; i++)
            {
                if (!before.Tokens[i].IsBroken && after.Tokens[i].IsBroken)
                {
                    var other = after.Tokens[i];
                    var cause = BreakingError(after, other);
                    return Refusal(current, cause.Kind, path, $"The edit to '{path}' would stop '{other.Path}' from resolving: {cause.Message}", offset);
                }
            }
        }

        return DanglingSubValueAlias(current, after, token, path, offset);
    }

    // The resolver reports no error for an alias inside a composite value; one that names no token is refused here.
    private static TokenError? DanglingSubValueAlias(DocumentState current, ResolvedTokens resolved, ResolvedToken token, string path, int offset)
    {
        foreach (var site in token.References)
        {
            if (site.Pointer.Length == 0 || resolved.TryGet(site.Target, out _))
            {
                continue;
            }

            return resolved.FindGroup(site.Target) is not null
                ? Refusal(current, TokenErrorKind.AliasToGroup, path, $"The alias at '{site.Pointer}' in the value of '{path}' names the group '{site.Target.Text}'; an alias can only name a token (spec 7.1.1).", offset)
                : Refusal(current, TokenErrorKind.MissingAliasTarget, path, $"The alias at '{site.Pointer}' in the value of '{path}' names '{site.Target.Text}', which is not a token in the document (spec 7.4.5).", offset);
        }

        return null;
    }

    // The error that keeps a broken token from resolving, as resolution reported it. A $type that is not a string is
    // reported when the document loads, not by resolution, so it has no entry there.
    private static TokenError BreakingError(ResolvedTokens resolved, ResolvedToken token)
    {
        var tokenPath = token.Path;
        foreach (var error in resolved.Errors)
        {
            if (error.Severity == TokenErrorSeverity.Error && error.Kind != TokenErrorKind.UnknownType && error.Path == tokenPath)
            {
                return error;
            }
        }

        return new TokenError(TokenErrorKind.MissingType, TokenErrorSeverity.Error, tokenPath, $"The token '{tokenPath}' has no type.", line: 0, column: 0);
    }

    // The first token or group member of a group, where a new group property goes; the member count when it has none.
    private static int FirstChild(ObjectNode group)
    {
        for (var i = 0; i < group.Members.Count; i++)
        {
            if (group.Members[i].Role is MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken)
            {
                return i;
            }
        }

        return group.Members.Count;
    }

    private static int IndexOf(ObjectNode node, Member member)
    {
        var members = node.Members;
        for (var i = 0; i < members.Count; i++)
        {
            if (members[i] == member)
            {
                return i;
            }
        }

        throw new InvalidOperationException("The member is not in this object.");
    }

    private static string Named(string path) => path.Length == 0 ? "the root group" : $"'{path}'";
}
