using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal.Numbers;
using AmberIndex.Internal.Values;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>The tokens of resolved layers, in listing order, and the problems resolution found.</summary>
internal sealed class ResolvedTokens
{
    private readonly EffectiveGroup? root;

    internal ResolvedTokens(EffectiveGroup? root, List<ResolvedToken> tokens, TokenError[][] layerErrors)
    {
        this.root = root;
        Tokens = tokens;
        LayerErrors = layerErrors;
        var all = new List<TokenError>();
        foreach (var errors in layerErrors)
        {
            all.AddRange(errors);
        }

        Errors = all.AsReadOnly();
    }

    /// <summary>Gets every token of the merged view, written and inherited, in listing order (matrix A24).</summary>
    public IReadOnlyList<ResolvedToken> Tokens { get; }

    /// <summary>Gets the problems resolution found, layer by layer, each in source order; load errors are not repeated.</summary>
    public IReadOnlyList<TokenError> Errors { get; }

    /// <summary>Gets each layer's findings, in source order, positioned in that layer's text.</summary>
    internal TokenError[][] LayerErrors { get; }

    /// <summary>Gets the document's root group in the merged view; null when the document could not be read.</summary>
    internal EffectiveGroup? Root => root;

    public bool TryGet(string path, out ResolvedToken token)
    {
        token = null!;
        return TokenPath.TryParse(path, out var parsed) && TryGet(parsed, out token);
    }

    internal bool TryGet(TokenPath path, out ResolvedToken token)
    {
        token = TokenResolver.Navigate(root, path)?.Token!;
        return token is not null;
    }

    /// <summary>Returns the group of the merged view a path names, or null.</summary>
    internal EffectiveGroup? FindGroup(TokenPath path) => TokenResolver.Navigate(root, path)?.Group;
}

/// <summary>
/// Determines every addressable token's type: its own <c>$type</c>, else the resolved type of the token its whole value
/// references, else the nearest group's <c>$type</c> (spec 5.2.2; conformance matrix A05); follows curly-brace aliases and
/// <c>$ref</c> JSON Pointers to the value they resolve to (spec 7.1, 7.2.2, 7.3), and reports what stops one (spec 7.4.5).
/// Never guesses a type from a value.
/// </summary>
/// <remarks>
/// One depth-first walk over the reference graph, with an explicit stack: a token waits on the token its reference names,
/// and a pointer into a value then walks the rest of the pointer inside that token's value, waiting again on each
/// reference it meets there. A token met again while it is on the stack closes a cycle; every finished token is final.
/// Each token is resolved once, so the work is linear in the tokens and the references written, and no recursion depends
/// on the input. Aliases and pointers resolve over the layers' merged tree (Resolver Module §6.2, §6.3); the layer merge
/// and <c>$extends</c> change only what a path names.
/// </remarks>
internal static class TokenResolver
{
    // A token is resolved in two stages: located, its value's place known (all a pointer into the value needs), and
    // finished, its errors known: its whole-value target's, and any loop among the {"$ref"} references written in its own
    // value. A reference written in a value has one stage.
    private const int NotVisited = 0;
    private const int Locating = 1;
    private const int Located = 2;
    private const int Finishing = 3;
    private const int Finished = 4;

    private const string RefMember = "$ref";

    // A cycle's message names this many of its tokens, then how many more: every token of the cycle reports the shared
    // message at its own path, so naming all of them adds nothing and grows with the cycle.
    private const int CycleNamesShown = 10;

