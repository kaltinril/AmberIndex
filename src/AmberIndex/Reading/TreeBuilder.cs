using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal;

namespace AmberIndex.Reading;

/// <summary>
/// Builds the document tree from the loader's single <see cref="Utf8JsonReader"/> pass (D-02), one token at a time:
/// groups, tokens and reference objects with their members, key and value spans over the original bytes, duplicate
/// links (D-07), and the name, member and property findings of spec 5, 6.1 and 6.2 (object model sections 1 and 3).
/// Each object is classified when it closes, once all its members are known; nothing is read twice.
/// </summary>
internal sealed class TreeBuilder
{
    private const string Value = "$value";
    private const string Type = "$type";
    private const string Description = "$description";
    private const string Deprecated = "$deprecated";
    private const string Extensions = "$extensions";
    private const string Extends = "$extends";
    private const string Ref = "$ref";
    private const string RootKey = "$root";
    private const string Schema = "$schema";

    private const string SurrogateMessage =
        "This string holds an escaped unpaired surrogate (\\uD800 to \\uDFFF without its pair), which is not valid Unicode text.";

    private readonly byte[] source;
    private readonly int contentStart;
    private readonly ErrorCollector errors;

    // Frames are reused by depth, so a deep or wide file allocates one frame per nesting level, not per container.
    private readonly List<Frame> frames = [];
    private int depth;

    // The member of the innermost node whose name was read last and whose value comes next.
    private Member? pending;

    public TreeBuilder(byte[] source, int contentStart, ErrorCollector errors)
    {
        this.source = source;
        this.contentStart = contentStart;
        this.errors = errors;
    }

    public ObjectNode? Root { get; private set; }

    /// <summary>
    /// Gets the path of the innermost token or group around the reader's position, or null outside the root object.
    /// </summary>
    public string? EnclosingPath => depth == 0 ? null : Top.Owner.Path;

    /// <summary>Takes the reader's current token; <paramref name="start"/> is its offset in the content after any BOM.</summary>
    public void Add(ref Utf8JsonReader reader, int start)
    {
        var offset = contentStart + start;
        switch (reader.TokenType)
        {
            case JsonTokenType.PropertyName:
                AddName(ref reader, offset);
                break;

            case JsonTokenType.StartObject:
            case JsonTokenType.StartArray:
                Open(reader.TokenType == JsonTokenType.StartObject, offset);
                break;

            case JsonTokenType.EndObject:
            case JsonTokenType.EndArray:
                Close(offset + 1);
                break;

            default:
                AddScalar(ref reader, offset);
                break;
        }
    }

    private Frame Top => frames[depth - 1];

    private void AddName(ref Utf8JsonReader reader, int offset)
    {
        var keySpan = new TextSpan(offset, reader.ValueSpan.Length + 2);
        var frame = Top;
        var decoded = TryGetString(ref reader, out var name);
        var key = name;
        if (!decoded)
        {
            errors.Add(TokenErrorKind.InvalidUtf8, offset, frame.Owner.Path, SurrogateMessage);
            name = Encoding.UTF8.GetString(source, keySpan.Start + 1, keySpan.Length - 2);
            key = UnescapeKeepingSurrogates(source, keySpan.Start + 1, keySpan.End - 1);
        }

        if (frame.Node is { } node)
        {
            var member = new Member(name, key, decoded, keySpan);
            if (node.Add(member) is { } earlier)
            {
                earlier.SupersededBy = member;
                member.Supersedes = earlier;
                ReportDuplicate(node, name, offset, earlier.KeySpan.Start);
            }

            pending = member;
        }
        else
        {
            // An object inside a value: only duplicates are checked (D-07 applies to every object).
            var names = frame.ValueNames!;
            if (names.TryGetValue(key, out var earlierOffset))
            {
                ReportDuplicate(frame.Owner, name, offset, earlierOffset);
            }

            names[key] = offset;
        }
    }

