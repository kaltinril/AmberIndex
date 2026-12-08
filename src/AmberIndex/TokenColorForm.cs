namespace AmberIndex;

/// <summary>How <see cref="TokenDocument.SetValue(string, TokenColor, TokenColorForm)"/> and <see cref="TokenDocumentBuilder"/> write a <c>color</c>.</summary>
public enum TokenColorForm
{
    /// <summary>The DTCG 2025.10 object: <c>{"colorSpace": "srgb", "components": [1, 0, 0]}</c> (Color Module 4.1).</summary>
    Object,

    /// <summary>
    /// A hex string, <c>"#rrggbb"</c>, or <c>"#rrggbbaa"</c> when the alpha is below 1: easier to read and edit by hand, but
    /// not the 2025.10 form, so a document loaded with <see cref="TokenLoadOptions.Strict"/> reports one it reads as
    /// <see cref="TokenErrorKind.LegacyValueForm"/> and refuses an edit that would make a token one. Written only for an <c>srgb</c> color whose components and alpha are
    /// each a byte over 255 and whose <see cref="TokenColor.Hex"/> is null or names the same color; any other color is
    /// written as <see cref="Object"/>, so nothing is lost.
    /// </summary>
    Hex,
}
