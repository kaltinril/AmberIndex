using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace AmberIndex.Generators;

/// <summary>The naming rules both mapping generators share (plan/done/phase-05-appendix/mapping-rules.md, Names).</summary>
internal static class MappingNames
{
    /// <summary>Returns the context's naming policy: 0 as declared, 1 camelCase, 2 kebab-case, 3 snake_case.</summary>
    public static int Policy(INamedTypeSymbol context)
    {
        var attribute = context.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "AmberIndex.Mapping.TokenNamingAttribute");
        return attribute is { ConstructorArguments.Length: 1 } && attribute.ConstructorArguments[0].Value is int policy ? policy : 0;
    }

    /// <summary>Applies a naming policy to a member name.</summary>
    public static string Apply(int policy, string name) => policy switch
    {
        1 => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1),
        2 => Words(name, '-'),
        3 => Words(name, '_'),
        _ => name,
    };

    /// <summary>Whether DTCG allows the name (spec 5.1.1): not empty, no leading <c>$</c>, no <c>{</c>, <c>}</c> or <c>.</c>.</summary>
    public static bool IsValid(string name) => name.Length > 0 && name[0] != '$' && name.IndexOfAny(['{', '}', '.']) < 0;

    // JumpHeight to jump-height; an acronym stays one word (UIScale to ui-scale).
    private static string Words(string name, char separator)
    {
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]) && char.IsUpper(name[i - 1]))))
            {
                text.Append(separator);
            }

            text.Append(char.ToLowerInvariant(c));
        }

        return text.ToString();
    }
}
