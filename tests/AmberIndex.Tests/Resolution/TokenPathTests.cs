using System;
using System.Collections.Generic;
using AmberIndex.Reading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Resolution;

/// <summary>
/// TokenPath parsing, name rules and equality (object model section 3; spec 5.1, 5.1.1, 6.2, 6.7.2;
/// conformance matrix A15, A16). Error expectations are PathSyntaxError member names, because the enum
/// is internal and cannot appear in a public test method signature.
/// </summary>
public sealed class TokenPathTests
{
    [Theory]
    [InlineData("font-size", "font-size")]
    [InlineData("color.accent", "color", "accent")]
    [InlineData("color.accent.$root", "color", "accent", "$root")]
    [InlineData("$root", "$root")]
    [InlineData("brand colors.primary", "brand colors", "primary")]
    [InlineData(" colors . color ", " colors ", " color ")]
    [InlineData("opacity.50%", "opacity", "50%")]
    [InlineData("a/b.c~d", "a/b", "c~d")]
    [InlineData("Größe.café", "Größe", "café")]
    [InlineData("色.青", "色", "青")]
    [InlineData("\U0001F3A8.primary", "\U0001F3A8", "primary")]
    public void Valid_dot_path_parses_into_its_segments_without_trimming(string dotted, params string[] expected)
    {
        TokenPath.TryParse(dotted, out var path).ShouldBeTrue();

        path.Text.ShouldBe(dotted);
        path.ToString().ShouldBe(dotted);
        path.GetSegments().ShouldBe(expected);
        SpanSegments(path).ShouldBe(expected);
    }

    [Theory]
    [InlineData("", "Empty")]
    [InlineData(".", "EmptySegment")]
    [InlineData("a..b", "EmptySegment")]
    [InlineData(".a", "EmptySegment")]
    [InlineData("a.", "EmptySegment")]
    [InlineData("$foo", "LeadingDollar")]
    [InlineData("a.$value", "LeadingDollar")]
    [InlineData("a.$type", "LeadingDollar")]
    [InlineData("a.$Root", "LeadingDollar")]
    [InlineData("a.$rootx", "LeadingDollar")]
    [InlineData("a.$root.b", "MisplacedRoot")]
    [InlineData("$root.a", "MisplacedRoot")]
    [InlineData("a{b", "InvalidCharacter")]
    [InlineData("a}b.c", "InvalidCharacter")]
    [InlineData("{a}", "InvalidCharacter")]
    [InlineData("{a.b}", "InvalidCharacter")]
    public void Invalid_dot_path_is_rejected_with_its_reason(string dotted, string expectedError)
    {
        TokenPath.TryParse(dotted, out var path, out var error).ShouldBeFalse();

        error.ToString().ShouldBe(expectedError);
        path.ShouldBe(default(TokenPath));
        TokenPath.TryParse(dotted, out _).ShouldBeFalse();
    }

    [Fact]
    public void Valid_dot_path_reports_no_error()
    {
        TokenPath.TryParse("a.b", out _, out var error).ShouldBeTrue();

        error.ShouldBe(PathSyntaxError.None);
    }

    [Theory]
    [InlineData("{a.b}", "a.b")]
    [InlineData("{brand colors.primary}", "brand colors.primary")]
    [InlineData("{color.accent.$root}", "color.accent.$root")]
    [InlineData("{color.accent}", "color.accent")]
    [InlineData("{ colors . color }", " colors . color ")]
    [InlineData("{色.青}", "色.青")]
    public void Alias_text_parses_to_the_path_inside_the_braces(string alias, string expected)
    {
        TokenPath.TryParseAlias(alias, out var path).ShouldBeTrue();

        path.Text.ShouldBe(expected);
        TokenPath.TryParse(expected, out var dotted).ShouldBeTrue();
        path.ShouldBe(dotted);
    }

