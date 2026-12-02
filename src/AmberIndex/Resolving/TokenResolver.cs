using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>The tokens of resolved layers, in listing order, and the problems resolution found.</summary>
internal sealed class ResolvedTokens
{
    private readonly EffectiveGroup? root;

    internal ResolvedTokens(EffectiveGroup? root, List<ResolvedToken> tokens, TokenError[][] layerErrors, IReadOnlyList<ValueSite> sites)
    {
        this.root = root;
        Tokens = tokens;
        LayerErrors = layerErrors;
        Sites = sites;
        var all = new List<TokenError>();
        foreach (var errors in layerErrors)
        {
            all.AddRange(errors);
        }

        Errors = all.AsReadOnly();
    }

    /// <summary>Gets every token of the merged view, written and inherited, in listing order (matrix A24).</summary>
    public IReadOnlyList<ResolvedToken> Tokens { get; }

    /// <summary>
    /// Gets every reference written inside a value that resolution followed, each once: a <c>{"$ref"}</c> object anywhere
    /// in any token's value, and an alias where a composite lets one stand. Each one's <c>Location</c> is the place its walk
    /// ended in, whose holder its token depends on; null when it resolved to nothing.
    /// </summary>
    internal IReadOnlyList<ValueSite> Sites { get; }

    /// <summary>Gets the problems resolution found, layer by layer, each in source order; load errors are not repeated.</summary>
    public IReadOnlyList<TokenError> Errors { get; }

    /// <summary>Gets each layer's findings, in source order, positioned in that layer's text.</summary>
    internal TokenError[][] LayerErrors { get; }

    /// <summary>Gets the document's root group in the merged view; null when the document could not be read.</summary>
    internal EffectiveGroup? Root => root;

    internal bool TryGet(string path, out ResolvedToken token)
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
internal static partial class TokenResolver
{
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
        IReadOnlyList<ValueSite> sites = [];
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

            var walker = new Walker(new ResolvedTokens(top, tokens, [], []), errors, merge, length, chainLimits);
            foreach (var token in tokens)
            {
                if (token.Visit != VisitState.Finished)
                {
                    walker.Walk(token);
                }
            }

            sites = walker.Sites();
        }

        return new ResolvedTokens(top, tokens, errors.ToErrors(), sites);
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

    private sealed partial class Walker
    {
        private const string MissingLocation = "This $ref points at a location that does not exist (spec 7.4.5).";
        private const string NotToken = "This $ref points at a group, a property or other data, not a token or a place in a token's value (spec 7.1.2).";
        private const string External = "This $ref names another file or a URL; only same-document pointers (#/...) are read, and nothing is ever opened (spec 7.4.1).";
        private const string BadPointer = "This $ref is not a valid JSON Pointer: it must start with #/, and ~ may only be followed by 0 or 1 (RFC 6901; spec 7.1.2).";
        private const string BadAlias = "This value is written in braces but is not a valid alias: a dot path of token names, with no empty name, no brace inside, and no name starting with $ except a final $root (spec 7.4.5).";
        private const string NoType = "No type can be determined for this token: it has no $type, its value names no token whose type it takes, and no group above it has a $type (spec 5.2.2). A type is never guessed from the value.";
        private const string NullValue = "A $value of null fits no token type; spec 8 and 9 define none that allows it.";
        private const string NotANumber = "This token is a number token, but its value is not a JSON number (spec 8.7).";
        private const string OutOfRange = "This number has no finite double value; its text is kept as written (spec 8.7).";
        private const string ChainTooLong = "This token's chain of references is longer than TokenLoadOptions.MaxAliasChainLength allows (1,024 links by default), so it has no value; raise the option to resolve it.";
        private const string SubstitutionLimit = "The values this value's {\"$ref\"} objects stand for are larger than the file allows to be substituted (a limit against one large value copied into many tokens), so the token has no value.";
        private const string UnknownTypeMessage = "This token's type is not one the DTCG format defines (spec 8), so other tools may reject the file; the token is kept as raw JSON.";

        // Findings at inherited tokens build those tokens' paths, so the characters they build are limited: a fixed allowance
        // plus this many per byte of the file.
        private const long PathCharactersAllowance = 1_048_576;
        private const long PathCharactersPerByte = 64;

        // Read-only, as every list of sites is: the lists are shared and cached, so they are never changed once built.
        private static readonly IReadOnlyList<ValueSite> NoSites = [];
        private static readonly CompositeInfo NoComposite = new();

        private readonly ResolvedTokens resolved;
        private readonly LayerErrors errors;
        private readonly ExtendsMerge merge;
        private readonly List<Resolvable> stack = [];
        private long pathCharacters;

        // The bytes substituting {"$ref"} objects inside typed values may copy in one resolve, limited like path text.
        private long substitutionBytes;

        // The memos below make each piece of work happen once per resolve. A long key "by where it starts" is
        // Key(layer, start): a layer and the offset where the text starts.

        // Each {"$ref"} object written in a value, as a site (null where the object is no site), by where it starts (RefSitesIn).
        private readonly Dictionary<long, ValueSite?> refSites = [];

        // Each composite alias standing for a sub-value, as a site, by where it starts (AliasSite).
        private readonly Dictionary<long, ValueSite> aliasSites = [];

        // Each object or array a pointer steps into, read once, by where it starts (TryStep).
        private readonly Dictionary<long, ContainerIndex> containers = [];

        // The {"$ref"} sites in each written token's value, in source order (RefSitesIn).
        private readonly Dictionary<ObjectNode, IReadOnlyList<ValueSite>> ownSites = [];

        // The {"$ref"} sites inside each place, by where the place starts (SitesIn).
        private readonly Dictionary<long, IReadOnlyList<ValueSite>> placeSites = [];

