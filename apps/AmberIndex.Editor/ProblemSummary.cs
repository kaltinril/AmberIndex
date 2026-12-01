namespace AmberIndex.Editor;

using System.Collections.Generic;
using System.Globalization;

/// <summary>The counts beside the problems pane's title.</summary>
internal static class ProblemSummary
{
    public static string Format(int errors, int warnings)
    {
        if (errors == 0 && warnings == 0)
        {
            return "none";
        }

        var counts = new List<string>(2);
        if (errors > 0)
        {
            counts.Add(Count(errors, "error"));
        }

        if (warnings > 0)
        {
            counts.Add(Count(warnings, "warning"));
        }

        return string.Join(", ", counts) + "   click one to select its token";
    }

    private static string Count(int count, string noun) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? string.Empty : "s");
}
