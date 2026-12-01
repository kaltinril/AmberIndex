namespace AmberIndex.Resolving;

/// <summary>
/// The message for a <c>color</c>, <c>dimension</c> or <c>duration</c> written as a string that is not the pre-2025.10
/// string form either (spec 6.8, matrix A27), which keeps the token raw with a warning. The older form itself is read
/// (<see cref="TypedValues"/>, T10.10.1).
/// </summary>
internal static class ValueShape
{
    /// <summary>Returns the message; it never quotes the value (<see cref="TokenError.Message"/>).</summary>
    public static string UnreadableString(string type) =>
        $"A {type} value must be an object (spec {Section(type)}); this one is a string, and not one of the forms used before the 2025.10 format (spec 6.8) either, so it is not read and the token is kept as written.";

    private static string Section(string type) => type switch
    {
        "color" => "8.1",
        "dimension" => "8.2",
        _ => "8.5",
    };
}
