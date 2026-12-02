// Composite info: the references a composite type's parser finds in a written token's value, once per token and type.
using System.Collections.Generic;
using AmberIndex.Internal.Values;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

internal static partial class TokenResolver
{
    private sealed partial class Walker
    {
        // A composite type's references in a written token's value, from its parser, once per token and type: the sites to
        // record, the aliases that stand for sub-values by where they start, and the type each sub-value reference must have.
        private CompositeInfo Composite(ObjectNode node, string? type)
        {
            if (type is not ("strokeStyle" or "border" or "transition" or "shadow" or "gradient" or "typography")
                || node.ValueMember is not { ValueKind: RawValueKind.Object or RawValueKind.Array } value)
            {
                return NoComposite;
            }

            if (composites.TryGetValue((node, type), out var known))
            {
                return known;
            }

            known = new CompositeInfo();
            var raw = node.RawValue!.Value;
            IReadOnlyList<ValueReference> found;
            var parsed = type switch
            {
                "strokeStyle" => TokenValueParsers.TryParseStrokeStyle(raw, out _, out _, out found),
                "border" => TokenValueParsers.TryParseBorder(raw, out _, out _, out found),
                "transition" => TokenValueParsers.TryParseTransition(raw, out _, out _, out found),
                "shadow" => TokenValueParsers.TryParseShadow(raw, out _, out _, out found),
                "gradient" => TokenValueParsers.TryParseGradient(raw, out _, out _, out found),

                // typography: the guard above admits no other type.
                _ => TokenValueParsers.TryParseTypography(raw, out _, out _, out found),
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

            composites[(node, type)] = known;
            return known;
        }

        private sealed class CompositeInfo
        {
            public List<ReferenceSite> Sites { get; } = [];

            public Dictionary<int, ReferenceSite> Curly { get; } = [];

            public Dictionary<int, string?> Expected { get; } = [];
        }
    }
}
