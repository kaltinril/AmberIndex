namespace AmberIndex.Editor;

using System.Collections.Generic;
using System.Globalization;

/// <summary>The counts in the problems pane's heading.</summary>
internal static class ProblemSummary
{
    public static string Format(int errors, int warnings)
    {
        if (errors == 0 && warnings == 0)
        {
            return "No problems";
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

        return string.Join(", ", counts);
    }

    private static string Count(int count, string noun) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? string.Empty : "s");
}