    private void Open(bool isObject, int offset)
    {
        if (depth == 0)
        {
            Root = new ObjectNode(source, parent: null, holder: null, offset);
            Push(Root, holder: null, Root, isObject: true);
            return;
        }

        var frame = Top;
        var holder = frame.Node is not null ? pending : null;
        pending = null;
        if (holder is null)
        {
            Push(node: null, holder: null, frame.Owner, isObject);
            return;
        }

        holder.ValueKind = isObject ? RawValueKind.Object : RawValueKind.Array;
        holder.ValueSpan = new TextSpan(offset, 1);
        if (!isObject || !IsNodeName(holder))
        {
            Push(node: null, holder, frame.Owner, isObject);
            return;
        }

        var parent = frame.Node!;
        var child = new ObjectNode(source, parent, holder, offset);
        holder.Node = child;
        if (!holder.IsNameDecoded)
        {
            child.HasUnaddressableName = true;
        }
        else if (!string.Equals(holder.Name, RootKey, StringComparison.Ordinal))
        {
            CheckName(frame, parent, holder, child);
        }

        Push(child, holder, child, isObject: true);
    }

    private void Close(int end)
    {
        var frame = Top;
        depth--;
        if (frame.Holder is { } holder)
        {
            holder.ValueSpan = TextSpan.FromBounds(holder.ValueSpan.Start, end);
        }

        if (frame.Node is { } node)
        {
            node.Span = TextSpan.FromBounds(node.Span.Start, end);
            Classify(node);
            node.Findings = (frame.ErrorsAtOpen, errors.Count);
        }
    }

    private void AddScalar(ref Utf8JsonReader reader, int offset)
    {
        if (Top.Node is not { } node || pending is not { } member)
        {
            return;
        }

        pending = null;
        var isString = reader.TokenType == JsonTokenType.String;
        member.ValueSpan = new TextSpan(offset, reader.ValueSpan.Length + (isString ? 2 : 0));
        member.ValueKind = reader.TokenType switch
        {
            JsonTokenType.String => RawValueKind.String,
            JsonTokenType.Number => RawValueKind.Number,
            JsonTokenType.True => RawValueKind.True,
            JsonTokenType.False => RawValueKind.False,
            _ => RawValueKind.Null,
        };

        if (!isString)
        {
            return;
        }

        switch (member.Name)
        {
            case Type or Description or Deprecated or Ref or Extends:
                if (TryGetString(ref reader, out var text))
                {
                    member.Text = text;
                }
                else
                {
                    errors.Add(TokenErrorKind.InvalidUtf8, offset, node.Path, SurrogateMessage);
                }

                break;

            // Alias detection reads every whole $value string unescaped (object model section 3), so one that cannot be
            // unescaped is reported here, once. Only a string wholly in braces can be an alias, so only that one is kept.
            case Value when reader.ValueIsEscaped || IsBraced(reader.ValueSpan):
                if (!TryGetString(ref reader, out var value))
                {
                    errors.Add(TokenErrorKind.InvalidUtf8, offset, node.Path, SurrogateMessage);
                }
                else if (value.Length >= 2 && value[0] == '{' && value[value.Length - 1] == '}')
                {
                    member.Text = value;
                }

                break;
        }
    }

    private static bool IsBraced(ReadOnlySpan<byte> text) =>
        text.Length >= 2 && text[0] == (byte)'{' && text[text.Length - 1] == (byte)'}';

    private void Push(ObjectNode? node, Member? holder, ObjectNode owner, bool isObject)
    {
        if (depth == frames.Count)
        {
            frames.Add(new Frame());
        }

        var frame = frames[depth++];
        frame.Node = node;
        frame.Holder = holder;
        frame.Owner = owner;
        frame.ErrorsAtOpen = errors.Count;
        frame.CaseInsensitiveNames?.Clear();
        if (node is null && isObject)
        {
            frame.ValueNames ??= new Dictionary<string, int>(StringComparer.Ordinal);
            frame.ValueNames.Clear();
        }
    }

