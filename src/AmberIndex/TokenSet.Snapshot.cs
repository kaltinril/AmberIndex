using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using AmberIndex.Internal;
using AmberIndex.Reading;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <content>The private state class: one immutable state of the set, built off to the side and published whole.</content>
public sealed partial class TokenSet
{
    /// <summary>One state of the set: its layers, what resolving them found, and what is built from it on first use.</summary>
    private sealed class Snapshot
    {
        public static readonly Snapshot Empty = new([], [], [], [], TokenResolver.Resolve(Array.Empty<ResolveLayer>()), [], HandleTable.Empty, [], generation: 0);

        // Each layer's last content that read as JSON, resolved in its place while the document's current content does not
        // (B1: handles and queries keep that layer's values, in error); null for a layer never read.
        private readonly ResolveLayer?[] lastParsed;

        // For a layer resolved from its last parsed content: the entry Errors holds for its current content (MalformedJson
        // or the like), the error its tokens report; null for every other layer.
        private readonly TokenError?[] staleErrors;

        private readonly ResolvedTokens resolved;
        private IReadOnlyList<TokenInfo>? listing;
        private HashSet<object>? inError;

        private readonly IReadOnlyList<TokenError> baseErrors;
        private readonly TokenError[] handleErrors;

        private Snapshot(
            TokenDocument[] documents, TokenError?[] readFailures, ResolveLayer?[] lastParsed, TokenError?[] staleErrors, ResolvedTokens resolved,
            IReadOnlyList<TokenError> baseErrors, HandleTable handles, TokenError[] handleErrors, int generation)
        {
            this.lastParsed = lastParsed;
            this.staleErrors = staleErrors;
            Documents = documents;
            ReadFailures = readFailures;
            Layers = Array.AsReadOnly(documents);
            this.resolved = resolved;
            this.baseErrors = baseErrors;
            this.handleErrors = handleErrors;
            Errors = handleErrors.Length == 0 ? baseErrors : Combine(baseErrors, handleErrors);
            Handles = handles;
            Generation = generation;
        }

        // Each layer's read failure (ReadFailed), kept until the layer is read again; null for a layer read.
        public TokenError?[] ReadFailures { get; }

        public EffectiveGroup? Root => resolved.Root;

        // The state every live handle reads here (object model section 6).
        public HandleTable Handles { get; }

        // Grows by one with every change to the set's tokens, values or errors; a new handle alone does not change it.
        public int Generation { get; }

        public TokenDocument[] Documents { get; }

        public ReadOnlyCollection<TokenDocument> Layers { get; }

        public IReadOnlyList<TokenError> Errors { get; }

        public IReadOnlyList<TokenInfo> Listing
        {
            get
            {
                if (Volatile.Read(ref listing) is { } built)
                {
                    return built;
                }

                built = BuildListing();
                Volatile.Write(ref listing, built);
                return built;
            }
        }

        // The tokens and groups an Error-severity entry names, found by walking each entry's path, so no token's or group's
        // path is built to compare. Warnings never count.
        private HashSet<object> NamedByErrors
        {
            get
            {
                if (Volatile.Read(ref inError) is { } built)
                {
                    return built;
                }

                built = [];
                foreach (var error in Errors)
                {
                    if (error.Severity == TokenErrorSeverity.Error && error.Path is { } path && Find(path) is { } entry)
                    {
                        built.Add((object?)entry.Token ?? entry.Group!);
                    }
                }

                Volatile.Write(ref inError, built);
                return built;
            }
        }

