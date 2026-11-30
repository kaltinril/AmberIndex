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
}
