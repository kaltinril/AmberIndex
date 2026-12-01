using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace AmberIndex.Generators;

/// <summary>The member order both mapping generators share (plan/done/phase-05-appendix/mapping-rules.md, Member selection).</summary>
internal static class MappingMembers
{
    /// <summary>
    /// Returns a type's public instance members that are not compiler-made, base type members first, each in declaration
    /// order. A property and its overrides are one member of the object (read and written through the most derived
    /// override), listed once, in the place of the declaration that started the chain: as the most derived override that
    /// declares every accessor the property has (so its attributes apply), else as that declaration itself, whose
    /// accessors an override of one accessor alone leaves in place.
    /// </summary>
    public static IEnumerable<ISymbol> Ordered(INamedTypeSymbol type)
    {
        var chain = new List<INamedTypeSymbol>();
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
        {
            chain.Insert(0, current);
        }

        // Each chain's first declaration, mapped to the property that stands for it; the chain runs from the base, so a
        // later full override replaces an earlier one.
        var standIns = new Dictionary<ISymbol, IPropertySymbol>(SymbolEqualityComparer.Default);
        foreach (var declaring in chain)
        {
            foreach (var member in declaring.GetMembers())
            {
                if (member is not IPropertySymbol { IsOverride: true } property || property.OverriddenProperty is null)
                {
                    continue;
                }

                var root = property.OverriddenProperty;
                while (root.OverriddenProperty is not null)
                {
                    root = root.OverriddenProperty;
                }

                var current = standIns.TryGetValue(root.OriginalDefinition, out var standIn) ? standIn : root;
                if ((current.GetMethod is null || property.GetMethod is not null) && (current.SetMethod is null || property.SetMethod is not null))
                {
                    standIns[root.OriginalDefinition] = property;
                }
            }
        }

        foreach (var declaring in chain)
        {
            foreach (var member in declaring.GetMembers())
            {
                if (member.IsStatic || member.DeclaredAccessibility != Accessibility.Public || member.IsImplicitlyDeclared)
                {
                    continue;
                }

                if (member is IPropertySymbol { IsOverride: true, OverriddenProperty: not null })
                {
                    // Listed where the declaration it overrides is.
                    continue;
                }

                yield return standIns.TryGetValue(member.OriginalDefinition, out var standIn) ? standIn : member;
            }
        }
    }
}