    private static readonly JsonReaderOptions ValueReading = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = DocumentReader.MaxDepth + 1,
    };

    public static ResolvedTokens Resolve(TokenDocument document) => document.Resolve();

    internal static ResolvedTokens Resolve(byte[] source, ObjectNode? root, bool strict) =>
        Resolve([new ResolveLayer(source, root, strict)]);

    // The layers merge first, so $extends and every reference resolve over the merged tree (Resolver Module §6.3).
    internal static ResolvedTokens Resolve(IReadOnlyList<ResolveLayer> layers)
    {
        var tokens = new List<ResolvedToken>();
        var errors = new LayerErrors(layers);
        EffectiveGroup? top = null;
        if (WrittenGroup.Merge(layers) is { } root)
        {
            var merge = ExtendsMerge.Prepare(root, errors, out top);
            Collect(top, merge, tokens);
            merge.ReportMissingTargets(top);
            long length = 0;
            foreach (var layer in layers)
            {
                length += layer.Source.Length;
            }

            var walker = new Walker(new ResolvedTokens(top, tokens, []), errors, merge, length);
            foreach (var token in tokens)
            {
                if (token.Visit != Finished)
                {
                    walker.Walk(token);
                }
            }
        }

        return new ResolvedTokens(top, tokens, errors.ToErrors());
    }

    // What a path names in the merged view, found name by name from the root; names never hold a period (spec 5.1.1).
    // Paths are never built to look one up, so a long group name is not copied once per token under it.
    internal static EffectiveEntry? Navigate(EffectiveGroup? root, TokenPath path)
    {
        EffectiveEntry? entry = null;
        var group = root;
        foreach (var segment in path.Segments)
        {
            entry = group?.Find(segment);
            if (entry is null)
            {
                return null;
            }

            group = entry.Group;
        }

        return entry;
    }

    // Every token of the merged view, in listing order: a group's own members in document order, then what it inherits
    // (matrix A24), each group entered where it appears. Each group is materialized as it is entered.
    private static void Collect(EffectiveGroup root, ExtendsMerge merge, List<ResolvedToken> tokens)
    {
        merge.Materialize(root);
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
            if (entry.Group is { } child)
            {
                merge.Materialize(child);
                open.Add((child, 0));
            }
            else
            {
                var token = new ResolvedToken(entry.TokenNode!, entry.TokenLayer, group, entry.Name);
                entry.Token = token;
                tokens.Add(token);
            }
        }
    }

    // A {"$ref": "..."} object whose one member is a string $ref (matrix A07 (2)): its pointer text and where the string
    // starts. Any other object is ordinary content.
    private static bool TryReadRefObject(ReadOnlySpan<byte> utf8, int offset, out string pointer, out TextSpan pointerSpan)
    {
        pointer = string.Empty;
        pointerSpan = default;
        var reader = new Utf8JsonReader(utf8, ValueReading);
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject
                || !reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals(RefMember)
                || !reader.Read() || reader.TokenType != JsonTokenType.String)
            {
                return false;
            }

            pointerSpan = new TextSpan(offset + (int)reader.TokenStartIndex, reader.ValueSpan.Length + 2);
            pointer = reader.GetString()!;
            return reader.Read() && reader.TokenType == JsonTokenType.EndObject;
        }
        catch (InvalidOperationException)
        {
            // An escaped unpaired surrogate: the loader reported it; such text names nothing.
            return false;
        }
    }

    private static void Locate(ref Utf8JsonReader reader, int offset, out TextSpan span, out RawValueKind kind)
    {
        var start = offset + (int)reader.TokenStartIndex;
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                kind = reader.TokenType == JsonTokenType.StartObject ? RawValueKind.Object : RawValueKind.Array;
                var copy = reader;
                copy.Skip();
                span = TextSpan.FromBounds(start, offset + (int)copy.TokenStartIndex + 1);
                return;
            case JsonTokenType.String:
                kind = RawValueKind.String;
                span = new TextSpan(start, reader.ValueSpan.Length + 2);
                return;
            default:
                kind = reader.TokenType switch
                {
                    JsonTokenType.Number => RawValueKind.Number,
                    JsonTokenType.True => RawValueKind.True,
                    JsonTokenType.False => RawValueKind.False,
                    _ => RawValueKind.Null,
                };
                span = new TextSpan(start, reader.ValueSpan.Length);
                return;
        }
    }

    // RFC 6901: "0", or digits with no leading zero; "-" names nothing to read.
    private static bool TryParseIndex(string segment, out int index)
    {
        index = 0;
        if (segment.Length == 0 || segment.Length > 9 || (segment[0] == '0' && segment.Length > 1))
        {
            return false;
        }

        foreach (var c in segment)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }

            index = (index * 10) + (c - '0');
        }

        return true;
    }

    // The parsers have already read the string; only an escaped unpaired surrogate fails here, and it is no alias.
    private static bool TryReadString(ReadOnlySpan<byte> utf8, out string text)
    {
        var reader = new Utf8JsonReader(utf8);
        try
        {
            reader.Read();
            text = reader.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static bool Nothing(out IReadOnlyList<ValueReference> found)
    {
        found = [];
        return true;
    }

    /// <summary>The members (the last of each name, D-07) or elements of one object or array, read once.</summary>
    private sealed class ContainerIndex
    {
        public Dictionary<string, (TextSpan Span, RawValueKind Kind)>? Members { get; set; }

        public List<(TextSpan Span, RawValueKind Kind)>? Elements { get; set; }
    }

    private sealed class Walker
    {
        private const string MissingLocation = "This $ref points at a location that does not exist (spec 7.4.5).";
        private const string NotToken = "This $ref points at a group, a property or other data, not a token or a place in a token's value (spec 7.1.2).";
        private const string External = "This $ref names another file or a URL; only same-document pointers (#/...) are read, and nothing is ever opened (spec 7.4.1).";
        private const string BadPointer = "This $ref is not a valid JSON Pointer: it must start with #/, and ~ may only be followed by 0 or 1 (RFC 6901; spec 7.1.2).";
        private const string BadAlias = "This value is written in braces but is not a valid alias: a dot path of token names, with no empty name, no brace inside, and no name starting with $ except a final $root (spec 7.4.5).";
        private const string NoType = "No type can be determined for this token: it has no $type, its value names no token whose type it takes, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.";
        private const string NumberType = "number";
        private const string NullValue = "A $value of null fits no token type; spec 8 and 9 define none that allows it.";
        private const string NotANumber = "This token is a number token, but its value is not a JSON number (spec 8.7).";
        private const string OutOfRange = "This number has no finite double value; its text is kept as written (spec 8.7).";
        private const string SubstitutionLimit = "The values this value's {\"$ref\"} objects stand for are larger than the file allows to be substituted (a limit against one large value copied into many tokens), so the token has no value.";
        private const string UnknownTypeMessage = "This token's type is not one the DTCG format defines (spec 8), so other tools may reject the file; the token is kept as raw JSON.";

        // Findings at inherited tokens build those tokens' paths, so the characters they build are limited: a fixed allowance
        // plus this many per byte of the file (the long-name rule, T13.2.4).
        private const long PathCharactersAllowance = 1_048_576;
        private const long PathCharactersPerByte = 64;

        private static readonly List<ValueSite> NoSites = [];
        private static readonly byte[] EmptyObject = [(byte)'{', (byte)'}'];
        private static readonly byte[] EmptyArray = [(byte)'[', (byte)']'];

        private readonly ResolvedTokens resolved;
        private readonly LayerErrors errors;
        private readonly ExtendsMerge merge;
        private readonly List<Resolvable> stack = [];
        private long pathCharacters;

        // The bytes substituting {"$ref"} objects inside typed values may copy in one resolve, limited like path text.
        private long substitutionBytes;

        // Value sites by layer and where they start (Key), so each is resolved once ({"$ref"} objects; null where an object
        // is no site), and containers likewise, so each is read once however many pointers step into it.
        private readonly Dictionary<long, ValueSite?> refSites = [];
        private readonly Dictionary<long, ValueSite> aliasSites = [];
        private readonly Dictionary<long, ContainerIndex> containers = [];
        private readonly Dictionary<ObjectNode, List<ValueSite>> ownSites = [];

        // The {"$ref"} sites inside each place, and each typed place's sites with those of the arrays they stand for, by
        // layer and where the place starts (SitesIn, ExpandSites), shared by every token whose value is that place.
        private readonly Dictionary<long, List<ValueSite>> placeSites = [];
        private readonly Dictionary<long, List<ValueSite>> expandedSites = [];
        private readonly HashSet<long> settledPlaces = [];

        // The typed parse of each place, by layer and where it starts, and kind (CheckTyped).
        private readonly Dictionary<(long Place, TokenValueKind Kind), TypedOutcome> typedOutcomes = [];

        // Messages that quote text from a file, by layer, where that text starts and the kind: inherited copies of a token
        // share its defining text, so they share the message (the long-name rule, T13.2.4).
        private readonly Dictionary<long, string> messages = [];
        private readonly Dictionary<ObjectNode, string> groupTypeMessages = [];

        public Walker(ResolvedTokens resolved, LayerErrors errors, ExtendsMerge merge, long sourceLength)
        {
            this.resolved = resolved;
            this.errors = errors;
            this.merge = merge;
            pathCharacters = PathCharactersAllowance + (PathCharactersPerByte * sourceLength);
            substitutionBytes = pathCharacters;
        }

        // Whether the token's path may be built for a finding or a message: always for a written token; for an inherited
        // copy, while the path text findings build stays within the limit. Past it, the limit is reported once.
        private bool MayName(ResolvedToken token)
        {
            if (token.PathCharged || !token.IsInherited)
            {
                return true;
            }

            pathCharacters -= token.InheritedPathLength;
            if (pathCharacters < 0)
            {
                merge.ReportPathLimit();
                return false;
            }

            token.PathCharged = true;
            return true;
        }

        private static long Key(int layer, int start) => ((long)layer << 32) | (uint)start;

        private void Report(TokenErrorKind kind, int at, ResolvedToken token, string message) =>
            Report(kind, token.Layer, at, token, message);

        // A finding at the token's path, positioned in the text of the layer that holds what it quotes.
        private void Report(TokenErrorKind kind, int layer, int at, ResolvedToken token, string message)
        {
            if (MayName(token))
            {
                errors.Add(layer, kind, at, token.Path, message);
            }
        }

        private string Name(ResolvedToken token) => MayName(token) ? token.Path : "an inherited copy of '" + token.Node.Path + "'";

        public void Walk(ResolvedToken start)
        {
            Push(start, finish: true);
            while (stack.Count > 0)
            {
                var top = stack[stack.Count - 1];
                Resolvable? need;
                if (top.Visit == Finishing)
                {
                    need = AdvanceFinishing((ResolvedToken)top);
                    if (need is null)
                    {
                        stack.RemoveAt(stack.Count - 1);
                        Finish((ResolvedToken)top);
                        continue;
                    }
                }
                else
                {
                    need = Advance(top);
                    if (need is null)
                    {
                        LocatingDone(top);
                        continue;
                    }
                }

                if (need.Visit is Locating or Finishing)
                {
                    FinishCycle(need.WalkIndex);
                }
                else
                {
                    Push(need, top.NeedFinished);
                }
            }
        }

        // A site is done once located. A token broken while locating has nothing left to wait for; a located one is finished
        // now when its walk asked for that, else later.
        private void LocatingDone(Resolvable node)
        {
            if (node is not ResolvedToken token)
            {
                stack.RemoveAt(stack.Count - 1);
                node.Visit = Finished;
                return;
            }

            if (token.Location is null)
            {
                stack.RemoveAt(stack.Count - 1);
                Finish(token);
            }
            else if (token.WantsFinish)
            {
                token.Visit = Finishing;
                token.OwnSites = OwnSites(token);
            }
            else
            {
                stack.RemoveAt(stack.Count - 1);
                token.Visit = Located;
            }
        }

        private void Push(Resolvable node, bool finish)
        {
            node.WalkIndex = stack.Count;
            stack.Add(node);
            if (node is ResolvedToken { Visit: Located } located)
            {
                located.Visit = Finishing;
                located.OwnSites = OwnSites(located);
                return;
            }

            node.Visit = Locating;
            if (node is ResolvedToken token)
            {
                token.WantsFinish = finish;
                Begin(token);
            }
            else
            {
                Begin((ValueSite)node);
            }
        }

        // The finishing stage: the whole-value target's errors (a target located may still be broken), then each {"$ref"}
        // written in the token's own value, resolved so a loop among them is found from the value itself, whether or not any
        // other token walks into it.
        private Resolvable? AdvanceFinishing(ResolvedToken token)
        {
            if (!token.TargetChecked && token.IsWholeReference && token.Target is { } target && !token.IsBroken)
            {
                if (target.Visit != Finished)
                {
                    token.Need = target;
                    token.NeedFinished = true;
                    return target;
                }

                token.TargetChecked = true;
                token.Need = null;
                token.NeedFinished = false;
                if (target.IsBroken)
                {
                    Depend(token, target.BrokenBy!);
                }
            }

            var sites = token.OwnSites!;
            while (token.OwnSiteIndex < sites.Count)
            {
                var site = sites[token.OwnSiteIndex];
                if (site.Visit != Finished)
                {
                    token.Need = site;
                    token.NeedFinished = false;
                    return site;
                }

                token.OwnSiteIndex++;
            }

            // A place whose sites another token has already waited on is settled: every site in it is finished for good.
            var place = token.Location is { } here ? Key(here.Holder.Layer, here.Span.Start) : -1;
            if (!token.SitesExpanded && settledPlaces.Contains(place))
            {
                token.SitesExpanded = true;
                token.LocationSites = NoSites;
            }

            while (true)
            {
                var located = token.LocationSites ??= LocationSites(token);
                while (token.LocationSiteIndex < located.Count)
                {
                    var site = located[token.LocationSiteIndex];
                    if (site.Visit != Finished)
                    {
                        token.Need = site;
                        token.NeedFinished = false;
                        return site;
                    }

                    token.LocationSiteIndex++;
                }

                if (token.SitesExpanded)
                {
                    if (expandedSites.ContainsKey(place))
                    {
                        settledPlaces.Add(place);
                    }

                    break;
                }

                token.SitesExpanded = true;
                ExpandSites(token);
            }

            token.Need = null;
            return null;
        }

        // A typed value's sites that stand for an array are substituted with that array, whose own sites must then be
        // resolved too (one level; TrySubstitute). The list is built once per place and shared, read-only, by every token
        // whose value is that place, each array expanded once however many sites stand for it (QA B1b).
        private void ExpandSites(ResolvedToken token)
        {
            if (token.IsBroken || !IsTyped(token))
            {
                return;
            }

            var location = token.Location!;
            var key = Key(location.Holder.Layer, location.Span.Start);
            if (!expandedSites.TryGetValue(key, out var all))
            {
                List<ValueSite>? more = null;
                var expanded = new HashSet<long>();
                if (location.Holder == token)
                {
                    foreach (var site in token.OwnSites!)
                    {
                        Expand(site, expanded, ref more);
                    }
                }

                foreach (var site in token.LocationSites!)
                {
                    Expand(site, expanded, ref more);
                }

                all = token.LocationSites!;
                if (more is not null)
                {
                    all = new List<ValueSite>(token.LocationSites!.Count + more.Count);
                    all.AddRange(token.LocationSites!);
                    all.AddRange(more);
                }

                expandedSites[key] = all;
            }

            token.LocationSites = all;
        }

        private void Expand(ValueSite site, HashSet<long> expanded, ref List<ValueSite>? more)
        {
            if (site.IsAlias || site.Failure is not null || site.Location is not { Kind: RawValueKind.Array } array
                || !expanded.Add(Key(array.Holder.Layer, array.Span.Start)))
            {
                return;
            }

            (more ??= []).AddRange(SitesIn(array.Holder, array.Span));
        }

        // The {"$ref"} sites written inside one place of a holder's value, found by binary search in the holder's sites
        // (in source order) and listed once per place (QA B1b).
        private List<ValueSite> SitesIn(ResolvedToken holder, TextSpan span)
        {
            var key = Key(holder.Layer, span.Start);
            if (placeSites.TryGetValue(key, out var known))
            {
                return known;
            }

            var all = RefSitesIn(holder);
            int low = 0, high = all.Count;
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                if (all[middle].ReferenceAt < span.Start)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            var end = low;
            while (end < all.Count && all[end].ReferenceAt < span.End)
            {
                end++;
            }

            known = end == low ? NoSites : all.GetRange(low, end - low);
            placeSites[key] = known;
            return known;
        }

        // Whether the token's value is parsed into a typed value: its type, the token's own or its nearest group's when its
        // value is not a whole-value reference, is one Phase 10 resolves.
        private static bool IsTyped(ResolvedToken token) =>
            !token.IsWholeReference
            && TypedValues.KindOf(token.Node.TypeMember is { } own ? own.Text : token.NearestGroupType()?.Member.Text) is not null;

        // The {"$ref"} objects written inside a token's value, in source order, read once per defining token. The value's own
        // root, when it is a {"$ref"} object, is the token's whole-value reference, not a site inside it.
        private List<ValueSite> OwnSites(ResolvedToken token)
        {
            var sites = RefSitesIn(token);
            var aliases = CurlySites(token);
            if (aliases.Count == 0)
            {
                return sites;
            }

            // An alias a composite holds is part of the value's references too (matrix A18), so a loop through one makes its
            // holder circular. Merged in source order, so the first looping reference is the first in the value.
            var all = new List<ValueSite>(sites);
            foreach (var reference in aliases.Values)
            {
                all.Add(AliasSite(reference, token));
            }

            all.Sort((a, b) => a.ReferenceAt.CompareTo(b.ReferenceAt));
            return all;
        }

        // A typed token whose value is a place inside another token's value needs the {"$ref"} sites written in that place
        // resolved, to substitute them (spec 7.3); its own value's sites are its own sites. The type is the token's own or
        // its nearest group's, as for any value that is not a whole-value reference.
        private List<ValueSite> LocationSites(ResolvedToken token)
        {
            var location = token.Location;
            if (token.IsBroken || location is null || location.Holder == token
                || location.Kind is not (RawValueKind.Object or RawValueKind.Array) || !IsTyped(token))
            {
                return NoSites;
            }

            return SitesIn(location.Holder, location.Span);
        }

        private List<ValueSite> RefSitesIn(ResolvedToken token)
        {
            var node = token.Node;
            if (ownSites.TryGetValue(node, out var known))
            {
                return known;
            }

            var sites = new List<ValueSite>();
            ownSites[node] = sites;
            if (node.ValueMember is not { ValueKind: RawValueKind.Object or RawValueKind.Array } value)
            {
                return sites;
            }

            var reader = new Utf8JsonReader(node.Bytes(value.ValueSpan), ValueReading);
            try
            {
                var top = true;
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.StartObject && !top)
                    {
                        var start = value.ValueSpan.Start + (int)reader.TokenStartIndex;
                        var probe = reader;
                        if (probe.Read() && probe.TokenType == JsonTokenType.PropertyName && probe.ValueTextEquals(RefMember)
                            && probe.Read() && probe.TokenType == JsonTokenType.String)
                        {
                            var at = value.ValueSpan.Start + (int)probe.TokenStartIndex;
                            var pointer = probe.GetString()!;
                            if (probe.Read() && probe.TokenType == JsonTokenType.EndObject)
                            {
                                var key = Key(token.Layer, start);
                                if (!refSites.TryGetValue(key, out var site) || site is null)
                                {
                                    site = new ValueSite(pointer, isAlias: false, default, at, node, token.Layer);
                                    refSites[key] = site;
                                }

                                sites.Add(site);
                            }
                        }
                    }

                    top = false;
                }
            }
            catch (InvalidOperationException)
            {
                // An escaped unpaired surrogate, reported at load; the sites before it are kept.
            }

            return sites;
        }

        // Reads the token's own whole-value reference, if any, and reports one that names nothing.
        private void Begin(ResolvedToken token)
        {
            var node = token.Node;
            if (node.Kind == NodeKind.Reference)
            {
                var member = node.RefMember!;
                token.ReferenceAt = member.ValueSpan.Start;
                if (member.Text is { } pointer)
                {
                    Refer(token, pointer, member.ValueSpan.Start);
                }
                else
                {
                    // An escaped unpaired surrogate, reported at load.
                    Break(token, token);
                }

                return;
            }

            if (node.RefMember is not null || HoldsChildren(node))
            {
                // $ref beside $value (RefAndValue, matrix A07 (4)), or a token holding child tokens or groups
                // (ValueAndChildren, InvalidRootToken; spec 6.1, matrix A21): reported at load, and the token has no value.
                Break(token, token);
                return;
            }

            var value = node.ValueMember!;
            token.ReferenceAt = value.ValueSpan.Start;
            if (value is { ValueKind: RawValueKind.String, Text: { } text })
            {
                Alias(token, text, value.ValueSpan.Start);
            }
            else if (value.ValueKind == RawValueKind.Object && TryReadRefObject(node.Bytes(value.ValueSpan), value.ValueSpan.Start, out var pointer, out var at))
            {
                token.ReferenceAt = at.Start;
                Refer(token, pointer, at.Start);
            }
        }

        // A site resolves like a whole-value reference, but its failures are kept for the tokens whose walks meet it.
        private void Begin(ValueSite site)
        {
            if (site.IsAlias)
            {
                if (resolved.TryGet(site.AliasTarget, out var target))
                {
                    site.Need = target;
                }
                else
                {
                    site.Failure = SiteFailure.Own(TokenErrorKind.MissingAliasTarget, site.Layer, site.ReferenceAt,
                        Cached(site.Layer, site.ReferenceAt, TokenErrorKind.MissingAliasTarget, () => $"This $ref leads to an alias naming '{site.AliasTarget.Text}', which is not a token in the document (spec 7.4.5)."));
                }

                return;
            }

            var (named, segments, kind, message) = Point(site.Text);
            if (named is null)
            {
                site.Failure = SiteFailure.Own(kind, site.Layer, site.ReferenceAt, message);
                return;
            }

            site.Need = named;
            site.Segments = segments;
        }

        private static bool HoldsChildren(ObjectNode node)
        {
            foreach (var member in node.Members)
            {
                if (member.SupersededBy is null && member.Node is not null
                    && member.Role is MemberRole.ChildGroup or MemberRole.ChildToken or MemberRole.ChildRefObject)
                {
                    return true;
                }
            }

            return false;
        }

        // A curly-brace alias: the token now needs its target. A malformed one, or one naming no token, is reported here.
        private void Alias(ResolvedToken token, string text, int at)
        {
            var kind = AliasSyntax.Parse(text, out var path, out _);
            if (kind == CurlyReferenceKind.NotAReference)
            {
                return;
            }

            if (kind == CurlyReferenceKind.Reference && resolved.TryGet(path, out var target))
            {
                token.Target = target;
                token.IsWholeReference = true;
                token.Need = target;
                return;
            }

            if (kind == CurlyReferenceKind.Invalid)
            {
                token.HasMalformedReference = true;
                BrokenReference(token, TokenErrorKind.InvalidAliasSyntax, token.Layer, at, BadAlias);
            }
            else if (resolved.FindGroup(path) is { } group)
            {
                BrokenReference(token, TokenErrorKind.AliasToGroup, token.Layer, at, Cached(token.Layer, at, TokenErrorKind.AliasToGroup, () =>
                {
                    var root = group.Find("$root")?.Token is not null ? $" To alias its root token, write {{{path.Text}.$root}} (spec 6.2)." : string.Empty;
                    return $"This alias names the group '{path.Text}'; an alias can only name a token (spec 7.1.1).{root}";
                }));
            }
            else
            {
                BrokenReference(token, TokenErrorKind.MissingAliasTarget, token.Layer, at, Cached(token.Layer, at, TokenErrorKind.MissingAliasTarget,
                    () => $"This alias names '{path.Text}', which is not a token in the document (spec 7.4.5)."));
            }
        }

        // A $ref pointer: the token now needs the token it names, then walks the rest of the pointer in that token's value.
        private void Refer(ResolvedToken token, string pointer, int at)
        {
            var (named, segments, kind, message) = Point(pointer);
            if (named is null)
            {
                token.HasMalformedReference = kind == TokenErrorKind.InvalidPointer;
                BrokenReference(token, kind, token.Layer, at, message);
                return;
            }

            token.Target = named;
            token.IsWholeReference = segments.Count == 0;
            token.Need = named;
            token.Segments = segments;
        }

        // What a pointer names: the token it starts from and the segments after it, or why it names nothing.
        private (ResolvedToken? Token, IReadOnlyList<string> Segments, TokenErrorKind Kind, string Message) Point(string pointer)
        {
            if (!JsonPointer.TryParse(pointer, out var segments, out var syntax))
            {
                return syntax == PathSyntaxError.ExternalReference
                    ? (null, [], TokenErrorKind.ExternalReference, External)
                    : (null, [], TokenErrorKind.InvalidPointer, BadPointer);
            }

            var target = JsonPointer.ToTarget(segments);
            var (named, problem) = Find(target);
            return named is null
                ? (null, [], problem, problem == TokenErrorKind.MissingPointerTarget ? MissingLocation : NotToken)
                : (named, target.Tail, default, string.Empty);
        }

        // What a pointer names in the merged view, by object model section 3: a token (its value, read whole or walked by the
        // tail), or why not.
        private (ResolvedToken? Token, TokenErrorKind Problem) Find(JsonPointerTarget target)
        {
            switch (target.Kind)
            {
                case JsonPointerTargetKind.Node:
                    return Walk(target.Path, valueOf: false);
                case JsonPointerTargetKind.Value:
                    return Walk(target.Path, valueOf: true);
                case JsonPointerTargetKind.Metadata:
                    return (null, TokenErrorKind.PointerTargetNotToken);
                default:
                    return (null, !string.IsNullOrEmpty(target.Prefix.Text) && Reaches(target.Prefix)
                        ? TokenErrorKind.PointerTargetNotToken
                        : TokenErrorKind.MissingPointerTarget);
            }
        }

        // Walks a path name by name. A token met before the end means the pointer goes into data inside it; a written member
        // that is not a token or group is other data; a missing name is a missing location. A group at the end is not a
        // token, and has no $value to point into.
        private (ResolvedToken? Token, TokenErrorKind Problem) Walk(TokenPath path, bool valueOf)
        {
            var group = resolved.Root;
            ResolvedToken? token = null;
            foreach (var segment in path.Segments)
            {
                if (token is not null || group is null)
                {
                    return (null, TokenErrorKind.PointerTargetNotToken);
                }

                if (group.Find(segment) is not { } entry)
                {
                    var data = group.Local?.HasData(segment.ToString()) == true;
                    return (null, data && !valueOf ? TokenErrorKind.PointerTargetNotToken : TokenErrorKind.MissingPointerTarget);
                }

                token = entry.Token;
                group = entry.Group;
            }

            return token is not null
                ? (token, default)
                : (null, valueOf ? TokenErrorKind.MissingPointerTarget : TokenErrorKind.PointerTargetNotToken);
        }

        // Whether a path, walked name by name, reaches a token (before or at its end).
        private bool Reaches(TokenPath path)
        {
            var group = resolved.Root;
            foreach (var segment in path.Segments)
            {
                if (group?.Find(segment) is not { } entry)
                {
                    return false;
                }

                if (entry.Token is not null)
                {
                    return true;
                }

                group = entry.Group;
            }

            return false;
        }

        // Moves a token's or site's resolution on as far as it can go: returns what it waits on, or null when it is done.
        // A node walks its own pointer segments once, by index, so a long pointer costs its length.
        private Resolvable? Advance(Resolvable node)
        {
            while (true)
            {
                if (Stopped(node))
                {
                    return null;
                }

                if (node.Need is { } need)
                {
                    // Locating waits only for a target's place: a site and a pointer walk never wait for a token's errors.
                    if (!Satisfied(need))
                    {
                        return need;
                    }

                    if (Failed(need))
                    {
                        Propagate(node, need);
                        return null;
                    }

                    node.Location = need.Location;
                    node.Need = null;
                }

                if (node.Location is null)
                {
                    if (node is ResolvedToken token)
                    {
                        var value = token.Node.ValueMember!;
                        token.Location = new ValueLocation(token, value.ValueSpan, value.ValueKind);
                    }

                    return null;
                }

                if (node.Segments is not { } segments || node.Next >= segments.Count)
                {
                    return null;
                }

                var at = node.Location;
                if (!TryStep(at, segments[node.Next++], out var span, out var kind))
                {
                    Fail(node, TokenErrorKind.MissingPointerTarget, node.ReferenceAt, MissingLocation);
                    return null;
                }

                var landing = new ValueLocation(at.Holder, span, kind);
                if (SiteAt(landing) is { } site)
                {
                    node.Need = site;
                    node.Location = null;
                }
                else
                {
                    node.Location = landing;
                }
            }
        }

        private static bool Stopped(Resolvable node) => node switch
        {
            ResolvedToken token => token.HasBrokenReference || (token.IsBroken && token.BrokenBy == token),
            ValueSite site => site.Failure is not null,
            _ => false,
        };

        private static bool Satisfied(Resolvable need) => need is ResolvedToken ? need.Visit >= Located : need.Visit == Finished;

        // A located need failed when it has no value's place: a token broken while locating, or a site that resolves to nothing.
        private static bool Failed(Resolvable need) => need switch
        {
            ResolvedToken token => token.Location is null,
            ValueSite site => site.Failure is not null,
            _ => false,
        };

        // A node whose walk needs a broken token or a failed site: a token reports it at its own path, a site keeps it.
        private void Propagate(Resolvable node, Resolvable need)
        {
            var failure = need is ResolvedToken broken ? SiteFailure.DependsOn(broken.BrokenBy!) : ((ValueSite)need).Failure!;
            node.Need = null;
            if (node is ValueSite site)
            {
                site.Failure = failure;
            }
            else if (failure.Cause is { } cause)
            {
                Depend((ResolvedToken)node, cause);
            }
            else
            {
                BrokenReference((ResolvedToken)node, failure.Kind, failure.Layer, failure.At, failure.Message);
            }
        }

        private void Fail(Resolvable node, TokenErrorKind kind, int at, string message)
        {
            if (node is ValueSite site)
            {
                site.Failure = SiteFailure.Own(kind, site.Layer, at, message);
            }
            else
            {
                var token = (ResolvedToken)node;
                BrokenReference(token, kind, token.Layer, at, message);
            }
        }

        // RFC 6901: one step into an object member (the last of its name, D-07) or an array index. Each container is read
        // once, on the first step into it.
        private bool TryStep(ValueLocation at, string segment, out TextSpan span, out RawValueKind kind)
        {
            span = default;
            kind = default;
            if (at.Kind is not (RawValueKind.Object or RawValueKind.Array))
            {
                return false;
            }

            var key = Key(at.Holder.Layer, at.Span.Start);
            if (!containers.TryGetValue(key, out var index))
            {
                index = Read(at.Holder.Node.Bytes(at.Span), at.Span.Start, at.Kind);
                containers[key] = index;
            }

            if (index.Members is { } members)
            {
                if (members.TryGetValue(segment, out var member))
                {
                    (span, kind) = member;
                    return true;
                }

                return false;
            }

            if (TryParseIndex(segment, out var i) && i < index.Elements!.Count)
            {
                (span, kind) = index.Elements[i];
                return true;
            }

            return false;
        }

        private static ContainerIndex Read(ReadOnlySpan<byte> utf8, int offset, RawValueKind kind)
        {
            var index = new ContainerIndex();
            var reader = new Utf8JsonReader(utf8, ValueReading);
            reader.Read();
            if (kind == RawValueKind.Object)
            {
                var members = index.Members = new Dictionary<string, (TextSpan, RawValueKind)>(StringComparer.Ordinal);
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    string? name;
                    try
                    {
                        name = reader.GetString();
                    }
                    catch (InvalidOperationException)
                    {
                        // An escaped unpaired surrogate names nothing a pointer can spell.
                        name = null;
                    }

                    reader.Read();
                    if (name is not null)
                    {
                        Locate(ref reader, offset, out var span, out var memberKind);
                        members[name] = (span, memberKind);
                    }

                    reader.Skip();
                }

                return index;
            }

            var elements = index.Elements = [];
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                Locate(ref reader, offset, out var span, out var elementKind);
                elements.Add((span, elementKind));
                reader.Skip();
            }

            return index;
        }

        // Spec 7.3: a pointer walk follows a reference it lands on: a {"$ref"} object anywhere (matrix A07 (2)), or an alias
        // where the holder's composite type lets one stand (matrix A18, as its parser lists them). Each is one site, met
        // from anywhere.
        private ValueSite? SiteAt(ValueLocation landing)
        {
            var start = landing.Span.Start;
            var holder = landing.Holder;
            if (landing.Kind == RawValueKind.Object)
            {
                var key = Key(holder.Layer, start);
                if (!refSites.TryGetValue(key, out var site))
                {
                    site = TryReadRefObject(holder.Node.Bytes(landing.Span), start, out var pointer, out var at)
                        ? new ValueSite(pointer, isAlias: false, default, at.Start, holder.Node, holder.Layer)
                        : null;
                    refSites[key] = site;
                }

                return site;
            }

            return landing.Kind == RawValueKind.String && CurlySites(holder).TryGetValue(start, out var reference)
                ? AliasSite(reference, holder)
                : null;
        }

        private ValueSite AliasSite(ReferenceSite reference, ResolvedToken holder)
        {
            var start = reference.Span.Start;
            var key = Key(holder.Layer, start);
            if (!aliasSites.TryGetValue(key, out var site))
            {
                site = new ValueSite("{" + reference.Target.Text + "}", isAlias: true, reference.Target, start, holder.Node, holder.Layer);
                aliasSites[key] = site;
            }

            return site;
        }

        // The aliases a holder's composite value lets stand for a sub-value (matrix A18), by where they start. The holder's
        // value is a literal (a walk only steps into one), so its type is its own $type, else its nearest group's, known
        // before the holder itself is resolved; so a walk finds them in any document order.
        private static Dictionary<int, ReferenceSite> CurlySites(ResolvedToken holder)
        {
            if (holder.CurlySites is { } built)
            {
                return built;
            }

            built = [];
            var type = holder.Node.TypeMember is { } own ? own.Text : holder.NearestGroupType()?.Member.Text;
            foreach (var reference in CompositeReferences(holder.Node, type))
            {
                if (reference.Syntax == ValueReferenceSyntax.Curly)
                {
                    built[reference.Span.Start] = reference;
                }
            }

            holder.CurlySites = built;
            return built;
        }

        // Spec 7.2.3: every token in the cycle is reported, each message naming the cycle (its first ten nodes, then how
        // many more). One message is shared, so a cycle of n nodes costs memory linear in n. Every reference written in a
        // value that is part of the cycle makes the token whose value holds it circular too, when that token finishes
        // (matrix A26); a cycle of such references alone is named, for the tokens that walk into it, by the first of them in
        // the document.
        private void FinishCycle(int cycleStart)
        {
            var length = stack.Count - cycleStart;
            var cycle = new StringBuilder("The reference chain ");
            for (var i = cycleStart; i < stack.Count && i - cycleStart < CycleNamesShown; i++)
            {
                cycle.Append(Describe(stack[i])).Append(" -> ");
            }

            if (length > CycleNamesShown)
            {
                cycle.Append("... (").Append((length - CycleNamesShown).ToString(CultureInfo.InvariantCulture)).Append(" more) -> ");
            }

            var message = cycle.Append(Describe(stack[cycleStart])).Append(" is circular, so none of its tokens has a value (spec 7.2.3).").ToString();

            ResolvedToken? entry = null;
            for (var i = cycleStart; i < stack.Count && entry is null; i++)
            {
                entry = stack[i] as ResolvedToken;
            }

            entry ??= LoopHolder(cycleStart);

            var tokens = new List<ResolvedToken>();
            for (var i = cycleStart; i < stack.Count; i++)
            {
                var node = stack[i];
                node.Visit = Finished;
                node.Need = null;
                if (node is ValueSite site)
                {
                    site.InLoop = true;
                    site.LoopMessage = message;
                    site.Failure = SiteFailure.DependsOn(entry);
                    continue;
                }

                var token = (ResolvedToken)node;
                tokens.Add(token);
                SetOwnType(token);
                token.IsBroken = true;
                token.IsInCycle = true;
                token.BrokenBy = entry;
                token.ValueToken = null;
                Report(TokenErrorKind.CircularAlias, token.ReferenceAt, token, message);
                RecordReferences(token);
            }

            // An untyped token takes the resolved type of the token its whole value names (spec 5.2.2), so types flow
            // backwards round the cycle from its typed tokens; two rounds reach every token.
            for (var step = 0; step < 2 * tokens.Count; step++)
            {
                var token = tokens[tokens.Count - 1 - (step % tokens.Count)];
                if (token.IsWholeReference && token.Node.TypeMember is null && token.Type is null && token.Target is { Type: { } type } next)
                {
                    token.Type = type;
                    token.TypeMember = next.TypeMember;
                    token.TypeSource = TypeSource.Reference;
                }
            }

            stack.RemoveRange(cycleStart, length);
        }

        private string Describe(Resolvable node) => node is ResolvedToken token ? Name(token) : node.Describe;

        // For a cycle of value sites alone, the token the tokens walking into it depend on: the written token, first by layer
        // and then in its document, whose value holds one of them. Chosen from the cycle itself, so it does not depend on which token met it;
        // that token is circular itself once it finishes.
        private ResolvedToken LoopHolder(int cycleStart)
        {
            var first = (ValueSite)stack[cycleStart];
            for (var i = cycleStart + 1; i < stack.Count; i++)
            {
                var site = (ValueSite)stack[i];
                if (site.Layer < first.Layer || (site.Layer == first.Layer && site.Holder.Span.Start < first.Holder.Span.Start))
                {
                    first = site;
                }
            }

            TokenPath.TryParse(first.Holder.Path, out var path);
            resolved.TryGet(path, out var token);
            token.IsInCycle = true;
            return token;
        }

        // Types the token and sets its value, once everything it needs is finished.
        private void Finish(ResolvedToken token)
        {
            token.Visit = Finished;

            // Spec 6.7.4: a {"$ref"} written in the token's own value that is part of a cycle leaves it without a value.
            if (!token.IsBroken && token.OwnSites is { } sites)
            {
                foreach (var site in sites)
                {
                    if (site.InLoop)
                    {
                        Break(token, token);
                        token.IsInCycle = true;
                        Report(TokenErrorKind.CircularAlias, site.Layer, site.ReferenceAt, token, site.LoopMessage!);
                        break;
                    }
                }
            }

            if (token.Node.TypeMember is not null)
            {
                SetOwnType(token);
            }
            else if (token.IsWholeReference && token.Target is { } target)
            {
                token.Type = target.Type;
                token.TypeMember = target.TypeMember;
                token.TypeSource = target.Type is null ? TypeSource.None : TypeSource.Reference;
            }
            else
            {
                // A value that is no reference, a pointer into a value (it supplies no type, object model section 8), or a
                // malformed reference, which names no target: typed like a literal. One whose target is missing or not a
                // token has no type, and its own error says why.
                var report = !token.IsBroken;
                if (!token.HasBrokenReference || token.HasMalformedReference)
                {
                    SetGroupType(token, report);
                }
            }

            if (!token.IsBroken && token.TypeSource == TypeSource.Explicit && token.IsWholeReference
                && !string.Equals(token.Type, token.Target!.Type, StringComparison.Ordinal))
            {
                Break(token, token);

                // One message per target: many tokens may name one long-named target.
                var named = token.Target;
                named.MismatchMessage ??= $"This token's $type differs from the type of the token its reference names, '{Name(named)}' (spec 7.4.5).";
                Report(TokenErrorKind.TypeMismatch, token.ReferenceAt, token, named.MismatchMessage);
            }

            if (!token.IsBroken)
            {
                CheckValue(token);
            }

            if (!token.IsBroken)
            {
                var location = token.Location!;
                token.ValueToken = location.Holder;
                token.Value = location.Holder.Node.Raw(location.Span, location.Kind, token.Type);
            }
            else
            {
                token.ValueToken = null;
                token.Value = null;
            }

            token.Segments = null;
            token.LocationSites = null;
            RecordReferences(token);
        }

        // Spec 8, 8.7: a number token's value must be a JSON number, read with the internal parser (D-08; a lexeme with no
        // finite double is out of range, matrix A30); no type allows null (matrix A22). A type Phase 10 resolves is parsed in
        // full (CheckTyped); every other official type stays raw, with only the cheap shape checks (T02.7.3). A whole-value
        // reference has its target's value, already checked there.
        private void CheckValue(ResolvedToken token)
        {
            if (token.IsWholeReference && token.Target is { } target)
            {
                token.Kind = target.Kind;
                token.Number = target.Number;
                token.Typed = target.Typed;
                token.KeptRaw = target.KeptRaw;
                return;
            }

            var location = token.Location!;
            var at = location.Holder == token ? location.Span.Start : token.ReferenceAt;
            if (token.Type != NumberType)
            {
                if (location.Kind == RawValueKind.Null)
                {
                    Break(token, token);
                    Report(TokenErrorKind.TypeMismatch, at, token, NullValue);
                }
                else if (TypedValues.KindOf(token.Type) is { } kind)
                {
                    CheckTyped(token, location, at, kind);
                }
                else if (token.Type is { } type && ValueShape.Check(type, location.Holder.Node.Bytes(location.Span), location.Kind) is { } problem)
                {
                    // T02.7.3: a Violation, so the token keeps its raw value in both modes (Strict changes severity only).
                    if (MayName(token))
                    {
                        errors.AddViolation(token.Layer, TokenErrorKind.TypeMismatch, at, token.Path, problem);
                    }
                }

                return;
            }

            if (location.Kind != RawValueKind.Number)
            {
                Break(token, token);
                Report(TokenErrorKind.TypeMismatch, at, token, NotANumber);
                return;
            }

            if (!JsonNumber.TryParseDouble(location.Holder.Node.Bytes(location.Span), out var number))
            {
                Break(token, token);
                Report(TokenErrorKind.NumberOutOfRange, at, token, OutOfRange);
                return;
            }

            token.Kind = TokenValueKind.Number;
            token.Number = number;
        }

        // Phase 10: a type with a typed value is parsed in full, with each {"$ref"} written inside the value substituted (spec
        // 7.3). A shape problem is an error and the token has no value; a unit or color space a later spec may add, and any
        // JSON string for a color, dimension or duration (the pre-2025.10 form, until the LegacyValueForm reading), is a
        // Violation and the token keeps its raw value (project_decisions.md, Phase 10 typed values). Each place is parsed
        // once per kind and the outcome shared by every token whose value it is (QA B1): pointers into one value and the
        // inherited copies of one token would otherwise each parse it again.
        private void CheckTyped(ResolvedToken token, ValueLocation location, int at, TokenValueKind kind)
        {
            var type = token.Type!;
            var key = (Key(location.Holder.Layer, location.Span.Start), kind);
            if (!typedOutcomes.TryGetValue(key, out var outcome))
            {
                outcome = ParseTyped(location, kind, type);
                typedOutcomes[key] = outcome;
            }

            if (outcome.Failure is { } failure)
            {
                if (failure.Cause is { } cause)
                {
                    Depend(token, cause);
                }
                else
                {
                    Break(token, token);
                    Report(failure.Kind, failure.Layer, failure.At, token, failure.Message);
                }

                return;
            }

            if (outcome.OverLimit)
            {
                Break(token, token);
                Report(TokenErrorKind.TypeMismatch, at, token, SubstitutionLimit);
                return;
            }

            if (outcome.LegacyString)
            {
                token.KeptRaw = true;
                if (MayName(token))
                {
                    errors.AddViolation(token.Layer, TokenErrorKind.TypeMismatch, at, token.Path, outcome.Message ??= ValueShape.OlderStringForm(type));
                }

                return;
            }

            var error = outcome.Error;
            if (outcome.Parsed)
            {
                token.Kind = kind;
                token.Typed = outcome.Value;

                // A bad hex fallback, which is never used: the color stands, with a Violation.
                if (error == ValueParseError.InvalidHex && MayName(token))
                {
                    errors.AddViolation(token.Layer, TypedValues.ErrorKind(error), at, token.Path, outcome.Message ??= TypedValues.Message(type, error, location.Kind));
                }
            }
            else if (TypedValues.KeepsRaw(error))
            {
                token.KeptRaw = true;
                if (MayName(token))
                {
                    errors.AddViolation(token.Layer, TypedValues.ErrorKind(error), at, token.Path, outcome.Message ??= TypedValues.Message(type, error, location.Kind));
                }
            }
            else
            {
                Break(token, token);
                Report(TypedValues.ErrorKind(error), at, token, outcome.Message ??= TypedValues.Message(type, error, location.Kind));
            }
        }

        private TypedOutcome ParseTyped(ValueLocation location, TokenValueKind kind, string type)
        {
            var outcome = new TypedOutcome();
            if (location.Kind == RawValueKind.String && kind is TokenValueKind.Color or TokenValueKind.Dimension or TokenValueKind.Duration)
            {
                outcome.LegacyString = true;
                return outcome;
            }

            var raw = location.Holder.Node.Raw(location.Span, location.Kind, type);
            outcome.Parsed = TypedValues.TryParse(kind, raw, out var value, out var error);
            if (!outcome.Parsed && error == ValueParseError.UnresolvedReference)
            {
                if (!TrySubstitute(location, type, outcome, out raw))
                {
                    return outcome;
                }

                outcome.Parsed = TypedValues.TryParse(kind, raw, out value, out error);
            }

            outcome.Value = value;
            outcome.Error = error;
            return outcome;
        }

        // The value with each {"$ref"} object written inside it replaced by the text it resolves to, every one already
        // resolved (the token's own sites, its location sites and the sites inside the arrays they stand for). An array a
        // site in the value stands for is copied with its own sites replaced, one level deep, for color components (spec
        // Example 35); any other object or array is replaced by an empty one of its kind, because no position a single-value
        // type allows a reference at holds one, so the parse reports the wrong kind and substitution never expands a value
        // that contains itself. The bytes copied are limited per resolve. A site that resolves to nothing, or a copy past the
        // limit, is recorded in the outcome; each token whose value this is reports it.
        private bool TrySubstitute(ValueLocation location, string type, TypedOutcome outcome, out RawTokenValue substituted)
        {
            substituted = default;
            var pieces = new List<(ObjectNode? Node, TextSpan Span, byte[]? Literal)>();
            if (Collect(location, expand: true, pieces) is { } failure)
            {
                outcome.Failure = failure;
                return false;
            }

            long length = 0;
            foreach (var piece in pieces)
            {
                length += piece.Literal?.Length ?? piece.Span.Length;
            }

            if (length > substitutionBytes)
            {
                outcome.OverLimit = true;
                return false;
            }

            substitutionBytes -= length;
            var bytes = new byte[length];
            var to = 0;
            foreach (var (node, span, literal) in pieces)
            {
                var from = literal is null ? node!.Bytes(span) : literal;
                from.CopyTo(bytes.AsSpan(to));
                to += from.Length;
            }

            substituted = new RawTokenValue(bytes, 0, bytes.Length, location.Kind, type);
            return true;
        }

        private SiteFailure? Collect(ValueLocation location, bool expand, List<(ObjectNode? Node, TextSpan Span, byte[]? Literal)> pieces)
        {
            var holder = location.Holder;
            var source = holder.Node.Bytes(location.Span);
            var reader = new Utf8JsonReader(source, ValueReading);
            var from = 0;
            try
            {
                var top = true;
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.StartObject && !top
                        && refSites.TryGetValue(Key(holder.Layer, location.Span.Start + (int)reader.TokenStartIndex), out var site)
                        && site is { Visit: Finished })
                    {
                        if (site.Failure is { } failure)
                        {
                            return failure;
                        }

                        var start = (int)reader.TokenStartIndex;
                        reader.Skip();
                        pieces.Add((holder.Node, new TextSpan(location.Span.Start + from, start - from), null));
                        from = (int)reader.TokenStartIndex + 1;
                        var with = site.Location!;
                        if (with.Kind == RawValueKind.Array && expand)
                        {
                            if (Collect(with, expand: false, pieces) is { } inner)
                            {
                                return inner;
                            }
                        }
                        else
                        {
                            pieces.Add(with.Kind switch
                            {
                                RawValueKind.Object => (null, default, EmptyObject),
                                RawValueKind.Array => (null, default, EmptyArray),
                                _ => (with.Holder.Node, with.Span, null),
                            });
                        }
                    }

                    top = false;
                }
            }
            catch (InvalidOperationException)
            {
                // An escaped unpaired surrogate, reported at load; the parse has already found it an invalid string.
            }

            pieces.Add((holder.Node, new TextSpan(location.Span.Start + from, source.Length - from), null));
            return null;
        }

        /// <summary>What parsing one place as one typed kind gave, shared by every token whose value is that place.</summary>
        private sealed class TypedOutcome
        {
            public bool Parsed { get; set; }

            public object? Value { get; set; }

            public ValueParseError Error { get; set; }

            public bool LegacyString { get; set; }

            public SiteFailure? Failure { get; set; }

            public bool OverLimit { get; set; }

            // The finding's message, built once for every token that reports it.
            public string? Message { get; set; }
        }

        private void Depend(ResolvedToken token, ResolvedToken cause)
        {
            Break(token, cause);
            token.Need = null;

            // One message per cause: the error's path says which dependent it is, and a long cause name is not copied once
            // per dependent.
            cause.DependentMessage ??= cause.IsInCycle
                ? $"This token's reference leads to the circular reference chain at '{Name(cause)}', so it has no value either."
                : $"This token's reference leads to the error at '{Name(cause)}', so it has no value either.";
            Report(TokenErrorKind.DependsOnBrokenToken, token.ReferenceAt, token, cause.DependentMessage);
        }

        private void BrokenReference(ResolvedToken token, TokenErrorKind kind, int layer, int at, string message)
        {
            token.HasBrokenReference = true;
            token.Need = null;
            Break(token, token);
            Report(kind, layer, at, token, message);
        }

        private string Cached(int layer, int at, TokenErrorKind kind, Func<string> build)
        {
            var key = ((long)layer << 40) | ((long)at << 8) | (long)kind;
            if (!messages.TryGetValue(key, out var message))
            {
                message = build();
                messages[key] = message;
            }

            return message;
        }

        // The token's own $type; one that is not a string is reported where it is written (InvalidPropertyValue, at load)
        // and leaves the token untyped and broken.
        private void SetOwnType(ResolvedToken token)
        {
            if (token.Node.TypeMember is not { } own)
            {
                return;
            }

            if (own.Text is null)
            {
                Break(token, token);
                return;
            }

            token.Type = own.Text;
            token.TypeMember = own;
            token.TypeSource = TypeSource.Explicit;
            ReportUnknownType(token, own, token.Layer);
        }

        private void SetGroupType(ResolvedToken token, bool reportMissing)
        {
            var key = token.Node.Holder!.KeySpan.Start;
            if (token.NearestGroupType() is not { } found)
            {
                Break(token, token);
                if (reportMissing)
                {
                    Report(TokenErrorKind.MissingType, key, token, NoType);
                }

                return;
            }

            var (member, group) = (found.Member, found.Node);
            if (member.Text is null)
            {
                Break(token, token);
                if (reportMissing)
                {
                    if (!groupTypeMessages.TryGetValue(group, out var message))
                    {
                        message = $"The nearest $type above this token, on {GroupName(group)}, is not a string, so the token has no type (spec 5.2.2).";
                        groupTypeMessages[group] = message;
                    }

                    Report(TokenErrorKind.MissingType, key, token, message);
                }

                return;
            }

            token.Type = member.Text;
            token.TypeMember = member;
            token.TypeSource = TypeSource.Group;
            ReportUnknownType(token, member, found.Layer);
        }

        // Conformance matrix A29: reported for each token whose own or inherited $type names it, never for a reference that
        // takes its target's type, which is reported at the target.
        private void ReportUnknownType(ResolvedToken token, Member type, int layer)
        {
            if (!TypeDetermination.IsDefined(type.Text!))
            {
                Report(TokenErrorKind.UnknownType, layer, type.ValueSpan.Start, token, UnknownTypeMessage);
            }
        }

        // T02.4.3, T02.5.3: every reference written in the value, recorded with its span for renames and "used by". A
        // composite's sub-value references come from its type's parser, which applies matrix A18's positions; it lists them
        // only when nothing else is wrong with the value.
        private static void RecordReferences(ResolvedToken token)
        {
            var node = token.Node;
            if (node.Kind == NodeKind.Reference)
            {
                if (node.RefMember is { Text: { } refText } member && PointerSite(refText, member.ValueSpan, string.Empty) is { } site)
                {
                    token.References = [site];
                }

                return;
            }

            if (node.ValueMember is not { } value)
            {
                return;
            }

            if (value.ValueKind == RawValueKind.String)
            {
                if (value.Text is { } text && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
                {
                    token.References = [new ReferenceSite(value.ValueSpan, path, string.Empty, ValueReferenceSyntax.Curly)];
                }

                return;
            }

            if (value.ValueKind == RawValueKind.Object && TryReadRefObject(node.Bytes(value.ValueSpan), value.ValueSpan.Start, out var pointer, out var pointerSpan))
            {
                if (PointerSite(pointer, pointerSpan, string.Empty) is { } site)
                {
                    token.References = [site];
                }

                return;
            }

            token.References = CompositeReferences(node, token.Type);
        }

        // The references a composite value's parser lists for its sub-values (matrix A18 positions), with their spans; empty
        // for any other type, or when something else is wrong with the value.
        private static List<ReferenceSite> CompositeReferences(ObjectNode node, string? type)
        {
            if (node.ValueMember is not { ValueKind: RawValueKind.Object or RawValueKind.Array } value)
            {
                return [];
            }

            var raw = node.RawValue!.Value;
            IReadOnlyList<ValueReference> found;
            var parsed = type switch
            {
                "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(raw, out _, out _, out found),
                "border" => TokenValueParsers.TryParseBorder(raw, out _, out _, out found),
                "transition" => TokenValueParsers.TryParseTransition(raw, out _, out _, out found),
                "shadow" => TokenValueParsers.TryParseShadow(raw, out _, out _, out found),
                "gradient" => TokenValueParsers.TryParseGradient(raw, out _, out _, out found),
                "typography" => TokenValueParsers.TryParseTypography(raw, out _, out _, out found),
                _ => Nothing(out found),
            };

            if (parsed || found.Count == 0)
            {
                return [];
            }

            var sites = new List<ReferenceSite>(found.Count);
            foreach (var reference in found)
            {
                var span = new TextSpan(value.ValueSpan.Start + reference.Start, reference.Length);
                if (reference.Syntax == ValueReferenceSyntax.Curly)
                {
                    if (TryReadString(node.Bytes(span), out var text) && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
                    {
                        sites.Add(new ReferenceSite(span, path, reference.Pointer, ValueReferenceSyntax.Curly));
                    }
                }
                else if (TryReadRefObject(node.Bytes(span), span.Start, out var inner, out var innerSpan) && PointerSite(inner, innerSpan, reference.Pointer) is { } site)
                {
                    sites.Add(site);
                }
            }

            return sites;
        }

        // A pointer that names a token, or a place in its value, is recorded under that token's path.
        private static ReferenceSite? PointerSite(string pointer, TextSpan span, string at)
        {
            if (!JsonPointer.TryParse(pointer, out var segments, out _))
            {
                return null;
            }

            var target = JsonPointer.ToTarget(segments);
            return target.Kind is JsonPointerTargetKind.Node or JsonPointerTargetKind.Value
                ? new ReferenceSite(span, target.Path, at, ValueReferenceSyntax.Pointer)
                : null;
        }

        private static void Break(ResolvedToken token, ResolvedToken cause)
        {
            token.IsBroken = true;
            token.BrokenBy ??= cause;
        }

        private static string GroupName(ObjectNode group) =>
            group.Path.Length == 0 ? "the document's root group" : $"the group '{group.Path}'";
    }
}