    // Spec 5.1.1 for a child name; and the spec 5.1 case-only warning against earlier siblings.
    private void CheckName(Frame frame, ObjectNode parent, Member holder, ObjectNode child)
    {
        if (!TokenPath.IsValidName(holder.Name.AsSpan(), out var syntax))
        {
            child.HasUnaddressableName = true;
            if (syntax == PathSyntaxError.EmptyName)
            {
                errors.Add(TokenErrorKind.EmptyName, holder.KeySpan.Start, parent.Path,
                    "A token or group named with the empty string cannot be reached by an alias or a dot path.");
            }
            else
            {
                errors.Add(TokenErrorKind.InvalidName, holder.KeySpan.Start, parent.Path,
                    $"The name '{Excerpt.Of(holder.Name)}' contains '{{', '}}' or '.', which no token or group name may hold (spec 5.1.1); it is kept but cannot be reached by a path.");
            }
        }

        frame.CaseInsensitiveNames ??= new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);
        if (frame.CaseInsensitiveNames.TryGetValue(holder.Name, out var sibling))
        {
            if (!string.Equals(sibling.Name, holder.Name, StringComparison.Ordinal))
            {
                errors.Add(TokenErrorKind.CaseOnlyNameCollision, holder.KeySpan.Start, parent.Path,
                    $"The names '{Excerpt.Of(sibling.Name)}' and '{Excerpt.Of(holder.Name)}' differ only by case; both are kept as separate tokens or groups (spec 5.1).");
            }
        }
        else
        {
            frame.CaseInsensitiveNames.Add(holder.Name, holder);
        }
    }

    private void Classify(ObjectNode node)
    {
        var isDocumentRoot = node.Parent is null;
        var isRootToken = node.Holder is { IsNameDecoded: true } holder && string.Equals(holder.Name, RootKey, StringComparison.Ordinal);
        var value = node.Find(Value);
        var reference = node.Find(Ref);
        node.Kind = isDocumentRoot ? NodeKind.Group
            : value is not null ? NodeKind.Token
            : reference is { ValueKind: RawValueKind.String } ? NodeKind.Reference
            : NodeKind.Group;

        var hasChildren = false;
        var noteNamedLikeAToken = false;
        foreach (var member in node.Members)
        {
            member.Role = RoleOf(node, member);
            var effective = member.SupersededBy is null;
            if (member.Node is { } child && IsRawContent(node, member, child))
            {
                // No path reaches the object, so it is raw content of this node: its own findings would name a path that
                // does not exist or that belongs to another token. What says why it is unreachable is reported here.
                errors.Demote(child.Findings.Start, child.Findings.End, node);
                if (member.Role == MemberRole.UnknownProperty)
                {
                    member.Node = null;
                }
            }

            switch (member.Role)
            {
                case MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject:
                    hasChildren |= effective;
                    if (effective && node.Kind != NodeKind.Group)
                    {
                        if (isRootToken)
                        {
                            errors.Add(TokenErrorKind.InvalidRootToken, member.KeySpan.Start, node.Path,
                                "A $root token cannot hold child tokens or groups (spec 6.2); they are kept but not listed.");
                        }
                        else
                        {
                            errors.Add(TokenErrorKind.ValueAndChildren, member.KeySpan.Start, node.Path,
                                $"A token cannot also hold the child '{Excerpt.Of(member.Name)}' (spec 6.1); the child is kept but not listed.");
                        }
                    }

                    break;

                case MemberRole.RootToken:
                    hasChildren |= effective;
                    if (member.Node is { Kind: NodeKind.Group } rootGroup)
                    {
                        rootGroup.HasUnaddressableName = true;
                    }

                    if (effective && member.Node is null or { Kind: NodeKind.Group })
                    {
                        // A $root object keeps its own path, the spelling an alias to it would use (spec 6.2).
                        errors.Add(TokenErrorKind.InvalidRootToken, member.KeySpan.Start, member.Node?.Path ?? node.Path,
                            "$root must be a token: an object with $value (spec 6.2).");
                    }

                    break;

                case MemberRole.NoteMember when effective:
                    noteNamedLikeAToken |= member.Name is "value" or "type";
                    errors.Add(TokenErrorKind.InvalidMember, member.KeySpan.Start, node.Path,
                        $"'{Excerpt.Of(member.Name)}' is not a token, group or DTCG property, so other tools may reject the file; it is kept as written. Put a note in $description (spec 5.2.1) or tool data in $extensions (spec 5.2.3).");
                    break;

                case MemberRole.UnknownProperty when effective:
                    if (!(isDocumentRoot && string.Equals(member.Name, Schema, StringComparison.Ordinal)))
                    {
                        errors.Add(TokenErrorKind.UnknownProperty, member.KeySpan.Start, node.Path,
                            $"'{Excerpt.Of(member.Name)}' is not a DTCG property of a {KindName(node.Kind)}; names beginning with $ are reserved (spec 5.1.1). It is kept as written.");
                    }

                    break;

                case MemberRole.Ref when effective && node.Kind == NodeKind.Token:
                    errors.Add(TokenErrorKind.RefAndValue, member.KeySpan.Start, node.Path,
                        "A token cannot have both $value and $ref (spec 6.1, 7.1.2); both are kept, and the token has no value.");
                    break;

                case MemberRole.Value when effective && isDocumentRoot:
                    errors.Add(TokenErrorKind.InvalidRootToken, member.KeySpan.Start, node.Path,
                        "The document's root object is a group and cannot have $value (spec 6.1).");
                    break;
            }
        }

        CheckPropertyKind(node, node.TypeMember, RawValueKind.String, "$type must be a JSON string naming a DTCG type (spec 5.2.2).");
        CheckPropertyKind(node, node.ExtendsMember, RawValueKind.String, "$extends must be a string naming a group, {group.path} or #/group/path (spec 6.4.5); the group inherits nothing.");
        CheckPropertyKind(node, node.DescriptionMember, RawValueKind.String, "$description must be a JSON string (spec 5.2.1).");
        CheckPropertyKind(node, node.ExtensionsMember, RawValueKind.Object, "$extensions must be a JSON object (spec 5.2.3).");
        if (node.DeprecatedMember is { ValueKind: not (RawValueKind.True or RawValueKind.False or RawValueKind.String) } deprecated)
        {
            errors.Add(TokenErrorKind.InvalidPropertyValue, deprecated.ValueSpan.Start, node.Path,
                "$deprecated must be true, false or a string giving the reason (spec 5.2.4).");
        }

        if (node.Kind != NodeKind.Group || isDocumentRoot)
        {
            return;
        }

        if (!isRootToken && !hasChildren && node.ExtendsMember is null && (node.TypeMember is not null || noteNamedLikeAToken))
        {
            errors.Add(TokenErrorKind.IncompleteToken, node.Holder!.KeySpan.Start, node.Path,
                "This group has no tokens or groups but looks like a token without $value; add $value if it is meant to be a token (spec 6.5).");
        }
    }

    private void CheckPropertyKind(ObjectNode node, Member? member, RawValueKind expected, string message)
    {
        if (member is not null && member.ValueKind != expected)
        {
            errors.Add(TokenErrorKind.InvalidPropertyValue, member.ValueSpan.Start, node.Path, message);
        }
    }

    private void ReportDuplicate(ObjectNode owner, string name, int offset, int earlierOffset) =>
        errors.Add(TokenErrorKind.DuplicateKey, offset, owner.Path,
            $"The member '{Excerpt.Of(name)}' appears more than once in one object; this later one is used and the one at ", earlierOffset, " is ignored.");

    private static MemberRole RoleOf(ObjectNode node, Member member)
    {
        if (IsNodeName(member) && !string.Equals(member.Name, RootKey, StringComparison.Ordinal))
        {
            return member.Node switch
            {
                null => MemberRole.NoteMember,
                { Kind: NodeKind.Token } => MemberRole.ChildToken,
                { Kind: NodeKind.Reference } => MemberRole.ChildRefObject,
                _ => MemberRole.ChildGroup,
            };
        }

        if (!member.IsNameDecoded)
        {
            return MemberRole.UnknownProperty;
        }

        return member.Name switch
        {
            Value => MemberRole.Value,
            Type => MemberRole.Type,
            Description => MemberRole.Description,
            Deprecated => MemberRole.Deprecated,
            Extensions => MemberRole.Extensions,
            Extends when node.Kind == NodeKind.Group => MemberRole.Extends,
            RootKey when node.Kind == NodeKind.Group => MemberRole.RootToken,
            Ref when node.Kind != NodeKind.Group => MemberRole.Ref,
            _ => MemberRole.UnknownProperty,
        };
    }

    // A non-$ name is a token or group name (spec 5.1.1); $root is the one $ key that names a token (spec 6.2). The key,
    // not the name, is tested: a name that cannot be unescaped is kept as its escaped text, which may hide a $ as \u0024.
    private static bool IsNodeName(Member member) =>
        member.Key.Length == 0 || member.Key[0] != '$' || (member.IsNameDecoded && string.Equals(member.Name, RootKey, StringComparison.Ordinal));

    // An object no path reaches: a $root in a token, a superseded duplicate, a name no path can hold, a child of a token,
    // or a $root that is not a token.
    private static bool IsRawContent(ObjectNode node, Member member, ObjectNode child) =>
        member.SupersededBy is not null
        || child.HasUnaddressableName
        || member.Role switch
        {
            MemberRole.UnknownProperty => true,
            MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject => node.Kind != NodeKind.Group,
            MemberRole.RootToken => child.Kind == NodeKind.Group,
            _ => false,
        };

    private static string KindName(NodeKind kind) => kind switch
    {
        NodeKind.Token => "token",
        NodeKind.Reference => "reference token",
        _ => "group",
    };

    // The reader has already checked every escape; each \uXXXX becomes its UTF-16 code unit, paired or not.
    private static string UnescapeKeepingSurrogates(byte[] source, int start, int end)
    {
        var text = new StringBuilder(end - start);
        var i = start;
        while (i < end)
        {
            var backslash = Array.IndexOf(source, (byte)'\\', i, end - i);
            var runEnd = backslash < 0 ? end : backslash;
            text.Append(Encoding.UTF8.GetString(source, i, runEnd - i));
            if (backslash < 0)
            {
                break;
            }

            var escape = source[backslash + 1];
            if (escape == (byte)'u')
            {
                var unit = 0;
                for (var digit = backslash + 2; digit < backslash + 6; digit++)
                {
                    unit = (unit << 4) | HexValue(source[digit]);
                }

                text.Append((char)unit);
                i = backslash + 6;
            }
            else
            {
                text.Append(escape switch
                {
                    (byte)'b' => '\b',
                    (byte)'f' => '\f',
                    (byte)'n' => '\n',
                    (byte)'r' => '\r',
                    (byte)'t' => '\t',
                    _ => (char)escape,
                });
                i = backslash + 2;
            }
        }

        return text.ToString();
    }

    private static int HexValue(byte digit) => digit <= (byte)'9' ? digit - '0' : (digit | 0x20) - 'a' + 10;

    // Utf8JsonReader throws InvalidOperationException for an escaped unpaired surrogate ("\ud800"): valid JSON
    // grammar, already past the UTF-8 check, but no text. A load never throws, so that becomes a finding.
    private static bool TryGetString(ref Utf8JsonReader reader, out string text)
    {
        var decoded = JsonStrings.TryGetString(ref reader, out var value);
        text = value ?? string.Empty;
        return decoded;
    }

    private sealed class Frame
    {
        public ObjectNode? Node { get; set; }

        public Member? Holder { get; set; }

        public ObjectNode Owner { get; set; } = null!;

        public Dictionary<string, int>? ValueNames { get; set; }

        public Dictionary<string, Member>? CaseInsensitiveNames { get; set; }

        public int ErrorsAtOpen { get; set; }
    }
}