        public static Snapshot Build(TokenDocument[] documents, Snapshot previous, TokenError?[] readFailures)
        {
            var layers = new ResolveLayer[documents.Length];
            var loadErrors = new IReadOnlyList<TokenError>[documents.Length];
            var parsed = new ResolveLayer?[documents.Length];
            var stale = new bool[documents.Length];
            for (var i = 0; i < documents.Length; i++)
            {
                layers[i] = documents[i].ToLayer(out loadErrors[i]);
                parsed[i] = layers[i];
                if (layers[i].Root is null && previous.LastParsedOf(documents[i]) is { } good)
                {
                    // Content that does not read as JSON: keep resolving the layer's last good content in its place.
                    layers[i] = good;
                    parsed[i] = good;
                    stale[i] = true;
                }
                else if (layers[i].Root is null)
                {
                    parsed[i] = null;
                }
            }

            var resolved = TokenResolver.Resolve(layers);
            var staleErrors = new TokenError?[documents.Length];
            var errors = new List<TokenError>();
            for (var i = 0; i < documents.Length; i++)
            {
                // A layer's load errors, then its resolution findings, ordered by position; at one position, load errors first.
                var layerErrors = new List<TokenError>();
                if (readFailures[i] is { } failure)
                {
                    layerErrors.Add(failure.InLayer(documents[i], i));
                }

                foreach (var error in loadErrors[i])
                {
                    var listed = error.InLayer(documents[i], i);
                    layerErrors.Add(listed);
                    if (stale[i])
                    {
                        staleErrors[i] ??= listed;
                    }
                }

                // A layer resolved from its last good content reports its current content's error alone: findings in the old
                // text would count lines and columns in text the document no longer holds.
                if (!stale[i])
                {
                    foreach (var error in resolved.LayerErrors[i])
                    {
                        layerErrors.Add(error.InLayer(documents[i], i));
                    }
                }

                errors.AddRange(StableByPosition(layerErrors));
            }

            CarryLastGood(previous.resolved.Root, resolved.Root);
            return new Snapshot(documents, readFailures, parsed, staleErrors, resolved, errors.AsReadOnly(), previous.Handles, previous.handleErrors, previous.Generation + 1);
        }

        // Object model section 6: a token broken now keeps the value it had in the previous state, its own or the one it was
        // already carrying. The two merged views are walked together by name, so no path is built.
        private static void CarryLastGood(EffectiveGroup? before, EffectiveGroup? after)
        {
            if (before is null || after is null)
            {
                return;
            }

            var open = new List<(EffectiveGroup Before, EffectiveGroup After)> { (before, after) };
            while (open.Count > 0)
            {
                var (old, now) = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                foreach (var entry in now.Children)
                {
                    if (old.Find(entry.Name) is not { } was)
                    {
                        continue;
                    }

                    if (entry.Token is { } token && (token.IsBroken || token.KeptRaw) && was.Token is { } previous)
                    {
                        token.LastGood = LastGood(previous);
                    }
                    else if (entry.Group is { } group && was.Group is { } earlier)
                    {
                        open.Add((earlier, group));
                    }
                }
            }
        }

        // This state as patched from another, and the token it replaced and its replacement.
        private Snapshot? patchedFrom;
        private ResolvedToken? replaced;
        private ResolvedToken? replacement;

        // Tokens something depends on (an alias or pointer names them, a {"$ref"} or alias inside another token's value
        // reads them) and written tokens with copies inherited through $extends: never patched. Built once per resolution,
        // shared by its patches.
        private Pins? pins;

        public (ResolvedToken Before, ResolvedToken After)? PatchedFrom(Snapshot previous) =>
            ReferenceEquals(patchedFrom, previous) && replaced is not null ? (replaced, replacement!) : null;

        // A number set over a number on a token of this layer, applied by patching this state, or null when the edit
        // must resolve every layer: the token must be a literal number written in this layer and winning the merge, nothing
        // may depend on it, the layer must be read from its current content, and no resolution finding of the layer may sit
        // after the value on its line (a number edit adds no line break, so only those would move). The patched state shares
        // everything else with this one, which stays unchanged.
        public Snapshot? TryPatch(int layer, TokenDocument document, string path)
        {
            if (staleErrors[layer] is not null || lastParsed[layer] is null)
            {
                return null;
            }

            var entry = Find(path);
            if (entry?.Token is not { } token
                || token.Layer != layer || token.IsInherited || token.IsBroken || token.KeptRaw || token.IsWholeReference
                || token.Target is not null || token.References.Count != 0 || token.Kind != TokenValueKind.Number
                || !string.Equals(token.Type, "number", StringComparison.Ordinal) || token.Node.Kind != NodeKind.Token)
            {
                return null;
            }

            var pinned = pins ??= Pins.Of(this);
            if (pinned.Holds(token) || token.Node.ValueMember is not { } written)
            {
                return null;
            }

            // The node's own source, not the layer's latest: after a patch the other tokens keep the nodes the resolution
            // read, whose spans and whose findings' positions are in that source's coordinates. A patched token's node is
            // the one its patch read, where its value's column differs from the resolution's when an earlier token on the
            // same line was patched first. That drift is safe: the earlier patch found no finding after its own value on
            // the line, so none sits after this one, and the drift can only make a finding before this value look as if it
            // sat after it, which refuses the patch.
            var (line, column) = DocumentReader.PositionOf(token.Node.Source, written.ValueSpan.Start);
            foreach (var finding in resolved.LayerErrors[layer])
            {
                if (finding.Line == line && finding.Column > column)
                {
                    return null;
                }
            }

            var current = document.ToLayer(out var loadErrors);
            if (current.Root is null || TokenDocument.FindNode(current.Root, path) is not { } node
                || node.ValueMember is not { ValueKind: RawValueKind.Number } value
                || !Internal.Numbers.JsonNumber.TryParseDouble(node.Bytes(value.ValueSpan), out var number))
            {
                return null;
            }

            var copy = token.WithNumber(
                node, number, Internal.Numbers.JsonNumber.SingleOf(node.Bytes(value.ValueSpan), number), node.Raw(value.ValueSpan, RawValueKind.Number, token.Type));
            if (CopyPath(path, entry, copy) is not { } root)
            {
                return null;
            }

            var tokens = new List<ResolvedToken>(resolved.Tokens);
            var index = tokens.IndexOf(token);
            if (index >= 0)
            {
                tokens[index] = copy;
            }

            var parsed = (ResolveLayer?[])lastParsed.Clone();
            parsed[layer] = current;
            var patched = new Snapshot(
                Documents, ReadFailures, parsed, staleErrors, new ResolvedTokens(root, tokens, resolved.LayerErrors, resolved.Sites),
                LayerErrorsReplaced(layer, document, loadErrors), Handles, handleErrors, Generation + 1)
            {
                patchedFrom = this,
                replaced = token,
                replacement = copy,
                pins = pinned,
            };
            return patched;
        }

