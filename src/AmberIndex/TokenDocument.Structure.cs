using System;
using System.Collections.Generic;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenDocument
{
    private const string RootName = "$root";

    /// <summary>
    /// Adds a token at the end of its group, writing it like its neighbours and creating any group on its path that does
    /// not exist yet.
    /// </summary>
    /// <param name="path">
    /// The new token's dot path, such as <c>Enemy.Range</c>, or <c>accent.$root</c> for a group's root token.
    /// Case-sensitive.
    /// </param>
    /// <param name="type">
    /// The token's <c>$type</c>, such as <c>number</c>, or <see langword="null"/> to write none, so the token takes the type
    /// of the token its alias names, else of the nearest group with a <c>$type</c> (spec 5.2.2).
    /// </param>
    /// <param name="valueJson">
    /// The token's <c>$value</c>: exactly one strict JSON value, such as <c>300</c> or <c>"{Base.Range}"</c>, written as for
    /// <see cref="SetRawValue(string, string)"/>.
    /// </param>
    /// <param name="description">The token's <c>$description</c>, or <see langword="null"/> to write none.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when the path
    /// is not a valid path for a new token (<see cref="TokenErrorKind.InvalidName"/>), when its group already has a member
    /// of that name, or a name on the path is written more than once or names a member that is not a group
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when a name on the path is a token
    /// (<see cref="TokenErrorKind.ValueAndChildren"/>, spec 6.1), when <paramref name="type"/> is empty or blank
    /// (<see cref="TokenErrorKind.InvalidPropertyValue"/>), when a name, the type, the value or the description holds an
    /// unpaired surrogate, written or, in the value, escaped (<see cref="TokenErrorKind.InvalidUtf8"/>), when
    /// <paramref name="valueJson"/> is not one strict JSON value (<see cref="TokenErrorKind.MalformedJson"/>) or, under
    /// <see cref="TokenLoadOptions.Strict"/>, uses a member name twice in one object
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when the token would not resolve (the kind of its error, for example
    /// <see cref="TokenErrorKind.MissingType"/> or <see cref="TokenErrorKind.MissingAliasTarget"/>, or
    /// <see cref="TokenErrorKind.TypeMismatch"/> or <see cref="TokenErrorKind.NumberOutOfRange"/> for a <c>number</c>
    /// value that is not a number within <see cref="double"/> range), when any string inside an object or array value
    /// reads as an alias that names no token or a group, when the edited text would hold more errors than the document
    /// holds now (the kind of the first new one), or, with the document's own load error, when the document could not be
    /// read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="valueJson"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The token is written with <c>$type</c>, <c>$value</c> and <c>$description</c>, in that order, those given. It is laid
    /// out like the nearest token in the same group (on one line or one member per line, with its padding, colon spacing,
    /// indent and trailing comma, except that under <see cref="TokenLoadOptions.Strict"/> no trailing comma is written),
    /// and new groups like the group they are added to: on one line in a single-line group or a compact file, otherwise
    /// one member per line, one indent step deeper per level, with the line break its neighbours use. An empty <c>{}</c>
    /// group in an expanded file opens onto its own lines. A value on several lines is indented as for
    /// <see cref="SetRawValue(string, string)"/>.
    /// <para>
    /// A path that exists only because its group inherits it through <c>$extends</c> can be added: the new local token
    /// replaces the inherited one whole in that group (spec 6.4.3), and the token it was inherited from is unchanged.
    /// </para>
    /// <para>An applied edit does not yet update a <see cref="TokenSet"/> this document is a layer of: the set keeps reading the version it resolved when <see cref="TokenSet.AddLayer(TokenDocument)"/> added the document.</para>
    /// </remarks>
    public TokenEditResult AddToken(string path, string? type, string valueJson, string? description)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(valueJson);
        return Add(path, new NewToken(type, valueJson, description), index: -1);
    }

    /// <summary>
    /// Adds a token at a position among its group's tokens and groups, writing it like its neighbours and creating any
    /// group on its path that does not exist yet.
    /// </summary>
    /// <param name="path">The new token's dot path, such as <c>Enemy.Range</c>. Case-sensitive.</param>
    /// <param name="type">The token's <c>$type</c>, or <see langword="null"/> to write none.</param>
    /// <param name="valueJson">The token's <c>$value</c>: exactly one strict JSON value.</param>
    /// <param name="description">The token's <c>$description</c>, or <see langword="null"/> to write none.</param>
    /// <param name="index">
    /// The position among the tokens and groups of the deepest group on <paramref name="path"/> that exists, counted in
    /// source order: 0 puts the new member before the first one, and their count puts it at the end of the group.
    /// </param>
    /// <returns>
    /// The result, as for <see cref="AddToken(string, string, string, string)"/>; also refused when
    /// <paramref name="index"/> is greater than the number of tokens and groups (<see cref="TokenErrorKind.PathNotFound"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="valueJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    /// <remarks>
    /// Members that are neither tokens nor groups (<c>$type</c>, <c>$extensions</c>, notes) are not counted; a new member
    /// at position 0 goes after the group's own properties that come before its first token or group.
    /// <para>An applied edit does not yet update a <see cref="TokenSet"/> this document is a layer of: the set keeps reading the version it resolved when <see cref="TokenSet.AddLayer(TokenDocument)"/> added the document.</para>
    /// </remarks>
    public TokenEditResult AddToken(string path, string? type, string valueJson, string? description, int index)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(valueJson);
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The position cannot be negative.");
        }

        return Add(path, new NewToken(type, valueJson, description), index);
    }

    /// <summary>
    /// Adds an empty group (<c>{}</c>) at the end of its parent group, creating any group on its path that does not exist
    /// yet.
    /// </summary>
    /// <param name="path">The new group's dot path, such as <c>Enemy.Elite</c>. Case-sensitive.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged, for the reasons of
    /// <see cref="AddToken(string, string, string, string)"/> that concern the path, and when it ends in <c>$root</c>,
    /// which names a token (<see cref="TokenErrorKind.InvalidRootToken"/>, spec 6.2).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>Groups are laid out as for <see cref="AddToken(string, string, string, string)"/>.<para>An applied edit does not yet update a <see cref="TokenSet"/> this document is a layer of: the set keeps reading the version it resolved when <see cref="TokenSet.AddLayer(TokenDocument)"/> added the document.</para></remarks>
    public TokenEditResult AddGroup(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Add(path, token: null, index: -1);
    }

    /// <summary>
    /// Deletes a token or a group with everything in it, removing its member, the one comma that goes with it and, when it
    /// has its line to itself, that line.
    /// </summary>
    /// <param name="path">The dot path of the token or group, such as <c>Enemy.Speed</c> or <c>accent.$root</c>. Case-sensitive.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged. Refused when no token
    /// or group has the path, or it is empty (the root group cannot be deleted; <see cref="TokenErrorKind.PathNotFound"/>),
    /// when the path is written more than once (<see cref="TokenErrorKind.DuplicateKey"/>), when an alias outside what is
    /// deleted names it or anything in it, as a whole value or as any string inside an object or array value
    /// (<see cref="TokenErrorKind.MissingAliasTarget"/>), or, with the document's own load error, when the document could
    /// not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The last member of an object takes the previous member's comma with it, unless the object ends with a trailing
    /// comma. Comments stay where they are, including one on the lines above the deleted member or after it on its line;
    /// an object left with only whitespace inside becomes <c>{}</c>. Aliases inside the deleted group may name each other.
    /// Only aliases in this document are checked.
    /// <para>An applied edit does not yet update a <see cref="TokenSet"/> this document is a layer of: the set keeps reading the version it resolved when <see cref="TokenSet.AddLayer(TokenDocument)"/> added the document.</para>
    /// </remarks>
    public TokenEditResult Delete(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (editLock)
        {
            var current = state;
            if (current.Root is not null && path.Length == 0)
            {
                return TokenEditResult.Refused(Unplaced(TokenErrorKind.PathNotFound, path, "The root group cannot be deleted."));
            }

            if (FindObject(current, path, out var node) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var parent = node!.Parent!;
            return Apply(path, current, MemberWriter.Remove(current.Source, parent, IndexOf(parent, node.Holder!)), views => ReferrerOf(views, node, path), resolves: true, structural: true);
        }
    }

    // The first reference outside node that names node or anything in it, which would name nothing after the delete: an
    // alias (the whole value, or inside an object or array value where the token's type reads one, ValueAliases), a $ref
    // pointer (a $ref token's, or a {"$ref"} object anywhere in a value), or a group's $extends. Matched name by name
    // against the deleted path, so a pointer's ~0 and ~1 escapes and a pointer through a group count. One pass over the
    // written tokens and groups.
    // A reference whose target the merged view still holds after the delete (an inherited token or group the deleted local
    // one overrode) is skipped: it still resolves, and the path pairing and resolution backstop refuse a target of another
    // type.
    private TokenError? ReferrerOf(CheckViews views, ObjectNode node, string path)
    {
        var current = views.Current;
        var after = views.After;
        var deleted = path.Split('.');
        var aliases = new List<TokenPath>();
        var pointers = new List<string>();
        foreach (var token in ResolvedOf(current).Tokens)
        {
            var written = token.Node;
            if (token.IsInherited || IsWithin(written, node))
            {
                continue;
            }

            aliases.Clear();
            pointers.Clear();
            if (written.RefMember is { Text: { } own })
            {
                pointers.Add(own);
            }

            if (written.ValueMember is { } value)
            {
                if (value is { ValueKind: RawValueKind.String, Text: { } text } && AliasSyntax.Parse(text, out var whole, out _) == CurlyReferenceKind.Reference)
                {
                    aliases.Add(whole);
                }

                ValueAliases.Collect(written, value, token.Type, aliases, pointers);
            }

            var at = (written.ValueMember ?? written.RefMember)?.ValueSpan.Start ?? written.Span.Start;
            foreach (var alias in aliases)
            {
                if (Names(deleted, alias) && !after.TryGet(alias, out _))
                {
                    return Refusal(current, TokenErrorKind.MissingAliasTarget, path, $"Deleting '{path}' would leave the alias in '{written.Path}' naming '{alias.Text}', which would no longer exist.", at);
                }
            }

            foreach (var pointer in pointers)
            {
                if (Names(deleted, pointer) && !StillThere(pointer, after))
                {
                    return Refusal(current, TokenErrorKind.MissingPointerTarget, path, $"Deleting '{path}' would leave the $ref '{pointer}' in '{written.Path}' pointing at nothing.", at);
                }
            }
        }

        return ExtendsReferrer(current, node, path, deleted, after);
    }

    // Whether the token a pointer names, or holds the place it points into, is still in the merged view.
    private static bool StillThere(string pointer, ResolvedTokens after) =>
        JsonPointer.TryParse(pointer, out var segments, out _)
        && JsonPointer.ToTarget(segments) is { Kind: JsonPointerTargetKind.Node or JsonPointerTargetKind.Value } target
        && after.TryGet(target.Path, out _);

    // The first group outside node whose $extends names node or anything in it ({group.path} or #/group/path, spec 6.4).
    private static TokenError? ExtendsReferrer(DocumentState current, ObjectNode node, string path, string[] deleted, ResolvedTokens after)
    {
        var open = new Stack<ObjectNode>();
        open.Push(current.Root!);
        while (open.Count > 0)
        {
            var group = open.Pop();
            if (group == node)
            {
                continue;
            }

            if (group.ExtendsMember is { Text: { } target } member
                && (AliasSyntax.Parse(target, out var aliased, out _) == CurlyReferenceKind.Reference
                    ? Names(deleted, aliased) && after.FindGroup(aliased) is null
                    : Names(deleted, target) && !GroupStillThere(target, after)))
            {
                return Refusal(current, TokenErrorKind.MissingExtendsTarget, path, $"Deleting '{path}' would leave the $extends of '{group.Path}' naming '{target}', which would no longer exist.", member.ValueSpan.Start);
            }

            foreach (var child in group.Members)
            {
                if (child is { Role: MemberRole.ChildGroup, SupersededBy: null, Node: { HasUnaddressableName: false } next })
                {
                    open.Push(next);
                }
            }
        }

        return null;
    }

    // Whether the group a #/ pointer $extends names is still in the merged view.
    private static bool GroupStillThere(string pointer, ResolvedTokens after) =>
        JsonPointer.TryParse(pointer, out var segments, out _)
        && JsonPointer.ToTarget(segments) is { Kind: JsonPointerTargetKind.Node } target
        && after.FindGroup(target.Path) is not null;

    // Whether an alias's path is the deleted path or runs through it.
    private static bool Names(string[] deleted, TokenPath alias)
    {
        var i = 0;
        foreach (var segment in alias.Segments)
        {
            if (i == deleted.Length)
            {
                return true;
            }

            if (!segment.SequenceEqual(deleted[i].AsSpan()))
            {
                return false;
            }

            i++;
        }

        return i == deleted.Length;
    }

    // Whether a same-document pointer's reference tokens start with the deleted path's names.
    private static bool Names(string[] deleted, string pointer)
    {
        if (!JsonPointer.TryParse(pointer, out var segments, out _) || segments.Length < deleted.Length)
        {
            return false;
        }

        for (var i = 0; i < deleted.Length; i++)
        {
            if (!string.Equals(segments[i], deleted[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // Whether any addressable group of the document has $extends.
    private static bool HasExtends(ObjectNode root)
    {
        var open = new Stack<ObjectNode>();
        open.Push(root);
        while (open.Count > 0)
        {
            var group = open.Pop();
            if (group.ExtendsMember is not null)
            {
                return true;
            }

            foreach (var child in group.Members)
            {
                if (child is { Role: MemberRole.ChildGroup, SupersededBy: null, Node: { HasUnaddressableName: false } next })
                {
                    open.Push(next);
                }
            }
        }

        return false;
    }

    private static bool IsWithin(ObjectNode node, ObjectNode ancestor)
    {
        for (var at = node; at is not null; at = at.Parent)
        {
            if (at == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private TokenEditResult Add(string path, NewToken? token, int index)
    {
        lock (editLock)
        {
            var current = state;
            if (current.Root is null)
            {
                return TokenEditResult.Refused(current.Errors[0]);
            }

            var what = token is null ? "group" : "token";
            if (!TokenPath.TryParse(path, out var parsed))
            {
                return TokenEditResult.Refused(Unplaced(TokenErrorKind.InvalidName, path, $"'{path}' is not a valid path for a new {what}: names are not empty, hold no brace or period, and do not start with $, except a final $root (spec 5.1.1, 6.2)."));
            }

            var names = parsed.GetSegments();
            if (token is null && names[names.Count - 1] == RootName)
            {
                return TokenEditResult.Refused(Unplaced(TokenErrorKind.InvalidRootToken, path, $"'{path}' cannot be a group: $root names a group's root token (spec 6.2)."));
            }

            // Checked before the walk: only a member whose name is written with an escaped unpaired surrogate keeps one, and
            // that member is raw content.
            var quoted = new List<string>(names.Count);
            foreach (var name in names)
            {
                if (JsonText.QuoteOrNull(name) is not { } written)
                {
                    return TokenEditResult.Refused(Unplaced(TokenErrorKind.InvalidUtf8, path, $"A name in the path of the new {what} holds an unpaired surrogate, which UTF-8 cannot encode."));
                }

                quoted.Add(written);
            }

            if (FindParent(current, path, names, out var group, out var depth) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            var position = group!.Members.Count;
            if (index >= 0 && !TryPosition(group, index, ref position))
            {
                return TokenEditResult.Refused(Unplaced(TokenErrorKind.PathNotFound, path, $"The position {index} does not exist in {Named(group.Path)}: a position counts its tokens and groups, from 0 to their count."));
            }

            var formatting = DocumentFormatting.Infer(current.Source, defaults);
            var layout = NewMemberText.For(current.Source, formatting, group, position, trailingCommas: !strict);
            List<(string Name, string Value)>? members = null;
            if (token is not null)
            {
                if (token.Members(path, layout.Format.Newline, formatting.Profile.IndentUnit, strict, out members) is { } invalid)
                {
                    return TokenEditResult.Refused(invalid);
                }
            }

            var text = layout.Member(quoted.GetRange(depth, quoted.Count - depth), members);
            var splice = MemberWriter.Insert(current.Source, group, position, layout.Format, text);
            // Every add resolves: a new group can turn an alias or pointer that named a missing token into one that names a
            // group, and, where $extends merges groups by path, replace an inherited token.
            return Apply(path, current, [splice], token is null ? null : views => VerifyNewToken(views, path), resolves: true, structural: true);
        }
    }

    // Walks the path's groups from the root: the deepest one that exists, and how many names lead to it. Every name but
    // the last may be missing (from there on, new groups are written); a name that exists must be a group, written once.
    private static TokenError? FindParent(DocumentState current, string path, IReadOnlyList<string> names, out ObjectNode? group, out int depth)
    {
        group = current.Root!;
        for (depth = 0; depth < names.Count; depth++)
        {
            var member = group.Find(names[depth]);
            if (member is null)
            {
                return null;
            }

            if (depth == names.Count - 1)
            {
                return Refusal(current, TokenErrorKind.DuplicateKey, path, $"'{path}' already exists: its group already has a member with that name.", member.KeySpan.Start);
            }

            var prefix = Prefix(names, depth + 1);
            if (member.Supersedes is not null)
            {
                return Refusal(current, TokenErrorKind.DuplicateKey, path, $"The name of '{prefix}' is written more than once in its group, so the edit to '{path}' cannot tell which to change.", member.KeySpan.Start);
            }

            if (member is { Role: MemberRole.ChildGroup, Node: { } child })
            {
                group = child;
                continue;
            }

            return member.Role is MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken
                ? Refusal(current, TokenErrorKind.ValueAndChildren, path, $"'{prefix}' is a token, and a token cannot hold tokens or groups (spec 6.1).", member.KeySpan.Start)
                : Refusal(current, TokenErrorKind.DuplicateKey, path, $"'{prefix}' already exists and is not a group, so '{path}' cannot be added under it.", member.KeySpan.Start);
        }

        return null;
    }

    private static string Prefix(IReadOnlyList<string> names, int count)
    {
        var builder = new System.Text.StringBuilder(names[0]);
        for (var i = 1; i < count; i++)
        {
            builder.Append('.').Append(names[i]);
        }

        return builder.ToString();
    }

    // The member index before which the index-th token or group of the group goes; its member count for the last position.
    private static bool TryPosition(ObjectNode group, int index, ref int position)
    {
        var seen = 0;
        for (var i = 0; i < group.Members.Count; i++)
        {
            if (IsChild(group.Members[i]))
            {
                if (seen == index)
                {
                    position = i;
                    return true;
                }

                seen++;
            }
        }

        return index == seen;
    }

    // A token or group a path reaches through this member, in source order: an earlier duplicate or an unaddressable name
    // is raw content, not a child.
    private static bool IsChild(Member member) =>
        member.Role is MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject or MemberRole.RootToken
        && member.SupersededBy is null
        && member.Node is { HasUnaddressableName: false };

    // A new token must resolve: no error of its own, and no alias inside an object or array value that names no token.
    private TokenError? VerifyNewToken(CheckViews views, string path)
    {
        var after = views.After;
        if (!after.TryGet(path, out var token))
        {
            return Unplaced(TokenErrorKind.PathNotFound, path, $"The new token '{path}' is not reachable by its path.");
        }

        // A later layer that defines the same path replaces the new token in the merged view (D-05); the pairing checks it.
        if (token.Layer != views.Layer)
        {
            return null;
        }

        if (token.IsBroken)
        {
            var cause = BreakingError(after, token);
            return Unplaced(cause.Kind, path, $"The new token '{path}' would not resolve: {cause.Message}");
        }

        var problem = LiteralProblem(path, token) ?? DanglingValueAlias(after, token, path);
        return problem is { } found ? Unplaced(found.Kind, path, found.Message) : null;
    }

    // A refusal about text that is not in the document yet, so it has no line and column.
    private static TokenError Unplaced(TokenErrorKind kind, string path, string message) =>
        new(kind, TokenErrorSeverity.Error, path, message, line: 0, column: 0);

    // The parts of a token to add, checked and written as JSON members.
    private sealed class NewToken
    {
        private readonly string? type;
        private readonly string valueJson;
        private readonly string? description;

        public NewToken(string? type, string valueJson, string? description)
        {
            this.type = type;
            this.valueJson = valueJson;
            this.description = description;
        }

        public TokenError? Members(string path, string newline, string indentUnit, bool strict, out List<(string Name, string Value)>? members)
        {
            members = new List<(string Name, string Value)>(3);
            if (type is not null)
            {
                if (string.IsNullOrWhiteSpace(type))
                {
                    return Unplaced(TokenErrorKind.InvalidPropertyValue, path, $"The $type of the new token '{path}' is empty; pass null to write no $type.");
                }

                if (JsonText.QuoteOrNull(type) is not { } quotedType)
                {
                    return Unplaced(TokenErrorKind.InvalidUtf8, path, $"The $type of the new token '{path}' holds an unpaired surrogate, which UTF-8 cannot encode.");
                }

                members.Add(("\"$type\"", quotedType));
            }

            var read = JsonText.TryReadRawValue(valueJson, newline, indentUnit, strict, out var layout, out _, out _);
            if (RawTextRefusal(read, path) is { } invalid)
            {
                return Unplaced(invalid.Kind, path, invalid.Message);
            }

            members.Add(("\"$value\"", layout));
            if (description is not null)
            {
                if (JsonText.QuoteOrNull(description) is not { } quotedDescription)
                {
                    return Unplaced(TokenErrorKind.InvalidUtf8, path, $"The description of the new token '{path}' holds an unpaired surrogate, which UTF-8 cannot encode.");
                }

                members.Add(("\"$description\"", quotedDescription));
            }

            return null;
        }
    }
}
