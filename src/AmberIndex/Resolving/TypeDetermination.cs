using AmberIndex.Reading;

namespace AmberIndex.Resolving;

/// <summary>The type rules that need no reference resolution (spec 5.2.2, 8, 9).</summary>
internal static class TypeDetermination
{
    /// <summary>Returns whether <paramref name="type"/> is a type the DTCG format defines (spec 8, 9); names are case-sensitive.</summary>
    public static bool IsDefined(string type) => type switch
    {
        "color" or "dimension" or "fontFamily" or "fontWeight" or "duration" or "cubicBezier" or "number"
            or "strokeStyle" or "border" or "transition" or "shadow" or "gradient" or "typography" => true,
        _ => false,
    };

    /// <summary>
    /// Returns the object whose <c>$type</c> types <paramref name="token"/> when its value is not a reference: the token
    /// itself when it has <c>$type</c>, else the nearest group above it that has one; null when none does. The nearest
    /// <c>$type</c> decides even when it is not a string (its <see cref="Member.Text"/> is null), and the token then has
    /// no type.
    /// </summary>
    /// <remarks>
    /// This is the whole rule for a token holding a literal value, and so for an edit that replaces the value. A
    /// whole-value reference takes its target's type before the group's (spec 5.2.2), which only
    /// <see cref="TokenResolver"/> knows. A group's <c>$extends</c> is not followed yet (F02.6).
    /// </remarks>
    public static ObjectNode? DeclaringNode(ObjectNode token)
    {
        for (var node = token; node is not null; node = node.Parent)
        {
            if (node.TypeMember is not null)
            {
                return node;
            }
        }

        return null;
    }
}