        // The merged view with the token at the path replaced: each group from the root down to it copied, the rest shared.
        private EffectiveGroup? CopyPath(string path, EffectiveEntry entry, ResolvedToken copy)
        {
            var groups = new List<(EffectiveGroup Group, string Name)>();
            var group = resolved.Root;
            var start = 0;
            while (group is not null)
            {
                var end = path.IndexOf('.', start);
                var name = end < 0 ? path.Substring(start) : path.Substring(start, end - start);
                groups.Add((group, name));
                if (end < 0)
                {
                    break;
                }

                group = group.Find(name)?.Group;
                start = end + 1;
            }

            if (group is null)
            {
                return null;
            }

            var replacement = new EffectiveEntry(entry.Name, copy.Node, entry.TokenLayer, null) { Token = copy };
            for (var i = groups.Count - 1; i >= 0; i--)
            {
                var (holder, name) = groups[i];
                var copied = holder.With(name, replacement);
                replacement = new EffectiveEntry(holder.Name, null, 0, copied);
            }

            return replacement.Group;
        }

        // This state's errors with one layer's listed again, as Build lists them: its load errors taken from its document's
        // current version (an edit moved their columns), then its resolution findings, which TryPatch made sure did not move.
        private IReadOnlyList<TokenError> LayerErrorsReplaced(int layer, TokenDocument document, IReadOnlyList<TokenError> loadErrors)
        {
            var layerErrors = new List<TokenError>();
            if (ReadFailures[layer] is { } failure)
            {
                layerErrors.Add(failure.InLayer(document, layer));
            }

            foreach (var error in loadErrors)
            {
                layerErrors.Add(error.InLayer(document, layer));
            }

            foreach (var error in resolved.LayerErrors[layer])
            {
                layerErrors.Add(error.InLayer(document, layer));
            }

            var errors = new List<TokenError>(baseErrors.Count);
            var placed = false;
            foreach (var error in baseErrors)
            {
                if (error.LayerIndex == layer)
                {
                    continue;
                }

                if (!placed && error.LayerIndex > layer)
                {
                    errors.AddRange(StableByPosition(layerErrors));
                    placed = true;
                }

                errors.Add(error);
            }

            if (!placed)
            {
                errors.AddRange(StableByPosition(layerErrors));
            }

            return errors.AsReadOnly();
        }

        /// <summary>The tokens of one resolution that something depends on, so a patch would change more than one token.</summary>
        private sealed class Pins
        {
            private readonly HashSet<ResolvedToken> referenced = [];
            private readonly HashSet<ObjectNode> inherited = [];

            public static Pins Of(Snapshot snapshot)
            {
                var pins = new Pins();
                foreach (var token in snapshot.resolved.Tokens)
                {
                    if (token.Target is { } target)
                    {
                        pins.referenced.Add(target);
                    }

                    if (token.ValueToken is { } holder && !ReferenceEquals(holder, token))
                    {
                        pins.referenced.Add(holder);
                    }

                    foreach (var reference in token.References)
                    {
                        if (snapshot.Find(reference.Target.Text)?.Token is { } named)
                        {
                            pins.referenced.Add(named);
                        }
                    }

                    if (token.IsInherited)
                    {
                        pins.inherited.Add(token.Node);
                    }
                }

                // A {"$ref"} or alias inside any value (a color component, a dimension's number, a composite's sub-value, a
                // raw value's member) stands in the token its walk ended in, which the holder's value then depends on. The
                // resolver followed each once, whichever token's value holds it; the tokens' own References list only those
                // a composite's parser records.
                foreach (var site in snapshot.resolved.Sites)
                {
                    if (site.Location is { } place)
                    {
                        pins.referenced.Add(place.Holder);
                    }
                }

                return pins;
            }