        // The sites a typed value substitutes inside each place, composite aliases included, by where it starts (ExpansionSitesIn).
        private readonly Dictionary<long, IReadOnlyList<ValueSite>> expansionSites = [];

        // The places whose site closure a token has already waited on, never walked again (AdvanceFinishing).
        private readonly HashSet<long> settledPlaces = [];

        // Each written token's own sites, composite aliases included, per holder type (OwnSites).
        private readonly Dictionary<(ObjectNode Node, string? Type), IReadOnlyList<ValueSite>> ownSiteLists = [];

        // Each written token's composite references, per type (Composite).
        private readonly Dictionary<(ObjectNode Node, string? Type), CompositeInfo> composites = [];

        // Each place's text with its references substituted, by where it starts (Expand).
        private readonly Dictionary<long, PlaceText> placeTexts = [];

        // The typed parse of each place, by where it starts and kind (Outcome).
        private readonly Dictionary<(long Place, TokenValueKind Kind), TypedOutcome> typedOutcomes = [];

        // Messages that quote text from a file, by where that text starts and the kind: inherited copies of a token share
        // its defining text, so they share the message (Cached).
        private readonly Dictionary<long, string> messages = [];

        // The missing-type message of each group, built once for every token under it (SetGroupType).
        private readonly Dictionary<ObjectNode, string> groupTypeMessages = [];

        // Each layer's TokenLoadOptions.MaxAliasChainLength, by layer index.
        private readonly int[] chainLimits;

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
                if (top.Visit == VisitState.Finishing)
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

                if (need.Visit is VisitState.Locating or VisitState.Finishing)
                {
                    FinishCycle(need.WalkIndex);
                }
                else
                {
                    Push(need, top.NeedFinished);
                }
            }
        }

        // Every site the walk met, each once: the dependency edges inside values (ResolvedTokens.Sites). A document with
        // no reference inside a value has none, and costs one empty list.
        public List<ValueSite> Sites()
        {
            var sites = new List<ValueSite>(refSites.Count + aliasSites.Count);
            foreach (var site in refSites.Values)
            {
                if (site is not null)
                {
                    sites.Add(site);
                }
            }

            sites.AddRange(aliasSites.Values);
            return sites;
        }

        // A site is done once located. A token broken while locating has nothing left to wait for; a located one is finished
        // now when its walk asked for that, else later.
        private void LocatingDone(Resolvable node)
        {
            if (node is not ResolvedToken token)
            {
                stack.RemoveAt(stack.Count - 1);
                node.Visit = VisitState.Finished;
                return;
            }

            if (token.Location is null)
            {
                stack.RemoveAt(stack.Count - 1);
                Finish(token);
            }
            else if (token.WantsFinish)
            {
                token.Visit = VisitState.Finishing;
                token.OwnSites = OwnSites(token);
            }
            else
            {
                stack.RemoveAt(stack.Count - 1);
                token.Visit = VisitState.Located;
            }
        }

        private void Push(Resolvable node, bool finish)
        {
            node.WalkIndex = stack.Count;
            stack.Add(node);
            if (node is ResolvedToken { Visit: VisitState.Located } located)
            {
                located.Visit = VisitState.Finishing;
                located.OwnSites = OwnSites(located);
                return;
            }

            node.Visit = VisitState.Locating;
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
                if (target.Visit != VisitState.Finished)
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
                if (site.Visit != VisitState.Finished)
                {
                    token.Need = site;
                    token.NeedFinished = false;
                    return site;
                }

                token.OwnSiteIndex++;
            }

            // A typed value needs every reference it will substitute resolved first: the sites in its place, and in the places
            // those stand for, transitively. A place whose closure another token has waited on is settled for good, so it is
            // never walked again; the queue and the places seen are dropped once the token is through.
            if (token.SiteQueue is null && !token.IsBroken && IsTyped(token) && token.Location is { Kind: RawValueKind.Object or RawValueKind.Array } here
                && !settledPlaces.Contains(PlaceKey(here)))
            {
                token.SiteQueue = new List<ValueSite>(ExpansionSitesIn(here.Holder, here.Span));
                token.SeenPlaces = [PlaceKey(here)];
            }

            // The queue grows while the token works through it; NoSites once it is through.
            if (token.SiteQueue is List<ValueSite> queue)
            {
                while (token.SiteIndex < queue.Count)
                {
                    var site = queue[token.SiteIndex];
                    if (site.Visit != VisitState.Finished)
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
        // value is not a whole-value reference, is an official type other than number.
        private static bool IsTyped(ResolvedToken token) =>
            !token.IsWholeReference && TypedValues.KindOf(HolderType(token)) is not null;

        // A token's type as a holder of a literal value: its own $type, else its nearest group's, known before the token is
        // resolved (a walk only steps into a literal).
        private static string? HolderType(ResolvedToken token) =>
            token.Node.TypeMember is { } own ? own.Text : token.NearestGroupType()?.Member.Text;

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

        private static bool Satisfied(Resolvable need) => need is ResolvedToken ? need.Visit >= VisitState.Located : need.Visit == VisitState.Finished;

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
                node.Visit = VisitState.Finished;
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
            token.Visit = VisitState.Finished;

            // Spec 6.7.4: a {"$ref"} written in the token's own value that is part of a cycle leaves it without a value.
            if (!token.IsBroken && token.OwnSites is { } sites)
            {
                for (var i = 0; i < sites.Count; i++)
                {
                    var site = sites[i];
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

        private static void Break(ResolvedToken token, ResolvedToken cause)
        {
            token.IsBroken = true;
            token.BrokenBy ??= cause;
        }
    }
}
