using System.Linq;
using AmberIndex.Editor.Shell;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>The palette's fuzzy match: a case-insensitive subsequence, ranked by word starts and runs.</summary>
public sealed class FuzzyMatcherTests
{
    [Fact]
    public void A_query_matches_only_when_its_letters_appear_in_order()
    {
        FuzzyMatcher.Score("sva", "Save as").ShouldNotBeNull();
        FuzzyMatcher.Score("SAVE", "save as").ShouldNotBeNull();
        FuzzyMatcher.Score("vsa", "Save as").ShouldBeNull();
        FuzzyMatcher.Score("savex", "Save as").ShouldBeNull();
    }

    [Fact]
    public void An_empty_query_matches_everything_equally()
    {
        FuzzyMatcher.Score(string.Empty, "Save").ShouldBe(0);
        FuzzyMatcher.Score(string.Empty, "Open").ShouldBe(0);
    }

    [Fact]
    public void Word_starts_beat_letters_inside_words()
    {
        // "sa" at the start of "Save as" beats the "s" and "a" inside "Close all windows".
        (FuzzyMatcher.Score("sa", "Save as")!.Value).ShouldBeGreaterThan(FuzzyMatcher.Score("sa", "Close all windows")!.Value);

        // The initials of a dotted path beat the same letters scattered inside one name.
        (FuzzyMatcher.Score("es", "Enemy.Speed")!.Value).ShouldBeGreaterThan(FuzzyMatcher.Score("es", "Nemesis")!.Value);
        (FuzzyMatcher.Score("cp", "Copy path")!.Value).ShouldBeGreaterThan(FuzzyMatcher.Score("cp", "Accept")!.Value);
    }

    [Fact]
    public void A_run_of_letters_beats_the_same_letters_spread_out()
    {
        (FuzzyMatcher.Score("pal", "Command palette")!.Value).ShouldBeGreaterThan(FuzzyMatcher.Score("pal", "Toggle problems panel")!.Value);
        (FuzzyMatcher.Score("speed", "Enemy.Speed")!.Value).ShouldBeGreaterThan(FuzzyMatcher.Score("speed", "Spread.Edge.Detail")!.Value);
    }

    [Fact]
    public void The_best_alignment_is_found_not_the_first()
    {
        // A greedy match would take the "s" of "Toggles"; the best one takes the word start "Save".
        FuzzyMatcher.Match("save", "Toggles: Save", out var positions).ShouldNotBeNull();
        positions.ShouldBe([9, 10, 11, 12]);
    }

    [Fact]
    public void Match_reports_the_positions_it_matched()
    {
        FuzzyMatcher.Match("es", "Enemy.Speed", out var positions).ShouldNotBeNull();
        positions.ShouldBe([0, 6]);
        FuzzyMatcher.Match("zz", "Enemy.Speed", out var none).ShouldBeNull();
        none.ShouldBeEmpty();
    }

    [Fact]
    public void Match_and_score_agree()
    {
        foreach (var (query, text) in new[] { ("sa", "Save as"), ("es", "Enemy.Speed"), ("tpp", "Toggle problems panel"), ("ec", "color.accent") })
        {
            FuzzyMatcher.Match(query, text, out _).ShouldBe(FuzzyMatcher.Score(query, text), query + " in " + text);
        }
    }

    [Fact]
    public void Ranking_puts_the_closest_titles_first()
    {
        string[] titles = ["Toggle problems panel", "Save", "Save as...", "Close", "Open...", "Command palette", "Copy path"];

        var ranked = titles
            .Select((title, index) => (title, index, score: FuzzyMatcher.Score("sa", title)))
            .Where(r => r.score is not null)
            .OrderByDescending(r => r.score)
            .ThenBy(r => r.title.Length)
            .Select(r => r.title)
            .ToList();

        ranked[0].ShouldBe("Save");
        ranked[1].ShouldBe("Save as...");
    }
}
