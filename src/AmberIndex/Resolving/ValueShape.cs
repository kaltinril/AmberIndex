namespace AmberIndex.Resolving;

/// <summary>
/// The messages for a value written in the pre-2025.10 string form, which is not read yet (QA ruling S1 on PR #44; spec
/// 6.8, matrix A27). Every other value check is the typed parse (<see cref="TypedValues"/>), which replaced Phase 02's cheap
/// checks (T02.7.3) type by type.
/// </summary>
internal static class ValueShape
{
    /// <summary>
    /// Before the 2025.10 format <c>color</c>, <c>dimension</c> and <c>duration</c> were written as strings
    /// (<c>"#ff0000"</c>, <c>"16px"</c>, <c>"200ms"</c>). Until the LegacyValueForm reading is taken up, a warning the
    /// author can act on, and the token is kept raw; every string for these types gets it.
    /// </summary>
    /// <remarks>Messages never quote the value (<see cref="TokenError.Message"/>).</remarks>
    public static string OlderStringForm(string type) =>
        $"A {type} value must be an object (spec {Section(type)}); this one is a string, like the form used before the 2025.10 format (spec 6.8), which is not read yet, so the token is kept as written.";

    /// <summary>The same for a composite whose sub-value (a color, dimension or duration) is written in that string form.</summary>
    public static string OlderStringFormInside(string type) =>
        $"A {type} value holds a sub-value written as a string, like the form used before the 2025.10 format (spec 6.8), which is not read yet, so the token is kept as written.";

    private static string Section(string type) => type switch
    {
        "color" => "8.1",
        "dimension" => "8.2",
        _ => "8.5",
    };
}
