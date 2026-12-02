// Reference sites: a token's own whole-value reference, the {"$ref"} objects and composite aliases written inside its
// value, and the references a rename or "used by" needs.
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Internal;
using AmberIndex.Internal.Values;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

internal static partial class TokenResolver
{
    private sealed partial class Walker
    {
        // The {"$ref"} objects written inside a token's value, in source order, read once per defining token, with the aliases
        // its composite type lets stand for a sub-value (matrix A18), so a loop through one makes its holder circular. One
        // list per written token and type, shared by its inherited copies. The value's own root, when it is a {"$ref"}
        // object, is the token's whole-value reference, not a site inside it.
        private IReadOnlyList<ValueSite> OwnSites(ResolvedToken token)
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
            var merged = new List<ValueSite>(sites);
            foreach (var reference in aliases.Values)
            {
                merged.Add(AliasSite(reference, token));
            }

            merged.Sort((a, b) => a.ReferenceAt.CompareTo(b.ReferenceAt));
            ownSiteLists[(token.Node, type)] = merged;
            return merged;
        }

        // Every reference a typed value substitutes inside one place of a holder's value: its {"$ref"} objects and the aliases
        // its composite type lets stand there. One list per place, shared.
        private IReadOnlyList<ValueSite> ExpansionSitesIn(ResolvedToken holder, TextSpan span)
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
        // (in source order) and listed once per place.
        private IReadOnlyList<ValueSite> SitesIn(ResolvedToken holder, TextSpan span)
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

            if (end == low)
            {
                known = NoSites;
            }
            else
            {
                var range = new List<ValueSite>(end - low);
                for (var k = low; k < end; k++)
                {
                    range.Add(all[k]);
                }

                known = range;
            }

            placeSites[key] = known;
            return known;
        }

        private IReadOnlyList<ValueSite> RefSitesIn(ResolvedToken token)
        {
            var node = token.Node;

            // A scalar value holds no object, so no site: the shared empty list, with nothing allocated or cached for it.
            if (node.ValueMember is not { ValueKind: RawValueKind.Object or RawValueKind.Array } value)
            {
                return NoSites;
            }

            if (ownSites.TryGetValue(node, out var known))
            {
                return known;
            }

            var sites = new List<ValueSite>();
            ownSites[node] = sites;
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

        // Every reference written in the value, recorded with its span for renames and "used by". A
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
    }
}
