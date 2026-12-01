namespace AmberIndex.Editor;

using System;

/// <summary>Which rows of a long list are drawn: only a page of them, so the cost of a frame does not grow with the file.</summary>
internal static class RowWindow
{
    /// <summary>Returns the first row to draw, kept so the page never runs past the end of the list.</summary>
    public static int Clamp(int first, int rowCount, int pageSize) => Math.Max(0, Math.Min(first, rowCount - pageSize));

    /// <summary>Returns the first row to draw so that row <paramref name="index"/> is on the page, moving it as little as possible.</summary>
    public static int ScrollIntoView(int first, int index, int rowCount, int pageSize)
    {
        if (index >= 0 && index < first)
        {
            first = index;
        }
        else if (index >= first + pageSize)
        {
            first = index - pageSize + 1;
        }

        return Clamp(first, rowCount, pageSize);
    }
}
