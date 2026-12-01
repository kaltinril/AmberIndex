using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal;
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

    internal static ResolvedTokens Resolve(byte[] source, ObjectNode? root, bool strict, int maxAliasChainLength) =>
        Resolve([new ResolveLayer(source, root, strict, maxAliasChainLength)]);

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

            var chainLimits = new int[layers.Count];
            for (var i = 0; i < chainLimits.Length; i++)
            {
                chainLimits[i] = layers[i].MaxAliasChainLength;
            }

            var walker = new Walker(new ResolvedTokens(top, tokens, []), errors, merge, length, chainLimits);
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
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject
            || !reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !JsonStrings.TextEquals(ref reader, "$ref"u8)
            || !reader.Read() || reader.TokenType != JsonTokenType.String)
        {
            return false;
        }

        pointerSpan = new TextSpan(offset + (int)reader.TokenStartIndex, reader.ValueSpan.Length + 2);

        // An escaped unpaired surrogate: the loader reported it; such text names nothing.
        if (!JsonStrings.TryGetString(ref reader, out var text))
        {
            return false;
        }

        pointer = text;
        return reader.Read() && reader.TokenType == JsonTokenType.EndObject;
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
        reader.Read();
        if (JsonStrings.TryGetString(ref reader, out var decoded))
        {
            text = decoded;
            return true;
        }

        text = string.Empty;
        return false;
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
        private const string ChainTooLong = "This token's chain of references is longer than TokenLoadOptions.MaxAliasChainLength allows (1,024 links by default), so it has no value; raise the option to resolve it.";
        private const string SubstitutionLimit = "The values this value's {\"$ref\"} objects stand for are larger than the file allows to be substituted (a limit against one large value copied into many tokens), so the token has no value.";
        private const string UnknownTypeMessage = "This token's type is not one the DTCG format defines (spec 8), so other tools may reject the file; the token is kept as raw JSON.";

        // Findings at inherited tokens build those tokens' paths, so the characters they build are limited: a fixed allowance
        // plus this many per byte of the file (the long-name rule, T13.2.4).
        private const long PathCharactersAllowance = 1_048_576;
        private const long PathCharactersPerByte = 64;

        private static readonly List<ValueSite> NoSites = [];
        private static readonly CompositeInfo NoComposite = new();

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
        private readonly Dictionary<long, List<ValueSite>> expansionSites = [];
        private readonly HashSet<long> settledPlaces = [];

        // Per written token and holder type: its own sites, and its composite references (OwnSites, Composite).
        private readonly Dictionary<(ObjectNode Node, string? Type), List<ValueSite>> ownSiteLists = [];
        private readonly Dictionary<(ObjectNode Node, string? Type), CompositeInfo> composites = [];

        // Each place's text with its references substituted (Expand).
        private readonly Dictionary<long, PlaceText> placeTexts = [];

        // The typed parse of each place, by layer and where it starts, and kind (CheckTyped).
        private readonly Dictionary<(long Place, TokenValueKind Kind), TypedOutcome> typedOutcomes = [];

        // Messages that quote text from a file, by layer, where that text starts and the kind: inherited copies of a token
        // share its defining text, so they share the message (the long-name rule, T13.2.4).
        private readonly Dictionary<long, string> messages = [];

        // Each layer's TokenLoadOptions.MaxAliasChainLength, by layer index.
        private readonly int[] chainLimits;
        private readonly Dictionary<ObjectNode, string> groupTypeMessages = [];

        public Walker(ResolvedTokens resolved, LayerErrors errors, ExtendsMerge merge, long sourceLength, int[] chainLimits)
        {
            this.resolved = resolved;
            this.chainLimits = chainLimits;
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
                errors.Add(layer, kind, at, token, message);
            }
        }

        private string Name(ResolvedToken token) => MayName(token) ? Excerpt.Of(token.Path) : "an inherited copy of '" + Excerpt.Of(token.Node.Path) + "'";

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

            // A typed value needs every reference it will substitute resolved first: the sites in its place, and in the places
            // those stand for, transitively. A place whose closure another token has waited on is settled for good, so it is
            // never walked again (QA B1b); the queue and the places seen are dropped once the token is through.
            if (token.SiteQueue is null && !token.IsBroken && IsTyped(token) && token.Location is { Kind: RawValueKind.Object or RawValueKind.Array } here
                && !settledPlaces.Contains(PlaceKey(here)))
            {
                token.SiteQueue = [.. ExpansionSitesIn(here.Holder, here.Span)];
                token.SeenPlaces = [PlaceKey(here)];
            }

            if (token.SiteQueue is { } queue)
            {
                while (token.SiteIndex < queue.Count)
                {
                    var site = queue[token.SiteIndex];
                    if (site.Visit != Finished)
                    {
                        token.Need = site;
                        token.NeedFinished = false;
                        return site;
                    }

                    token.SiteIndex++;
                    if (site.Failure is null && site.Location is { Kind: RawValueKind.Object or RawValueKind.Array } stood)
                    {
                        var key = PlaceKey(stood);
                        if (!settledPlaces.Contains(key) && token.SeenPlaces!.Add(key))
                        {
                            queue.AddRange(ExpansionSitesIn(stood.Holder, stood.Span));
                        }
                    }
                }

                if (token.SeenPlaces is { } seen)
                {
                    settledPlaces.UnionWith(seen);
                    token.SeenPlaces = null;
                    token.SiteQueue = NoSites;
                }
            }

            token.Need = null;
            return null;
        }

        private static long PlaceKey(ValueLocation place) => Key(place.Holder.Layer, place.Span.Start);

        // Whether the token's value is parsed into a typed value: its type, the token's own or its nearest group's when its
        // value is not a whole-value reference, is one Phase 10 resolves.
        private static bool IsTyped(ResolvedToken token) =>
            !token.IsWholeReference && TypedValues.KindOf(HolderType(token)) is not null;

        // A token's type as a holder of a literal value: its own $type, else its nearest group's, known before the token is
        // resolved (a walk only steps into a literal).
        private static string? HolderType(ResolvedToken token) =>
            token.Node.TypeMember is { } own ? own.Text : token.NearestGroupType()?.Member.Text;

        // The {"$ref"} objects written inside a token's value, in source order, read once per defining token, with the aliases
        // its composite type lets stand for a sub-value (matrix A18), so a loop through one makes its holder circular. One
        // list per written token and type, shared by its inherited copies. The value's own root, when it is a {"$ref"}
        // object, is the token's whole-value reference, not a site inside it.
        private List<ValueSite> OwnSites(ResolvedToken token)
        {
            var type = HolderType(token);
            var sites = RefSitesIn(token);
            var aliases = Composite(token.Node, type).Curly;
            if (aliases.Count == 0)
            {
                return sites;
            }

            if (ownSiteLists.TryGetValue((token.Node, type), out var known))
            {
                return known;
            }

            // Merged in source order, so the first looping reference is the first in the value.
            sites = new List<ValueSite>(sites);
            foreach (var reference in aliases.Values)
            {
                sites.Add(AliasSite(reference, token));
            }

            sites.Sort((a, b) => a.ReferenceAt.CompareTo(b.ReferenceAt));
            ownSiteLists[(token.Node, type)] = sites;
            return sites;
        }

        // Every reference a typed value substitutes inside one place of a holder's value: its {"$ref"} objects and the aliases
        // its composite type lets stand there. One list per place, shared.
        private List<ValueSite> ExpansionSitesIn(ResolvedToken holder, TextSpan span)
        {
            var key = Key(holder.Layer, span.Start);
            if (expansionSites.TryGetValue(key, out var known))
            {
                return known;
            }

            known = SitesIn(holder, span);
            var aliases = Composite(holder.Node, HolderType(holder)).Curly;
            List<ValueSite>? merged = null;
            foreach (var reference in aliases.Values)
            {
                if (reference.Span.Start >= span.Start && reference.Span.Start < span.End)
                {
                    (merged ??= new List<ValueSite>(known)).Add(AliasSite(reference, holder));
                }
            }

            if (merged is not null)
            {
                merged.Sort((a, b) => a.ReferenceAt.CompareTo(b.ReferenceAt));
                known = merged;
            }

            expansionSites[key] = known;
            return known;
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
            var top = true;
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.StartObject && !top)
                {
                    var start = value.ValueSpan.Start + (int)reader.TokenStartIndex;
                    var probe = reader;

                    // A pointer with an escaped unpaired surrogate, reported at load, names nothing and is no site.
                    if (probe.Read() && probe.TokenType == JsonTokenType.PropertyName && JsonStrings.TextEquals(ref probe, "$ref"u8)
                        && probe.Read() && probe.TokenType == JsonTokenType.String
                        && JsonStrings.TryGetString(ref probe, out var pointer))
                    {
                        var at = value.ValueSpan.Start + (int)probe.TokenStartIndex;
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

            return sites;
        }

        // Reads the token's own whole-value reference, if any, and reports one that names nothing.
        private void Begin(ResolvedToken token)
        {
            var node = token.Node;
            if ((node.Kind != NodeKind.Reference && node.RefMember is not null) || HoldsChildren(node))
            {
                // $ref beside $value (RefAndValue, matrix A07 (4)), or a token holding child tokens or groups, a $ref token
                // included (ValueAndChildren, InvalidRootToken; spec 6.1, matrix A21): reported at load, and the token has no value.
                Break(token, token);
                return;
            }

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
                else if (resolved.FindGroup(site.AliasTarget) is not null)
                {
                    site.Failure = SiteFailure.Own(TokenErrorKind.AliasToGroup, site.Layer, site.ReferenceAt,
                        Cached(site.Layer, site.ReferenceAt, TokenErrorKind.AliasToGroup, () => $"An alias in this value, or one a $ref leads to, names the group '{Excerpt.Of(site.AliasTarget.Text)}'; an alias can only name a token (spec 7.1.1)."));
                }
                else
                {
                    site.Failure = SiteFailure.Own(TokenErrorKind.MissingAliasTarget, site.Layer, site.ReferenceAt,
                        Cached(site.Layer, site.ReferenceAt, TokenErrorKind.MissingAliasTarget, () => $"An alias in this value, or one a $ref leads to, names '{Excerpt.Of(site.AliasTarget.Text)}', which is not a token in the document (spec 7.4.5)."));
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
                    var root = group.Find("$root")?.Token is not null ? $" To alias its root token, write {{{Excerpt.Of(path.Text)}.$root}} (spec 6.2)." : string.Empty;
                    return $"This alias names the group '{Excerpt.Of(path.Text)}'; an alias can only name a token (spec 7.1.1).{root}";
                }));
            }
            else
            {
                BrokenReference(token, TokenErrorKind.MissingAliasTarget, token.Layer, at, Cached(token.Layer, at, TokenErrorKind.MissingAliasTarget,
                    () => $"This alias names '{Excerpt.Of(path.Text)}', which is not a token in the document (spec 7.4.5)."));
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

                    // A whole-value reference is one link more than the token it names, whose length is already known
                    // (it is located), so the length costs nothing to count however the chain is walked.
                    if (node is ResolvedToken { IsWholeReference: true } token && need is ResolvedToken target && ReferenceEquals(token.Target, target))
                    {
                        token.ChainLength = target.ChainLength + 1;
                        if (token.ChainLength > chainLimits[token.Layer])
                        {
                            token.Location = null;
                            Fail(token, TokenErrorKind.AliasChainTooLong, token.ReferenceAt, ChainTooLong);
                            return null;
                        }
                    }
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
                    // An escaped unpaired surrogate names nothing a pointer can spell.
                    JsonStrings.TryGetString(ref reader, out var name);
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

            return landing.Kind == RawValueKind.String && Composite(holder.Node, HolderType(holder)).Curly.TryGetValue(start, out var reference)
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
            token.SiteQueue = null;
            RecordReferences(token);
        }

        // Spec 8, 8.7: a number token's value must be a JSON number, read with the internal parser (D-08; a lexeme with no
        // finite double is out of range, matrix A30); no official type allows null (matrix A22). A type Phase 10 resolves is parsed in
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
                // A22 covers the official types; a non-standard or vendor type's value stays raw, null included (default).
                if (location.Kind == RawValueKind.Null && (token.Type is null || TypeDetermination.IsDefined(token.Type)))
                {
                    Break(token, token);
                    Report(TokenErrorKind.TypeMismatch, at, token, NullValue);
                }
                else if (TypedValues.KindOf(token.Type) is { } kind)
                {
                    CheckTyped(token, location, at, kind);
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

        // Phase 10: a type with a typed value is parsed in full, with each reference written inside the value ({"$ref"}
        // objects, and the aliases a composite lets stand for a sub-value) substituted first (spec 7.3, 9). A shape problem is
        // an error and the token has no value; a unit or color space a later spec may add, and a JSON string for a color,
        // dimension or duration that is not the pre-2025.10 string form, is a Violation and the token keeps its raw value
        // (project_decisions.md, Phase 10 typed values). That older form, at the top or as a composite's sub-value, is read
        // with a LegacyValueForm Violation (matrix A27, T10.10.1). A value that contains itself once substituted is
        // circular (spec 6.7.4, T10.4.3). Each place is parsed once per kind and the outcome shared by every token whose
        // value it is (QA B1).
        private void CheckTyped(ResolvedToken token, ValueLocation location, int at, TokenValueKind kind)
        {
            var type = token.Type!;
            var key = (PlaceKey(location), kind);
            if (!typedOutcomes.TryGetValue(key, out var outcome))
            {
                outcome = ParseTyped(location, kind, type);
                typedOutcomes[key] = outcome;
            }

            if (outcome.Cycle is { } cycle)
            {
                if (cycle.Sites.TryGetValue(token.Node, out var site))
                {
                    Break(token, token);
                    token.IsInCycle = true;
                    Report(TokenErrorKind.CircularAlias, site.Layer, site.ReferenceAt, token, cycle.Message);
                }
                else
                {
                    Depend(token, cycle.Cause);
                }

                return;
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

            var error = outcome.Error;
            if (outcome.UnreadableString)
            {
                token.KeptRaw = true;
                if (MayName(token))
                {
                    errors.AddViolation(token.Layer, TokenErrorKind.TypeMismatch, at, token, outcome.Message ??= ValueShape.UnreadableString(type));
                }

                return;
            }

            if (outcome.Parsed)
            {
                token.Kind = kind;
                token.Typed = outcome.Value;

                // A bad hex fallback, which is never used, a member a composite does not define (spec 9.2) or the
                // pre-2025.10 string form (spec 6.8): the value stands, with a Violation.
                if (error is ValueParseError.InvalidHex or ValueParseError.UnknownMember or ValueParseError.LegacyStringForm && MayName(token))
                {
                    errors.AddViolation(token.Layer, TypedValues.ErrorKind(error), at, token, outcome.Message ??= TypedValues.Message(type, error, location.Kind));
                }
            }
            else if (TypedValues.KeepsRaw(error))
            {
                token.KeptRaw = true;
                if (MayName(token))
                {
                    errors.AddViolation(token.Layer, TypedValues.ErrorKind(error), at, token, outcome.Message ??= TypedValues.Message(type, error, location.Kind));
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
            var raw = location.Holder.Node.Raw(location.Span, location.Kind, type);
            outcome.Parsed = TypedValues.TryParse(kind, raw, out var value, out var error);

            // A string that is not the pre-2025.10 form is kept raw with a warning; one whose number overflows is
            // NumberOutOfRange, as in the object form (matrix A27).
            if (!outcome.Parsed && error != ValueParseError.NumberOutOfRange && location.Kind == RawValueKind.String
                && kind is TokenValueKind.Color or TokenValueKind.Dimension or TokenValueKind.Duration)
            {
                outcome.UnreadableString = true;
                return outcome;
            }
            var hasSites = location.Kind is RawValueKind.Object or RawValueKind.Array && ExpansionSitesIn(location.Holder, location.Span).Count > 0;
            if (!outcome.Parsed && hasSites)
            {
                // Substituted first when references are the value's one problem; otherwise only checked for a value that
                // contains itself, which is circular whatever else is wrong (T10.4.3).
                var text = Expand(location);
                if (text.Cycle is not null || error == ValueParseError.UnresolvedReference)
                {
                    outcome.Cycle = text.Cycle;
                    outcome.Failure = text.Failure;
                    outcome.OverLimit = text.OverLimit;
                    if (text.Cycle is not null || text.Failure is not null || text.OverLimit)
                    {
                        return outcome;
                    }

                    var expanded = text.Text;
                    var bytes = MemoryMarshal.TryGetArray(expanded, out var segment) && segment.Offset == 0 && segment.Count == segment.Array!.Length
                        ? segment.Array
                        : expanded.ToArray();
                    raw = new RawTokenValue(bytes, 0, bytes.Length, location.Kind, type);
                    outcome.Parsed = TypedValues.TryParse(kind, raw, out value, out error);
                }
            }

            outcome.Value = value;
            outcome.Error = error;
            return outcome;
        }

        // The text of one place with every reference inside it replaced by the text it stands for, places inside those
        // expanded the same way, each place once (memoized) and without recursion. A {"$ref"} stands for the value at its
        // location; an alias at a sub-value position for its token's value, which must have the sub-value's type (spec 9);
        // an alias element of a shadow or gradient array for its target's one item (matrix A19). A place met again while it
        // is being expanded contains itself (spec 6.7.4, T10.4.3). Bytes copied are limited per resolve.
        private PlaceText Expand(ValueLocation root)
        {
            if (placeTexts.TryGetValue(PlaceKey(root), out var done))
            {
                return done;
            }

            var frames = new List<ExpandFrame> { Frame(root) };
            var onStack = new Dictionary<long, int> { [PlaceKey(root)] = 0 };
            while (true)
            {
                var frame = frames[frames.Count - 1];
                if (frame.Next == frame.Replacements.Count)
                {
                    var text = Build(frame);
                    placeTexts[PlaceKey(frame.Place)] = text;
                    onStack.Remove(PlaceKey(frame.Place));
                    frames.RemoveAt(frames.Count - 1);
                    if (frames.Count == 0)
                    {
                        return text;
                    }

                    if (Consume(frames[frames.Count - 1], text) is { } failed)
                    {
                        return FailAll(frames, new PlaceText { Failure = failed });
                    }

                    continue;
                }

                var (_, _, site, element) = frame.Replacements[frame.Next];
                if (site.Failure is { } failure)
                {
                    return FailAll(frames, new PlaceText { Failure = failure });
                }

                if (Mismatch(frame, site, element) is { } mismatch)
                {
                    return FailAll(frames, new PlaceText { Failure = mismatch });
                }

                var target = site.Location!;
                if (target.Kind is not (RawValueKind.Object or RawValueKind.Array))
                {
                    Splice(frame, CurrentForm(site, target) ?? target.Holder.Node.Raw(target.Span, target.Kind, null).Utf8);
                    continue;
                }

                var key = PlaceKey(target);
                if (placeTexts.TryGetValue(key, out var known))
                {
                    if (Consume(frame, known) is { } failed)
                    {
                        return FailAll(frames, new PlaceText { Failure = failed });
                    }

                    continue;
                }

                if (onStack.TryGetValue(key, out var start))
                {
                    return CloseCycle(frames, start);
                }

                onStack[key] = frames.Count;
                frames.Add(Frame(target));
            }
        }

        // The references a place substitutes, in source order: each {"$ref"} object and each alias site inside it.
        private ExpandFrame Frame(ValueLocation place)
        {
            var frame = new ExpandFrame(place, place.Holder.Node.Raw(place.Span, place.Kind, null).Utf8);
            var holder = place.Holder;
            var type = HolderType(holder);
            var composite = Composite(holder.Node, type);
            var reader = new Utf8JsonReader(frame.Source.Span, ValueReading);
            var top = true;
            while (reader.Read())
            {
                if (!top && reader.TokenType is JsonTokenType.StartObject or JsonTokenType.String)
                {
                    var at = place.Span.Start + (int)reader.TokenStartIndex;
                    var isObject = reader.TokenType == JsonTokenType.StartObject;
                    if ((isObject ? refSites.TryGetValue(Key(holder.Layer, at), out var site) : aliasSites.TryGetValue(Key(holder.Layer, at), out site))
                        && site is { Visit: Finished })
                    {
                        var start = (int)reader.TokenStartIndex;
                        if (isObject)
                        {
                            reader.Skip();
                        }

                        var end = (int)reader.TokenStartIndex + (isObject ? 1 : reader.ValueSpan.Length + 2);
                        composite.Expected.TryGetValue(at, out var expected);
                        var element = site.IsAlias && expected is not null && expected == type && type is "shadow" or "gradient";
                        frame.Replacements.Add((start, end, site, element));
                    }
                }

                top = false;
            }

            return frame;
        }

        // Spec 9: an alias standing for a sub-value names a token of that sub-value's type; an alias element of a shadow or
        // gradient array a token of the composite's own type.
        private SiteFailure? Mismatch(ExpandFrame frame, ValueSite site, bool element)
        {
            if (!site.IsAlias || !Composite(frame.Place.Holder.Node, HolderType(frame.Place.Holder)).Expected.TryGetValue(site.ReferenceAt, out var expected)
                || expected is null || !resolved.TryGet(site.AliasTarget, out var target) || target.Type is not { } actual
                || string.Equals(actual, expected, StringComparison.Ordinal))
            {
                return null;
            }

            var what = element ? $"an element of this {expected}" : $"this {expected} sub-value";
            return SiteFailure.Own(TokenErrorKind.TypeMismatch, site.Layer, site.ReferenceAt, Cached(site.Layer, site.ReferenceAt, TokenErrorKind.TypeMismatch,
                () => $"The alias for {what} names '{Excerpt.Of(site.AliasTarget.Text)}', a {Excerpt.Of(actual)} token, not a {expected} token (spec 9)."));
        }

        // The 2025.10 form of an aliased token's value written in the older string form (matrix A27), spliced in its place so
        // the older form is reported once, at the token that writes it, and not again at each composite aliasing it, as for
        // a whole-value alias; null for any other target. The parse is the place's own, shared with its token (QA B1).
        private ReadOnlyMemory<byte>? CurrentForm(ValueSite site, ValueLocation target)
        {
            if (!site.IsAlias || target.Kind != RawValueKind.String || target.Holder.Type is not { } type
                || TypedValues.KindOf(type) is not { } kind || kind is not (TokenValueKind.Dimension or TokenValueKind.Duration or TokenValueKind.Color))
            {
                return null;
            }

            var key = (PlaceKey(target), kind);
            if (!typedOutcomes.TryGetValue(key, out var outcome))
            {
                outcome = ParseTyped(target, kind, type);
                typedOutcomes[key] = outcome;
            }

            var node = !outcome.Parsed || outcome.Error != ValueParseError.LegacyStringForm ? null
                : outcome.Value switch
                {
                    TokenDimension dimension => Writing.TypedJson.Of(dimension),
                    TokenDuration duration => Writing.TypedJson.Of(duration),
                    TokenColor color => Writing.TypedJson.Of(color),
                    _ => null,
                };
            if (node is null)
            {
                return null;
            }

            return Writing.JsonText.Utf8(Writing.TypedJson.Write(node));
        }

        // Takes a substituted place's text into the frame that refers to it: whole, or for an alias element its one item.
        private SiteFailure? Consume(ExpandFrame frame, PlaceText text)
        {
            var (_, _, site, element) = frame.Replacements[frame.Next];
            if (text.Cycle is not null || text.Failure is not null || text.OverLimit)
            {
                return text.Cycle is { } cycle ? SiteFailure.DependsOn(cycle.Cause) : text.Failure ?? SiteFailure.Own(TokenErrorKind.TypeMismatch, site.Layer, site.ReferenceAt, SubstitutionLimit);
            }

            var replacement = text.Text;
            if (element)
            {
                if (OneItem(text) is not { } item)
                {
                    return SiteFailure.Own(TokenErrorKind.TypeMismatch, site.Layer, site.ReferenceAt,
                        $"This element aliases '{Excerpt.Of(site.AliasTarget.Text)}', whose value holds several items; an element stands for one item, and arrays are not flattened (spec 9.1, matrix A19).");
                }

                replacement = item;
            }

            Splice(frame, replacement);
            return null;
        }

        // Puts the text a reference stands for in place of the reference, after the text before it.
        private static void Splice(ExpandFrame frame, ReadOnlyMemory<byte> replacement)
        {
            var (start, end, _, _) = frame.Replacements[frame.Next];
            frame.Pieces.Add(frame.Source.Slice(frame.From, start - frame.From));
            frame.Pieces.Add(replacement);
            frame.From = end;
            frame.Next++;
        }

        // Matrix A19: a value standing for one array element is a single object, or an array of exactly one item; worked out
        // once per place.
        private static ReadOnlyMemory<byte>? OneItem(PlaceText text)
        {
            if (text.ItemRead)
            {
                return text.Item;
            }

            text.ItemRead = true;
            var reader = new Utf8JsonReader(text.Text.Span, ValueReading);
            reader.Read();
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                text.Item = text.Text;
                return text.Item;
            }

            int? start = null;
            var end = 0;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (start is not null)
                {
                    return null;
                }

                start = (int)reader.TokenStartIndex;
                reader.Skip();
                end = (int)reader.BytesConsumed;
            }

            text.Item = start is { } first ? text.Text.Slice(first, end - first) : null;
            return text.Item;
        }

        private PlaceText Build(ExpandFrame frame)
        {
            if (frame.Replacements.Count == 0)
            {
                return new PlaceText { Text = frame.Source };
            }

            frame.Pieces.Add(frame.Source.Slice(frame.From));
            long length = 0;
            foreach (var piece in frame.Pieces)
            {
                length += piece.Length;
            }

            if (length > substitutionBytes)
            {
                return new PlaceText { OverLimit = true };
            }

            substitutionBytes -= length;
            var bytes = new byte[length];
            var to = 0;
            foreach (var piece in frame.Pieces)
            {
                piece.Span.CopyTo(bytes.AsSpan(to));
                to += piece.Length;
            }

            return new PlaceText { Text = bytes };
        }

        // A failure inside a place fails every place being expanded around it.
        private PlaceText FailAll(List<ExpandFrame> frames, PlaceText failed)
        {
            foreach (var frame in frames)
            {
                placeTexts[PlaceKey(frame.Place)] = failed;
            }

            return failed;
        }

        // The places from start to the top contain each other: each is circular, and every token whose value holds one of the
        // references closing the loop is circular; the places around them depend on the loop.
        private PlaceText CloseCycle(List<ExpandFrame> frames, int start)
        {
            var text = new StringBuilder("The value contains itself once its references are substituted: ");
            var sites = new Dictionary<ObjectNode, ValueSite>();
            for (var i = start; i < frames.Count; i++)
            {
                var site = frames[i].Replacements[frames[i].Next].Site;
                if (i - start < CycleNamesShown)
                {
                    text.Append(i == start ? string.Empty : " -> ").Append(Describe(site));
                }

                frames[i].Place.Holder.IsInCycle = true;
                if (!sites.ContainsKey(frames[i].Place.Holder.Node))
                {
                    sites[frames[i].Place.Holder.Node] = site;
                }
            }

            if (frames.Count - start > CycleNamesShown)
            {
                text.Append(" ... (").Append((frames.Count - start - CycleNamesShown).ToString(CultureInfo.InvariantCulture)).Append(" more)");
            }

            var cycle = new PlaceCycle(sites, text.Append(" (spec 6.7.4).").ToString(), frames[start].Place.Holder);
            var circular = new PlaceText { Cycle = cycle };
            for (var i = start; i < frames.Count; i++)
            {
                placeTexts[PlaceKey(frames[i].Place)] = circular;
            }

            var dependent = new PlaceText { Failure = SiteFailure.DependsOn(cycle.Cause) };
            for (var i = 0; i < start; i++)
            {
                placeTexts[PlaceKey(frames[i].Place)] = dependent;
            }

            return placeTexts[PlaceKey(frames[0].Place)];
        }

        // A composite type's references in a written token's value, from its parser, once per token and type: the sites to
        // record, the aliases that stand for sub-values by where they start, and the type each sub-value reference must have.
        private CompositeInfo Composite(ObjectNode node, string? type)
        {
            if (type is not ("strokeStyle" or "border" or "transition" or "shadow" or "gradient" or "typography")
                || node.ValueMember is not { ValueKind: RawValueKind.Object or RawValueKind.Array })
            {
                return NoComposite;
            }

            if (composites.TryGetValue((node, type), out var known))
            {
                return known;
            }

            known = new CompositeInfo();
            if (node.ValueMember is { ValueKind: RawValueKind.Object or RawValueKind.Array } value)
            {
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

                if (!parsed)
                {
                    foreach (var reference in found)
                    {
                        var span = new TextSpan(value.ValueSpan.Start + reference.Start, reference.Length);
                        if (reference.IsReference)
                        {
                            known.Expected[span.Start] = reference.Type;
                        }

                        if (reference.Syntax == ValueReferenceSyntax.Curly)
                        {
                            if (TryReadString(node.Bytes(span), out var text) && AliasSyntax.Parse(text, out var path, out _) == CurlyReferenceKind.Reference)
                            {
                                var site = new ReferenceSite(span, path, reference.Pointer, ValueReferenceSyntax.Curly);
                                known.Sites.Add(site);
                                known.Curly[span.Start] = site;
                            }
                        }
                        else if (TryReadRefObject(node.Bytes(span), span.Start, out var inner, out var innerSpan) && PointerSite(inner, innerSpan, reference.Pointer) is { } site)
                        {
                            known.Sites.Add(site);
                        }
                    }
                }
            }

            composites[(node, type)] = known;
            return known;
        }

        /// <summary>What parsing one place as one typed kind gave, shared by every token whose value is that place.</summary>
        private sealed class TypedOutcome
        {
            public bool Parsed { get; set; }

            public object? Value { get; set; }

            public ValueParseError Error { get; set; }

            public bool UnreadableString { get; set; }

            public SiteFailure? Failure { get; set; }

            public PlaceCycle? Cycle { get; set; }

            public bool OverLimit { get; set; }

            // The finding's message, built once for every token that reports it.
            public string? Message { get; set; }
        }

        /// <summary>A place's text with its references substituted, or why it has none.</summary>
        private sealed class PlaceText
        {
            public ReadOnlyMemory<byte> Text { get; set; }

            public SiteFailure? Failure { get; set; }

            public PlaceCycle? Cycle { get; set; }

            public bool OverLimit { get; set; }

            // Matrix A19: the one item the text stands for as an array element, once worked out; null for several.
            public bool ItemRead { get; set; }

            public ReadOnlyMemory<byte>? Item { get; set; }
        }

        /// <summary>A loop of places that contain each other, and the reference in each holder's value that closes it.</summary>
        private sealed class PlaceCycle
        {
            public PlaceCycle(Dictionary<ObjectNode, ValueSite> sites, string message, ResolvedToken cause)
            {
                Sites = sites;
                Message = message;
                Cause = cause;
            }

            public Dictionary<ObjectNode, ValueSite> Sites { get; }

            public string Message { get; }

            public ResolvedToken Cause { get; }
        }

        private sealed class ExpandFrame
        {
            public ExpandFrame(ValueLocation place, ReadOnlyMemory<byte> source)
            {
                Place = place;
                Source = source;
            }

            public ValueLocation Place { get; }

            public ReadOnlyMemory<byte> Source { get; }

            public List<(int Start, int End, ValueSite Site, bool Element)> Replacements { get; } = [];

            public List<ReadOnlyMemory<byte>> Pieces { get; } = [];

            public int Next { get; set; }

            public int From { get; set; }
        }

        private sealed class CompositeInfo
        {
            public List<ReferenceSite> Sites { get; } = [];

            public Dictionary<int, ReferenceSite> Curly { get; } = [];

            public Dictionary<int, string?> Expected { get; } = [];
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
        private void RecordReferences(ResolvedToken token)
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

            token.References = Composite(node, token.Type).Sites;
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
            group.Path.Length == 0 ? "the document's root group" : $"the group '{Excerpt.Of(group.Path)}'";
    }
}
