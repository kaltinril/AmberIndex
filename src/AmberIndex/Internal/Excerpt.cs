using System.Globalization;

namespace AmberIndex.Internal;

/// <summary>
/// The text a <see cref="TokenError.Message"/> quotes from a file or an edit's argument (a name, path, alias or pointer),
/// cut to its start and its length when long, so a message stays short however long the text it names (T13.5.1). The
/// full text is in the file at the error's position.
/// </summary>
internal static class Excerpt
{
    /// <summary>The longest text quoted whole.</summary>
    public const int Limit = 80;

    private const int Kept = 64;

    /// <summary>
    /// Returns <paramref name="text"/> (empty for null, as interpolation writes it), or its first characters, an ellipsis
    /// and its length when it is longer than <see cref="Limit"/>.
    /// </summary>
    public static string Of(string? text)
    {
        if (text is null || text.Length <= Limit)
        {
            return text ?? string.Empty;
        }

        // Never end the excerpt between the halves of a surrogate pair.
        var kept = char.IsHighSurrogate(text[Kept - 1]) ? Kept - 1 : Kept;
        return text.Substring(0, kept) + "... (" + text.Length.ToString(CultureInfo.InvariantCulture) + " characters)";
    }
}
