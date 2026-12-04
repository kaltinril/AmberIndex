using System;
using System.Collections.Generic;
using System.Diagnostics;
using AmberIndex.Internal;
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
    /// text, so <see cref="Version"/> stays the same; this holds even when that alias names no token, because an edit
    /// that changes nothing leaves no alias dangling that was not already.
    /// </para>
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetAlias(string path, string targetPath)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(targetPath);
        return SetAliasText(path, targetPath);
    }

    /// <summary>
    /// Sets a token's value to JSON text, replacing only the text of its <c>$value</c>: the way to edit a value of a type
    /// the library keeps raw, such as <c>color</c> or a non-standard <c>boolean</c>.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>brand.primary</c>. Case-sensitive.</param>
    /// <param name="valueJson">
    /// Exactly one JSON value, such as <c>true</c> or <c>{ "colorSpace": "srgb", "components": [1, 0, 0] }</c>, in strict
    /// JSON (no comments, no trailing commas). It is written without its surrounding whitespace; a value on several lines
    /// is written with the line break its neighbours use, each line indented by its nesting depth, one indent step of the
    /// file per level, past the line that holds <c>$value</c>.
    /// </param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused for the
    /// reasons of <see cref="SetAlias(string, string)"/> that apply (a string that is wholly an alias is checked as one),
    /// when <paramref name="valueJson"/> is not one strict JSON value (<see cref="TokenErrorKind.MalformedJson"/>), holds an
    /// unpaired surrogate, written or escaped as <c>\ud800</c> in a string or a member name
    /// (<see cref="TokenErrorKind.InvalidUtf8"/>), or, under <see cref="TokenLoadOptions.Strict"/>, uses a member name
    /// twice in one object (<see cref="TokenErrorKind.DuplicateKey"/>), when a <c>number</c> token would get a value that
    /// is not a number (<see cref="TokenErrorKind.TypeMismatch"/>) or one beyond the range of <see cref="double"/>
    /// (<see cref="TokenErrorKind.NumberOutOfRange"/>), when the token would have no type after the edit but has one now
    /// (<see cref="TokenErrorKind.MissingType"/>), when any string inside an object or array value reads as an alias that
    /// names no token (<see cref="TokenErrorKind.MissingAliasTarget"/>) or a group
    /// (<see cref="TokenErrorKind.AliasToGroup"/>), and when the edited text would hold more errors than the document
    /// holds now (the kind of the first new one).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="valueJson"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Except for a <c>number</c> token's value, the value is not checked against the token's type: types other than
    /// <c>number</c> are kept as raw JSON. When the new text is exactly the current text, the edit is applied without
    /// changing any text, so <see cref="Version"/> stays the same, even when an alias in it names no token: an edit that
    /// changes nothing leaves no alias dangling that was not already.
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetRawValue(string path, string valueJson)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(valueJson);
        using (EnterEdit())
        {
            var current = state;
            if (FindValue(current, path, out var token, out var value) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var offset = value!.ValueSpan.Start;
            var formatting = valueJson.IndexOfAny(['\r', '\n']) >= 0 ? DocumentFormatting.Infer(current.Source, defaults) : null;
            var newline = formatting?.ForInsertion(token!.Span.Start).Newline ?? "\n";
            var unit = formatting?.Profile.IndentUnit ?? string.Empty;
            var problem = JsonText.TryReadRawValue(valueJson, newline, unit, strict, out var layout, out _, out _);
            if (RawTextRefusal(problem, path) is { } invalid)
            {
                return Refuse(current, invalid.Kind, path, invalid.Message, offset);
            }

            var text = JsonText.Utf8(JsonText.Indented(layout, newline, MemberWriter.LineIndent(current.Source, value.KeySpan.Start)));

            if (current.Source.AsSpan(value.ValueSpan.Start, value.ValueSpan.Length).SequenceEqual(text))
            {
                return TokenEditResult.Success;
            }

            return Apply(path, current, [new Splice(value.ValueSpan, text)], views => VerifyValueEdit(views, path, offset), resolves: true);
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
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetDescription(string path, string? description)
    {
        ArgumentNullException.ThrowIfNull(path);
        using (EnterEdit())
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
                    : Apply(path, current, MemberWriter.Remove(current.Source, node, IndexOf(node, existing)), verify: null);
            }

            if (JsonText.QuoteOrNull(description) is not { } quoted)
            {
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The description set on {Named(path)} holds an unpaired surrogate, which UTF-8 cannot encode.", node.Span.Start);
            }

            if (existing is not null)
            {
                return existing.ValueKind == RawValueKind.String && existing.Text == description
                    ? TokenEditResult.Success
                    : Apply(path, current, [new Splice(existing.ValueSpan, JsonText.Utf8(quoted))], verify: null);
            }

            var position = node.Kind == NodeKind.Group ? FirstChild(node) : node.Members.Count;
            var format = DocumentFormatting.Infer(current.Source, defaults).ForInsertion(node.Span.Start);
            format = strict ? format.WithoutTrailingCommas() : format;
            var member = "\"$description\"" + format.NameSeparator + quoted;
            return Apply(path, current, [MemberWriter.Insert(current.Source, node, position, format, member)], verify: null);
        }
    }

    /// <summary>
    /// Sets, replaces or removes the <c>$type</c> of a token or group: a change replaces only its string, a new one is written
    /// as a member formatted like its neighbours (in a token before its <c>$value</c>, in a group before its first token or
    /// group), and a removal takes its member, comma and line.
    /// </summary>
    /// <param name="path">The dot path of the token or group, such as <c>Enemy.Speed</c>; the empty string for the document's root group.</param>
    /// <param name="type">The type, such as <c>number</c> or <c>dimension</c>, or <see langword="null"/> to remove the <c>$type</c>.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token or
    /// group has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path or the <c>$type</c> member is written more
    /// than once (<see cref="TokenErrorKind.DuplicateKey"/>), when <paramref name="type"/> is empty or blank
    /// (<see cref="TokenErrorKind.InvalidPropertyValue"/>) or holds an unpaired surrogate (<see cref="TokenErrorKind.InvalidUtf8"/>),
    /// when the new type leaves a token without a valid type or value, the token itself or, for a group, any token it types
    /// (the error's kind, such as <see cref="TokenErrorKind.TypeMismatch"/> or <see cref="TokenErrorKind.MissingType"/>; under
    /// <see cref="TokenLoadOptions.Strict"/>, <see cref="TokenErrorKind.UnknownType"/> for a type the format does not define),
    /// or, with the document's own load error, when the document could not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// When the type is already this text, or there is none to remove, the edit is applied without changing any text.
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetType(string path, string? type)
    {
        ArgumentNullException.ThrowIfNull(path);
        using (EnterEdit())
        {
            var current = state;
            if (FindObject(current, path, out var node) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var existing = node!.TypeMember;
            if (existing?.Supersedes is not null)
            {
                return Refuse(current, TokenErrorKind.DuplicateKey, path, $"{Named(path)} has more than one $type, so the edit cannot tell which to change.", existing.KeySpan.Start);
            }

            // Every type change can retype tokens (the token, or each token the group types), so each resolves the document.
            if (type is null)
            {
                return existing is null
                    ? TokenEditResult.Success
                    : Apply(path, current, MemberWriter.Remove(current.Source, node, IndexOf(node, existing)), verify: null, resolves: true);
            }

            if (string.IsNullOrWhiteSpace(type))
            {
                return Refuse(current, TokenErrorKind.InvalidPropertyValue, path, $"The $type set on {Named(path)} is empty; pass null to remove the $type.", node.Span.Start);
            }

            if (JsonText.QuoteOrNull(type) is not { } quoted)
            {
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The $type set on {Named(path)} holds an unpaired surrogate, which UTF-8 cannot encode.", node.Span.Start);
            }

            if (existing is not null)
            {
                return existing.ValueKind == RawValueKind.String && existing.Text == type
                    ? TokenEditResult.Success
                    : Apply(path, current, [new Splice(existing.ValueSpan, JsonText.Utf8(quoted))], verify: null, resolves: true);
            }

            var position = node.Kind == NodeKind.Group ? FirstChild(node) : FirstValueMember(node);
            return Apply(path, current, [NewMember(current, node, position, "\"$type\"", quoted)], verify: null, resolves: true);
        }
    }

    /// <summary>
    /// Sets a token's <c>$type</c> and its <c>$value</c> as one edit, so a token can take a type its current value does not
    /// fit (a <c>number</c> becoming a <c>dimension</c>), which <see cref="SetType"/> and <see cref="SetRawValue"/> each
    /// refuse alone: only the text of the <c>$type</c> member and of the value changes, as those two edits write it.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>Enemy.Speed</c>. Case-sensitive.</param>
    /// <param name="type">
    /// The token's own type, such as <c>dimension</c>, or <see langword="null"/> to remove its own <c>$type</c> (it then
    /// takes its group's type or its alias target's).
    /// </param>
    /// <param name="valueJson">Exactly one JSON value in strict JSON, written as <see cref="SetRawValue"/> writes it.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused for the reasons
    /// of <see cref="SetType"/> and <see cref="SetRawValue"/> that apply to the edit as a whole: no token has the path, or
    /// it names a group (<see cref="TokenErrorKind.PathNotFound"/>); the path, the <c>$type</c>, the <c>$value</c> or the
    /// <c>$ref</c> is written more than once (<see cref="TokenErrorKind.DuplicateKey"/>); <paramref name="type"/> is empty
    /// or blank (<see cref="TokenErrorKind.InvalidPropertyValue"/>) or either text holds an unpaired surrogate
    /// (<see cref="TokenErrorKind.InvalidUtf8"/>); <paramref name="valueJson"/> is not one strict JSON value
    /// (<see cref="TokenErrorKind.MalformedJson"/>); the token would be left without a valid type or value (the error's
    /// kind, such as <see cref="TokenErrorKind.TypeMismatch"/> or <see cref="TokenErrorKind.MissingType"/>); an alias in
    /// the value would name no token (<see cref="TokenErrorKind.MissingAliasTarget"/>); a token that resolves now would
    /// stop resolving, such as one with a <c>$type</c> of its own that names the edited token (the kind of that token's
    /// error); or, with the document's own load error, when the document could not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="valueJson"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// A new <c>$type</c> goes before the token's value; a removed one takes its member, comma and line. A token that takes
    /// its value from a <c>$ref</c> pointer gets the value in its place: the <c>$ref</c> member becomes a <c>$value</c>
    /// member, keeping its position and the text around it.
    /// </para>
    /// <para>
    /// When the type and the value are already these, the edit is applied without changing any text, so
    /// <see cref="Version"/> stays the same.
    /// </para>
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetTypeAndValue(string path, string? type, string valueJson)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(valueJson);
        using (EnterEdit())
        {
            var current = state;
            if (FindObject(current, path, out var token) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            if (token!.Kind == NodeKind.Group)
            {
                return TokenEditResult.Refused(PathNotFound(path, $"The path '{Excerpt.Of(path)}' names a group; only a token has a value."));
            }

            var isReference = token.Kind == NodeKind.Reference;
            var value = isReference ? token.RefMember! : token.ValueMember!;
            if (value.Supersedes is not null)
            {
                return Refuse(current, TokenErrorKind.DuplicateKey, path, $"{Named(path)} has more than one {value.Key}, so the edit cannot tell which to change.", value.KeySpan.Start);
            }

            var existing = token.TypeMember;
            if (existing?.Supersedes is not null)
            {
                return Refuse(current, TokenErrorKind.DuplicateKey, path, $"{Named(path)} has more than one $type, so the edit cannot tell which to change.", existing.KeySpan.Start);
            }

            string? quoted = null;
            if (type is not null)
            {
                if (string.IsNullOrWhiteSpace(type))
                {
                    return Refuse(current, TokenErrorKind.InvalidPropertyValue, path, $"The $type set on {Named(path)} is empty; pass null to remove the $type.", token.Span.Start);
                }

                quoted = JsonText.QuoteOrNull(type);
                if (quoted is null)
                {
                    return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The $type set on {Named(path)} holds an unpaired surrogate, which UTF-8 cannot encode.", token.Span.Start);
                }
            }

            var offset = value.ValueSpan.Start;
            var formatting = valueJson.IndexOfAny(['\r', '\n']) >= 0 ? DocumentFormatting.Infer(current.Source, defaults) : null;
            var newline = formatting?.ForInsertion(token.Span.Start).Newline ?? "\n";
            var unit = formatting?.Profile.IndentUnit ?? string.Empty;
            var problem = JsonText.TryReadRawValue(valueJson, newline, unit, strict, out var layout, out _, out _);
            if (RawTextRefusal(problem, path) is { } invalid)
            {
                return Refuse(current, invalid.Kind, path, invalid.Message, offset);
            }

            var text = JsonText.Utf8(JsonText.Indented(layout, newline, MemberWriter.LineIndent(current.Source, value.KeySpan.Start)));
            var splices = new List<Splice>();
            if (isReference)
            {
                splices.Add(new Splice(value.KeySpan, JsonText.Utf8("\"$value\"")));
                splices.Add(new Splice(value.ValueSpan, text));
            }
            else if (!current.Source.AsSpan(value.ValueSpan.Start, value.ValueSpan.Length).SequenceEqual(text))
            {
                splices.Add(new Splice(value.ValueSpan, text));
            }

            if (quoted is null)
            {
                if (existing is not null)
                {
                    splices.AddRange(MemberWriter.Remove(current.Source, token, IndexOf(token, existing)));
                }
            }
            else if (existing is null)
            {
                splices.Add(NewMember(current, token, FirstValueMember(token), "\"$type\"", quoted));
            }
            else if (existing.ValueKind != RawValueKind.String || existing.Text != type)
            {
                splices.Add(new Splice(existing.ValueSpan, JsonText.Utf8(quoted)));
            }

            if (splices.Count == 0)
            {
                return TokenEditResult.Success;
            }

            // An insertion at the start of the value's member goes before the member's own change.
            splices.Sort((a, b) => a.Span.Start != b.Span.Start ? a.Span.Start.CompareTo(b.Span.Start) : a.Span.Length.CompareTo(b.Span.Length));
            return Apply(path, current, splices, views => VerifyValueEdit(views, path, offset), resolves: true);
        }
    }

    /// <summary>
    /// Marks a token or group deprecated, with or without a reason, or removes its <c>$deprecated</c>: a change replaces only
    /// its value, a new one is written as a member formatted like its neighbours (after a token's last member, before a
    /// group's first token or group), and a removal takes its member, comma and line.
    /// </summary>
    /// <param name="path">The dot path of the token or group; the empty string for the document's root group.</param>
    /// <param name="deprecated">Whether it is deprecated; <see langword="false"/> removes <c>$deprecated</c>.</param>
    /// <param name="reason">The reason, written as <c>"$deprecated": "reason"</c>, or <see langword="null"/> for <c>"$deprecated": true</c>.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token or
    /// group has the path (<see cref="TokenErrorKind.PathNotFound"/>), when the path or the <c>$deprecated</c> member is
    /// written more than once (<see cref="TokenErrorKind.DuplicateKey"/>), when <paramref name="reason"/> holds an unpaired
    /// surrogate (<see cref="TokenErrorKind.InvalidUtf8"/>), or, with the document's own load error, when the document could
    /// not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="deprecated"/> is <see langword="false"/> and <paramref name="reason"/> is not null.</exception>
    /// <remarks>
    /// When <c>$deprecated</c> already says this, or there is none to remove, the edit is applied without changing any text.
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetDeprecated(string path, bool deprecated, string? reason)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!deprecated && reason is not null)
        {
            throw new ArgumentException("A reason is written only for a deprecated token or group.", nameof(reason));
        }

        using (EnterEdit())
        {
            var current = state;
            if (FindObject(current, path, out var node) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var existing = node!.DeprecatedMember;
            if (existing?.Supersedes is not null)
            {
                return Refuse(current, TokenErrorKind.DuplicateKey, path, $"{Named(path)} has more than one $deprecated, so the edit cannot tell which to change.", existing.KeySpan.Start);
            }

            if (!deprecated)
            {
                return existing is null
                    ? TokenEditResult.Success
                    : Apply(path, current, MemberWriter.Remove(current.Source, node, IndexOf(node, existing)), verify: null);
            }

            var text = reason is null ? "true" : JsonText.QuoteOrNull(reason);
            if (text is null)
            {
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The deprecation reason set on {Named(path)} holds an unpaired surrogate, which UTF-8 cannot encode.", node.Span.Start);
            }

            var utf8 = JsonText.Utf8(text);
            if (existing is not null)
            {
                return node.Bytes(existing.ValueSpan).SequenceEqual(utf8)
                    ? TokenEditResult.Success
                    : Apply(path, current, [new Splice(existing.ValueSpan, utf8)], verify: null);
            }

            var position = node.Kind == NodeKind.Group ? FirstChild(node) : node.Members.Count;
            return Apply(path, current, [NewMember(current, node, position, "\"$deprecated\"", text)], verify: null);
        }
    }

    // A new member written like its neighbours at the insertion point, without a trailing comma under Strict.
    private Splice NewMember(DocumentState current, ObjectNode node, int position, string name, string value)
    {
        var format = DocumentFormatting.Infer(current.Source, defaults).ForInsertion(node.Span.Start);
        format = strict ? format.WithoutTrailingCommas() : format;
        return MemberWriter.Insert(current.Source, node, position, format, name + format.NameSeparator + value);
    }

    // Where a token's $type goes: before its $value or $ref, else after its last member.
    private static int FirstValueMember(ObjectNode token)
    {
        for (var i = 0; i < token.Members.Count; i++)
        {
            if (token.Members[i].Name is "$value" or "$ref")
            {
                return i;
            }
        }

        return token.Members.Count;
    }

    private TokenEditResult SetAliasText(string path, string target)
    {
        using (EnterEdit())
        {
            var current = state;
            if (FindValue(current, path, out _, out var value) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var offset = value!.ValueSpan.Start;
            if (!TokenPath.TryParse(target, out _))
            {
                return Refuse(current, TokenErrorKind.InvalidAliasSyntax, path, $"The alias set on '{Excerpt.Of(path)}' does not name a valid token path: a dot path of token names, with no empty name, no brace, and no name starting with $ except a final $root (spec 7.1.1).", offset);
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
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"The alias set on '{Excerpt.Of(path)}' holds an unpaired surrogate, which UTF-8 cannot encode.", offset);
            }

            return Apply(path, current, [new Splice(value.ValueSpan, JsonText.Utf8(quoted))], views => VerifyValueEdit(views, path, offset), resolves: true);
        }
    }

    // Why raw JSON text a caller passed cannot be written, as a refusal's kind and message; null when it can.
    private static (TokenErrorKind Kind, string Message)? RawTextRefusal(RawTextProblem problem, string path) => problem switch
    {
        RawTextProblem.UnpairedSurrogate => (TokenErrorKind.InvalidUtf8, $"The value for '{Excerpt.Of(path)}' holds an unpaired surrogate, written or escaped, which no text can hold."),
        RawTextProblem.NotOneValue => (TokenErrorKind.MalformedJson, $"The value for '{Excerpt.Of(path)}' is not exactly one JSON value without comments or trailing commas."),
        RawTextProblem.DuplicateName => (TokenErrorKind.DuplicateKey, $"The value for '{Excerpt.Of(path)}' uses a member name twice in one object, which Strict reports as an error."),
        _ => null,
    };

    // A literal value must fit the type the token has after the edit, as resolution types it (its own $type, else the
    // nearest group's after $extends, spec 6.7.3): only number is resolved in v1, so only a number token is checked, for a
    // JSON number within double range. A whole-value reference takes its target's type and is checked by resolution.
    private static (TokenErrorKind Kind, string Message)? LiteralProblem(string path, ResolvedToken token)
    {
        if (token.Type != TypedValues.NumberType || token.Node.ValueMember is not { } value || IsWholeReference(token))
        {
            return null;
        }

        if (value.ValueKind != RawValueKind.Number)
        {
            return (TokenErrorKind.TypeMismatch, $"The token '{Excerpt.Of(path)}' is a number token, so its value must be a JSON number.");
        }

        return JsonNumber.TryParseDouble(token.Node.Raw(value).Utf8.Span, out _)
            ? null
            : (TokenErrorKind.NumberOutOfRange, $"The number set on '{Excerpt.Of(path)}' is beyond the range of a double.");
    }

    private static bool IsWholeReference(ResolvedToken token)
    {
        foreach (var site in token.References)
        {
            if (site.Pointer.Length == 0)
            {
                return true;
            }
        }

        return false;
    }

    // A value edit must not leave the edited token with a broken alias, must not break a token that resolved before
    // it (written or inherited, paired by path), and must not write an alias inside an object or array value that names no
    // token. A token that was already broken for another reason (no type) may stay so; the edit does not make it worse.
    private TokenError? VerifyValueEdit(CheckViews views, string path, int offset)
    {
        var current = views.Current;
        var before = views.Before;
        var after = views.After;

        // A value edit replaces the text of one $value, which never adds or removes a written token, so the edited path names
        // a token in both versions.
        var found = after.TryGet(path, out var token) & before.TryGet(path, out var old);
        Debug.Assert(found, "A value edit changed which written tokens the document holds.");

        // A later layer that defines the same path replaces the edited token in the merged view (D-05), so only that view's
        // tokens are checked, by the pairing below; the edited token's own checks apply where it is the one in the view.
        var own = token.Layer == views.Layer;
        if (own && token.IsBroken)
        {
            var cause = BreakingError(after, token);
            if (!old.IsBroken || cause.Kind is not TokenErrorKind.MissingType)
            {
                return Refusal(current, cause.Kind, path, $"The edit to '{Excerpt.Of(path)}' is refused: {cause.Message}", offset);
            }
        }

        // Tokens pair by path: past the $extends path budget a value edit can change which inherited copies are listed.
        if (FirstNewlyBrokenByPath(before, after) is { } other)
        {
            var cause = BreakingError(after, other);
            return Refusal(current, cause.Kind, path, $"The edit to '{Excerpt.Of(path)}' would stop '{Excerpt.Of(other.Path)}' from resolving: {cause.Message}", offset);
        }

        var problem = own ? LiteralProblem(path, token) ?? DanglingValueAlias(after, token, path) : null;
        return problem is { } issue ? Refusal(current, issue.Kind, path, issue.Message, offset) : null;
    }

    // The resolver reports no error for an alias inside an object or array value, and records one only where the value's
    // type parses; every such alias that names no token is refused here, at the positions ValueAliases reads for
    // the token's type (matrix A18). Pointers are checked by resolution, which reports a dangling one.
    private static (TokenErrorKind Kind, string Message)? DanglingValueAlias(ResolvedTokens resolved, ResolvedToken token, string path)
    {
        if (token.Node.ValueMember is not { } value)
        {
            return null;
        }

        var targets = new List<TokenPath>();
        ValueAliases.Collect(token.Node, value, token.Type, targets, pointers: null);
        foreach (var target in targets)
        {
            if (resolved.TryGet(target, out _))
            {
                continue;
            }

            return resolved.FindGroup(target) is not null
                ? (TokenErrorKind.AliasToGroup, $"An alias inside the value of '{Excerpt.Of(path)}' names the group '{Excerpt.Of(target.Text)}'; an alias can only name a token (spec 7.1.1).")
                : (TokenErrorKind.MissingAliasTarget, $"An alias inside the value of '{Excerpt.Of(path)}' names '{Excerpt.Of(target.Text)}', which is not a token in the document (spec 7.4.5).");
        }

        return null;
    }

    // The error that keeps a broken token from resolving, as resolution reported it: at the token, else along its break
    // (the token whose error it depends on), each also at the written token an inherited copy is copied from, since past
    // the $extends path budget a copy's own error may go unreported. A $type that is not a string is reported when the
    // document loads, not by resolution, so it has no entry there.
    internal static TokenError BreakingError(ResolvedTokens resolved, ResolvedToken token)
    {
        var at = token;
        for (var step = 0; at is not null && step < 4; step++)
        {
            if ((ErrorAt(resolved, at.Path) ?? (at.IsInherited ? ErrorAt(resolved, at.Node.Path) : null)) is { } error)
            {
                return error;
            }

            at = at.BrokenBy == at ? null : at.BrokenBy;
        }

        var tokenPath = token.Path;
        return new TokenError(TokenErrorKind.MissingType, TokenErrorSeverity.Error, tokenPath, $"The token '{Excerpt.Of(tokenPath)}' has no type.", line: 0, column: 0);
    }

    private static TokenError? ErrorAt(ResolvedTokens resolved, string path)
    {
        foreach (var error in resolved.Errors)
        {
            if (error.Severity == TokenErrorSeverity.Error && error.Kind != TokenErrorKind.UnknownType && error.Path == path)
            {
                return error;
            }
        }

        return null;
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

    private static string Named(string path) => path.Length == 0 ? "the root group" : $"'{Excerpt.Of(path)}'";
}
