namespace AmberIndex.Editor;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

/// <summary>
/// The icon of a token's type (<c>Type.number</c>, <c>Type.shadow</c>, ... in <c>Themes/Icons.axaml</c>), or the plain
/// token icon for a type with none (an unofficial type, or none).
/// </summary>
public static class TypeIcons
{
    /// <summary>Gets the converter from a type name to its icon geometry.</summary>
    public static IValueConverter Converter { get; } = new FuncValueConverter<string?, Geometry?>(For);

    /// <summary>Returns the icon geometry for a type, from the application's resources.</summary>
    public static Geometry? For(string? type)
    {
        var resources = Application.Current;
        if (resources is null)
        {
            return null;
        }

        return (type is not null && resources.TryFindResource("Type." + type, out var icon) ? icon : resources.FindResource("Icon.Token")) as Geometry;
    }
}