    [Theory]
    [InlineData("a.b")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{a..b}")]
    [InlineData("{.a}")]
    [InlineData("{a.}")]
    [InlineData(" {a}")]
    [InlineData("{a} ")]
    [InlineData("{{a}}")]
    [InlineData("{a}{b}")]
    [InlineData("{a.b}px")]
    [InlineData("use {x} here")]
    public void Alias_parse_fails_for_anything_but_a_valid_whole_string_reference(string text)
    {
        TokenPath.TryParseAlias(text, out var path).ShouldBeFalse();

        path.ShouldBe(default(TokenPath));
    }

    [Fact]
    public void TryCreate_checks_only_the_first_count_segments()
    {
        var segments = new[] { "colors", "blue", "$value", "x.y" };

        TokenPath.TryCreate(segments, 2, out var path, out var error).ShouldBeTrue();

        path.Text.ShouldBe("colors.blue");
        error.ShouldBe(PathSyntaxError.None);
        TokenPath.TryCreate(segments, 3, out _, out var third).ShouldBeFalse();
        third.ShouldBe(PathSyntaxError.LeadingDollar);
    }

    [Theory]
    [InlineData(1, "a")]
    [InlineData(2, "a.b c")]
    public void TryCreate_joins_segments_with_periods(int count, string expected)
    {
        TokenPath.TryCreate(new[] { "a", "b c", "{" }, count, out var path, out _).ShouldBeTrue();

        path.Text.ShouldBe(expected);
    }

    [Theory]
    [InlineData("a", "a.b", "InvalidCharacter")]
    [InlineData("a", "", "EmptySegment")]
    [InlineData("$root", "a", "MisplacedRoot")]
    public void TryCreate_rejects_an_invalid_segment_within_count(string first, string second, string expectedError)
    {
        TokenPath.TryCreate(new[] { first, second }, 2, out var path, out var error).ShouldBeFalse();

        error.ToString().ShouldBe(expectedError);
        path.ShouldBe(default(TokenPath));
    }

    [Fact]
    public void Null_text_is_a_programmer_error()
    {
        Should.Throw<ArgumentNullException>(() => TokenPath.TryParse(null!, out _)).ParamName.ShouldBe("dotted");
        Should.Throw<ArgumentNullException>(() => TokenPath.TryParseAlias(null!, out _)).ParamName.ShouldBe("decodedJsonString");
    }

    [Theory]
    [InlineData("color")]
    [InlineData("brand colors")]
    [InlineData(" ")]
    [InlineData("a/b")]
    [InlineData("50%")]
    [InlineData("a$b")]
    [InlineData("Größe")]
    [InlineData("色")]
    [InlineData("\U0001F3A8")]
    public void Valid_name_passes_the_5_1_1_rules(string name)
    {
        TokenPath.IsValidName(name.AsSpan(), out var error).ShouldBeTrue();

        error.ShouldBe(PathSyntaxError.None);
    }

    [Theory]
    [InlineData("", "EmptyName")]
    [InlineData("$foo", "LeadingDollar")]
    [InlineData("$root", "LeadingDollar")]
    [InlineData("$value", "LeadingDollar")]
    [InlineData("a.b", "InvalidCharacter")]
    [InlineData(".", "InvalidCharacter")]
    [InlineData("a{", "InvalidCharacter")]
    [InlineData("}", "InvalidCharacter")]
    [InlineData("{a}", "InvalidCharacter")]
    public void Invalid_name_reports_its_reason(string name, string expectedError)
    {
        TokenPath.IsValidName(name.AsSpan(), out var error).ShouldBeFalse();

        error.ToString().ShouldBe(expectedError);
    }

    [Theory]
    [InlineData("color.accent")]
    [InlineData("Größe.café")]
    [InlineData("色.青")]
    [InlineData("\U0001F3A8.primary")]
    public void Equal_paths_from_separate_strings_are_equal_and_hash_alike(string text)
    {
        TokenPath.TryParse(new string(text.ToCharArray()), out var first).ShouldBeTrue();
        TokenPath.TryParse(new string(text.ToCharArray()), out var second).ShouldBeTrue();

        first.Equals(second).ShouldBeTrue();
        first.Equals((object)second).ShouldBeTrue();
        (first == second).ShouldBeTrue();
        (first != second).ShouldBeFalse();
        first.GetHashCode().ShouldBe(second.GetHashCode());
        TokenPath.OrdinalComparer.Equals(first, second).ShouldBeTrue();
        TokenPath.OrdinalComparer.GetHashCode(first).ShouldBe(TokenPath.OrdinalComparer.GetHashCode(second));
    }

    [Theory]
    [InlineData("font-size", "FONT-SIZE")]
    [InlineData("Größe", "größe")]
    [InlineData("café", "café")]
    [InlineData("i", "I")]
    [InlineData("i", "İ")]
    [InlineData("a.b", "a.c")]
    public void Paths_differing_by_case_or_normalization_are_not_equal(string left, string right)
    {
        TokenPath.TryParse(left, out var first).ShouldBeTrue();
        TokenPath.TryParse(right, out var second).ShouldBeTrue();

        first.Equals(second).ShouldBeFalse();
        first.Equals((object)second).ShouldBeFalse();
        (first == second).ShouldBeFalse();
        (first != second).ShouldBeTrue();
        TokenPath.OrdinalComparer.Equals(first, second).ShouldBeFalse();
    }

    [Fact]
    public void Path_is_not_equal_to_its_text_as_an_object()
    {
        TokenPath.TryParse("a.b", out var path).ShouldBeTrue();

        path.Equals("a.b").ShouldBeFalse();
        path.Equals(null).ShouldBeFalse();
    }

    [Fact]
    public void Ordinal_comparer_finds_a_path_in_a_dictionary()
    {
        TokenPath.TryParse("Enemy.Speed", out var stored).ShouldBeTrue();
        TokenPath.TryParse(new string("Enemy.Speed".ToCharArray()), out var lookup).ShouldBeTrue();
        TokenPath.TryParse("enemy.speed", out var otherCase).ShouldBeTrue();
        var slots = new Dictionary<TokenPath, int>(TokenPath.OrdinalComparer) { [stored] = 7 };

        slots.TryGetValue(lookup, out var slot).ShouldBeTrue();
        slot.ShouldBe(7);
        slots.ContainsKey(otherCase).ShouldBeFalse();
    }

    [Fact]
    public void Default_path_is_empty_and_equals_itself()
    {
        var path = default(TokenPath);

        path.Text.ShouldBe(string.Empty);
        path.ToString().ShouldBe(string.Empty);
        path.GetSegments().ShouldBeEmpty();
        SpanSegments(path).ShouldBeEmpty();
        (path == default(TokenPath)).ShouldBeTrue();
        path.GetHashCode().ShouldBe(default(TokenPath).GetHashCode());
    }

    [Fact]
    public void Segment_enumeration_does_not_allocate()
    {
#if NET
        TokenPath.TryParse("color.brand colors.accent.$root", out var path).ShouldBeTrue();
        var total = CountSegmentChars(path);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            total += CountSegmentChars(path);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBe(0L);
        total.ShouldBe(1001 * 28);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

    [Fact]
    public void Equality_and_hashing_do_not_allocate()
    {
#if NET
        TokenPath.TryParse("Enemy.Speed", out var first).ShouldBeTrue();
        TokenPath.TryParse(new string("Enemy.Speed".ToCharArray()), out var second).ShouldBeTrue();
        var hits = CompareAndHash(first, second);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            hits += CompareAndHash(first, second);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBe(0L);
        hits.ShouldBe(1001 * 3);
#else
        Assert.Skip("GC.GetAllocatedBytesForCurrentThread does not exist on .NET Framework 4.8; the net10.0 run measures this.");
#endif
    }

#if NET
    private static int CountSegmentChars(TokenPath path)
    {
        var total = 0;
        foreach (var segment in path.Segments)
        {
            total += segment.Length;
        }

        return total;
    }

    private static int CompareAndHash(TokenPath first, TokenPath second)
    {
        var hits = 0;
        if (first == second)
        {
            hits++;
        }

        if (TokenPath.OrdinalComparer.Equals(first, second))
        {
            hits++;
        }

        if (first.GetHashCode() == TokenPath.OrdinalComparer.GetHashCode(second))
        {
            hits++;
        }

        return hits;
    }
#endif

    private static List<string> SpanSegments(TokenPath path)
    {
        var segments = new List<string>();
        foreach (var segment in path.Segments)
        {
            segments.Add(segment.ToString());
        }

        return segments;
    }
}
