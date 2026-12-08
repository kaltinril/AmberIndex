// Value checks and typed expansion: a number's and a typed value's check, each reference written inside a typed value
// substituted first, and the cycles that substitution can close.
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

internal static partial class TokenResolver
{
    private sealed partial class Walker
    {
        // Spec 8, 8.7: a number token's value must be a JSON number, read with the internal parser (D-08; a lexeme with no
        // finite double is out of range, matrix A30); no official type allows null (matrix A22). Every other official type
        // is parsed in full (CheckTyped). A whole-value reference has its target's value, already checked there.
        private void CheckValue(ResolvedToken token)
        {
            if (token.IsWholeReference && token.Target is { } target)
            {
                token.Kind = target.Kind;
                token.Number = target.Number;
                token.Single = target.Single;
                token.Typed = target.Typed;
                token.KeptRaw = target.KeptRaw;
                return;
            }

            var location = token.Location!;
            var at = location.Holder == token ? location.Span.Start : token.ReferenceAt;
            if (token.Type != TypedValues.NumberType)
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

            var lexeme = location.Holder.Node.Bytes(location.Span);
            if (!JsonNumber.TryParseDouble(lexeme, out var number))
            {
                Break(token, token);
                Report(TokenErrorKind.NumberOutOfRange, at, token, OutOfRange);
                return;
            }

            token.Kind = TokenValueKind.Number;
            token.Number = number;
            token.Single = JsonNumber.SingleOf(lexeme, number);
        }

        // A type with a typed value is parsed in full, with each reference written inside the value ({"$ref"} objects, and
        // the aliases a composite lets stand for a sub-value) substituted first (spec 7.3, 9). A shape problem is an error
        // and the token has no value; a unit or color space a later spec may add, and a JSON string for a color, dimension
        // or duration that is not the pre-2025.10 string form, is a Violation and the token keeps its raw value. That older
        // form, at the top or as a composite's sub-value, is read with a LegacyValueForm Violation (matrix A27). A value
        // that contains itself once substituted is circular (spec 6.7.4). Each place is parsed once per kind and the
        // outcome shared by every token whose value it is.
        private void CheckTyped(ResolvedToken token, ValueLocation location, int at, TokenValueKind kind)
        {
            var type = token.Type!;
            var outcome = Outcome(location, kind, type);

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
                    errors.AddViolation(token.Layer, TokenErrorKind.TypeMismatch, at, token, outcome.Message ??= TypedValues.UnreadableString(type));
                }

                return;
            }

            if (outcome.Parsed)
            {
                token.Kind = kind;
                token.Typed = outcome.Value;

                // A bad hex fallback, which is never used, a member a composite does not define (spec 9.2) or the
                // pre-2025.10 string form (spec 6.8): the value stands, with a Violation. A "#rrggbb" or "#rrggbbaa" color
                // is the form TokenColorForm.Hex writes, reported only under Strict.
                if ((error is ValueParseError.InvalidHex or ValueParseError.UnknownMember or ValueParseError.LegacyStringForm
                    || (error == ValueParseError.HexString && errors.IsStrict(token.Layer))) && MayName(token))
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
                // contains itself, which is circular whatever else is wrong.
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
        // is being expanded contains itself (spec 6.7.4). Bytes copied are limited per resolve.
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
                        && site is { Visit: VisitState.Finished })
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
        // a whole-value alias; null for any other target. The parse is the place's own, shared with its token.
        private ReadOnlyMemory<byte>? CurrentForm(ValueSite site, ValueLocation target)
        {
            if (!site.IsAlias || target.Kind != RawValueKind.String || target.Holder.Type is not { } type
                || TypedValues.KindOf(type) is not { } kind || kind is not (TokenValueKind.Dimension or TokenValueKind.Duration or TokenValueKind.Color))
            {
                return null;
            }

            var outcome = Outcome(target, kind, type);
            var node = !outcome.Parsed || outcome.Error is not (ValueParseError.LegacyStringForm or ValueParseError.HexString) ? null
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

        // Parses a place as a typed kind once, the outcome shared by every token whose value it is.
        private TypedOutcome Outcome(ValueLocation location, TokenValueKind kind, string type)
        {
            var key = (PlaceKey(location), kind);
            if (!typedOutcomes.TryGetValue(key, out var outcome))
            {
                outcome = ParseTyped(location, kind, type);
                typedOutcomes[key] = outcome;
            }

            return outcome;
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
    }
}
