using System.Linq;
using System.Text;
using AmberIndex.Resolving;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The change diff stays linear on hostile input (QA on the release candidate, security finding): every token resolving
/// to one place shares its value, so many aliases of one large value cost one full comparison of it, not one each (8,000
/// aliases of an 8,000-stop gradient took 40 s on a whitespace-only reload). Counted in comparisons, never in time; the
/// guard only stops a hang.
/// </summary>
public sealed class ChangeDiffWorkTests
{
    private const int GuardSeconds = 60;
    private const int Stops = 2000;
    private const int Aliases = 2000;

    private const string Stop = "{\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 0]}, \"position\": 0.5}";
    private const string Changed = "{\"color\": {\"colorSpace\": \"srgb\", \"components\": [0, 0, 1]}, \"position\": 0.5}";

    [Theory]
    [InlineData("gradient")]
    [InlineData("x-stops")]
    public void Many_aliases_of_one_large_value_compare_it_once(string type)
    {
        var (changes, comparisons) = Diff(File(type, ",", Stop), File(type, ", ", Stop));

        changes.ShouldBe(0);
        comparisons.ShouldBe(1);
    }

    [Theory]
    [InlineData("gradient")]
    [InlineData("x-stops")]
    public void Many_aliases_of_one_changed_large_value_compare_it_once(string type)
    {
        var (changes, comparisons) = Diff(File(type, ",", Stop), File(type, ",", Changed));

        changes.ShouldBe(Aliases + 1);
        comparisons.ShouldBe(1);
    }

    private static (int Changes, int Comparisons) Diff(string before, string after)
    {
        var old = TokenResolver.Resolve(TokenDocument.Load(before));
        var next = TokenResolver.Resolve(TokenDocument.Load(after));
        old.Errors.Where(e => e.Severity == TokenErrorSeverity.Error).ShouldBeEmpty();
        var same = new SnapshotDiff.SameValues();
        var changes = Guard.Within(GuardSeconds, () => SnapshotDiff.Compute(old.Root, next.Root, same));
        return (changes.Count, same.FullComparisons);
    }

    // A large value, its last stop as given, and many tokens aliasing it.
    private static string File(string type, string separator, string last)
    {
        var json = new StringBuilder("{\"g\": {\"$type\": \"").Append(type).Append("\", \"$value\": [");
        for (var i = 0; i < Stops; i++)
        {
            json.Append(i == 0 ? "" : separator).Append(i == Stops - 1 ? last : Stop);
        }

        json.Append("]}");
        for (var i = 0; i < Aliases; i++)
        {
            json.Append(", \"a").Append(i).Append("\": {\"$value\": \"{g}\"}");
        }

        return json.Append('}').ToString();
    }
}