            public bool Holds(ResolvedToken token) => referenced.Contains(token) || inherited.Contains(token.Node);
        }

        // The same state with another handle-state table: a new handle joined it, or a rebuild refreshed every handle.
        public Snapshot WithHandles(HandleTable handles, TokenError[]? errors = null) =>
            new(Documents, ReadFailures, lastParsed, staleErrors, resolved, baseErrors, handles, errors ?? handleErrors, Generation)
            {
                patchedFrom = patchedFrom,
                replaced = replaced,
                replacement = replacement,
                pins = pins,
            };

        // The last content of a document that read as JSON, if it is a layer here.
        private ResolveLayer? LastParsedOf(TokenDocument document)
        {
            var index = Array.IndexOf(Documents, document);
            return index >= 0 ? lastParsed[index] : null;
        }

        // The error a token reports while its layer is resolved from its last good content; null when the layer is current.
        public TokenError? StaleError(int layer) => layer < staleErrors.Length ? staleErrors[layer] : null;

        private static IReadOnlyList<TokenError> Combine(IReadOnlyList<TokenError> first, TokenError[] then)
        {
            var all = new List<TokenError>(first.Count + then.Length);
            all.AddRange(first);
            all.AddRange(then);
            return all.AsReadOnly();
        }

        // The error-severity entry at a path, the one a token in error reports.
        public TokenError? ErrorAt(string path)
        {
            foreach (var error in baseErrors)
            {
                if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
                {
                    return error;
                }
            }

            return null;
        }

        // The value a token carries forward from this state: its own; while it is broken, the one it already carries; while a
        // Violation leaves it raw, its raw value with the typed value it already carries.
        private static GoodValue? LastGood(ResolvedToken previous)
        {
            if (previous.IsBroken)
            {
                return previous.LastGood;
            }

            if (previous.KeptRaw && previous.LastGood is { } kept)
            {
                return new GoodValue(kept.Kind, kept.Number, kept.Single, kept.Typed, previous.Value!.Value);
            }

            return new GoodValue(previous.Kind, previous.Number, previous.Single, previous.Typed, previous.Value!.Value);
        }

        // What a dot path names, found name by name over slices of the path: nothing is allocated, and a long group name is
        // never copied into a key. An empty name finds nothing (spec 5.1.1).
        public EffectiveEntry? Find(string path)
        {
            var group = resolved.Root;
            var start = 0;
            while (group is not null)
            {
                var end = path.IndexOf('.', start);
                var name = end < 0 ? path.AsSpan(start) : path.AsSpan(start, end - start);
                if (name.Length == 0 || group.Find(name) is not { } entry)
                {
                    return null;
                }

                if (end < 0)
                {
                    return entry;
                }

                group = entry.Group;
                start = end + 1;
            }

            return null;
        }

        public ResolvedToken Token(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            var entry = Find(path);
            if (entry?.Token is { } token)
            {
                return token;
            }

            if (entry?.Group is { } group)
            {
                var root = group.Find("$root")?.Token is not null
                    ? $" Its root token is '{Excerpt.Of(path)}.$root' (spec 6.2)."
                    : string.Empty;
                throw new KeyNotFoundException($"'{Excerpt.Of(path)}' is a group, not a token.{root}");
            }

            throw new KeyNotFoundException($"No token has the path '{Excerpt.Of(path)}'.");
        }

        // A token in error: the exception names the error reported at its path, which says why it has no value.
        public InvalidOperationException InError(string path, ResolvedToken token)
        {
            foreach (var error in Errors)
            {
                if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
                {
                    return new InvalidOperationException($"The token '{Excerpt.Of(path)}' has no value: {TokenErrorNames.Of(error.Kind)}: {error.Message}");
                }
            }

            return new InvalidOperationException(token.Type is null
                ? $"The token '{Excerpt.Of(path)}' has no value: its type cannot be determined."
                : $"The token '{Excerpt.Of(path)}' has no value: it is in error.");
        }

        // A token of a typed type with no typed value: in error, or kept raw with the finding that says why (a Violation).
        public InvalidOperationException NotTyped(string path, ResolvedToken token, string type)
        {
            if (token.IsBroken)
            {
                return InError(path, token);
            }

            // The finding that left the value raw: at the token, or for an alias at the end of its chain, of a kind that can
            // leave a typed type raw, preferring the layer that defines that token.
            var source = token.IsWholeReference && token.ValueToken is { } end ? end : token;
            var sourcePath = source.Path;
            TokenError? found = null;
            foreach (var error in Errors)
            {
                if (error.Kind is TokenErrorKind.UnknownUnit or TokenErrorKind.UnknownColorSpace or TokenErrorKind.TypeMismatch
                    && string.Equals(error.Path, sourcePath, StringComparison.Ordinal))
                {
                    found ??= error;
                    if (error.LayerIndex == source.Layer)
                    {
                        found = error;
                        break;
                    }
                }
            }

            var at = ReferenceEquals(source, token) ? string.Empty : $" at '{Excerpt.Of(sourcePath)}'";
            return new InvalidOperationException(found is null
                ? $"The token '{Excerpt.Of(path)}' has no {type} value; it is kept raw."
                : $"The token '{Excerpt.Of(path)}' has no {type} value; it is kept raw: {TokenErrorNames.Of(found.Kind)}{at}: {found.Message}");
        }

        // What the listing shows for one token or group. No path is built here; the entry builds its own when read.
        public TokenInfo Describe(EffectiveEntry entry)
        {
            if (entry.Group is { } group)
            {
                var (deprecated, reason) = Deprecation(null, group);
                return new TokenInfo(
                    group, group.Type?.Member.Text, TokenValueKind.Raw, group.Description?.Member.Text, deprecated, reason,
                    Raw(group.Extensions), group.Layer, isInherited: group.Local is null, NamedByErrors.Contains(group));
            }

            var token = entry.Token!;
            var node = token.Node;
            var (tokenDeprecated, tokenReason) = Deprecation(node.DeprecatedMember, token.Group);
            return new TokenInfo(
                token, token.Type, token.Kind, node.Description, tokenDeprecated, tokenReason,
                node.Extensions, token.Layer, token.IsInherited, NamedByErrors.Contains(token) || StaleError(token.Layer) is not null);
        }

        private static List<TokenError> StableByPosition(List<TokenError> errors)
        {
            var order = new int[errors.Count];
            for (var i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) =>
            {
                var x = errors[a];
                var y = errors[b];
                var compared = x.Line.CompareTo(y.Line);
                compared = compared != 0 ? compared : x.Column.CompareTo(y.Column);
                return compared != 0 ? compared : a.CompareTo(b);
            });

            var sorted = new List<TokenError>(order.Length);
            foreach (var i in order)
            {
                sorted.Add(errors[i]);
            }

            return sorted;
        }

        // Every group and token of the merged view, each group before what it holds (the order resolution collected the
        // tokens in).
        private IReadOnlyList<TokenInfo> BuildListing()
        {
            var list = new List<TokenInfo>();
            if (resolved.Root is not { } root)
            {
                return list.AsReadOnly();
            }

            var open = new List<(EffectiveGroup Group, int Next)> { (root, 0) };
            while (open.Count > 0)
            {
                var (group, next) = open[open.Count - 1];
                if (next == group.Children.Count)
                {
                    open.RemoveAt(open.Count - 1);
                    continue;
                }

                open[open.Count - 1] = (group, next + 1);
                var entry = group.Children[next];
                if (entry.Group is not null || entry.Token is not null)
                {
                    list.Add(Describe(entry));
                }

                if (entry.Group is { } child)
                {
                    open.Add((child, 0));
                }
            }

            return list.AsReadOnly();
        }

        private static RawTokenValue? Raw(LayerMember? member) => member is { } written ? written.Node.Raw(written.Member) : null;

        // Spec 5.2.4, 6.3.1: the nearest valid $deprecated, the token's own first, then each group up the merged view, so a
        // group's flag reaches what it holds and a child's own false overrides it.
        private static (bool Deprecated, string? Reason) Deprecation(Member? own, EffectiveGroup? group)
        {
            if (Decide(own) is { } decided)
            {
                return decided;
            }

            for (; group is not null; group = group.Parent)
            {
                if (Decide(group.Deprecated?.Member) is { } inherited)
                {
                    return inherited;
                }
            }

            return (false, null);
        }

        private static (bool, string?)? Decide(Member? member) => member?.ValueKind switch
        {
            RawValueKind.True => (true, null),
            RawValueKind.False => (false, null),
            RawValueKind.String => (true, member.Text),
            _ => null,
        };
    }
}
