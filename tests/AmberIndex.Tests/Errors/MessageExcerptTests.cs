using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// T13.5.1: an error message names the token, group, member or reference involved, and carries the path, kind and
/// position in its own fields, but never more than a bounded excerpt of what the file (or an edit's argument) wrote: a
/// 10,000-character name, alias, pointer or <c>$extends</c> is quoted by its start and its length, so a message stays
/// short however long the text it names.
/// </summary>
public sealed class MessageExcerptTests
{
    // The longest message the library writes about short text is a few hundred characters; a cycle names ten tokens.
    private const int Bound = 2_000;

    private static readonly string Long = new('n', 10_000);

    public static TheoryData<string, string> Documents { get; } = new()
    {
        { "invalid name", $"{{\"{Long}.x\": {{\"$type\": \"number\", \"$value\": 1}}}}" },
        { "case-only names", $"{{\"{Long}a\": {{\"$type\": \"number\", \"$value\": 1}}, \"{Long}A\": {{\"$type\": \"number\", \"$value\": 1}}}}" },
        { "child of a token", $"{{\"t\": {{\"$type\": \"number\", \"$value\": 1, \"{Long}\": {{\"$value\": 2}}}}}}" },
        { "note member", $"{{\"{Long}\": 1}}" },
        { "unknown property", $"{{\"t\": {{\"$type\": \"number\", \"$value\": 1, \"${Long}\": 1}}}}" },
        { "duplicate name", $"{{\"{Long}\": {{\"$type\": \"number\", \"$value\": 1}}, \"{Long}\": {{\"$type\": \"number\", \"$value\": 2}}}}" },
        { "missing alias target", $"{{\"t\": {{\"$type\": \"number\", \"$value\": \"{{{Long}}}\"}}}}" },
        { "alias to a group", $"{{\"{Long}\": {{\"x\": {{\"$type\": \"number\", \"$value\": 1}}}}, \"t\": {{\"$type\": \"number\", \"$value\": \"{{{Long}}}\"}}}}" },
        { "missing pointer target", $"{{\"t\": {{\"$type\": \"number\", \"$ref\": \"#/{Long}\"}}}}" },
        { "cycle through a pointer inside a value", $"{{\"{Long}\": {{\"$type\": \"number\", \"$ref\": \"#/b/$value/x\"}}, \"b\": {{\"$type\": \"shadow\", \"$value\": {{\"x\": {{\"$ref\": \"#/{Long}/$value\"}}}}}}}}" },
        { "cycle", $"{{\"{Long}1\": {{\"$type\": \"number\", \"$value\": \"{{{Long}2}}\"}}, \"{Long}2\": {{\"$type\": \"number\", \"$value\": \"{{{Long}1}}\"}}}}" },
        { "depends on a broken token", $"{{\"{Long}\": {{\"$type\": \"number\", \"$value\": \"{{nowhere}}\"}}, \"t\": {{\"$type\": \"number\", \"$value\": \"{{{Long}}}\"}}}}" },
        { "type differs from the target", $"{{\"{Long}\": {{\"$type\": \"color\", \"$value\": {{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}}}, \"t\": {{\"$type\": \"number\", \"$value\": \"{{{Long}}}\"}}}}" },
        { "external extends", $"{{\"g\": {{\"$extends\": \"other.json#/{Long}\"}}}}" },
        { "missing extends target", $"{{\"g\": {{\"$extends\": \"{{{Long}}}\"}}}}" },
        { "group type not a string", $"{{\"{Long}\": {{\"$type\": 5, \"t\": {{\"$value\": 1}}}}}}" },
    };

    [Theory]
    [MemberData(nameof(Documents))]
    public void A_finding_quotes_long_text_by_an_excerpt(string name, string json)
    {
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        set.AddLayer(document);

        var errors = document.Errors.Concat(set.Errors).ToList();

        errors.ShouldNotBeEmpty(name);
        ShouldBeBounded(name, errors);
    }

    [Fact]
    public void An_edit_refusal_quotes_long_text_by_an_excerpt()
    {
        var json = $"{{\"$type\": \"number\", \"a\": {{\"$value\": 1}}, \"{Long}\": {{\"$value\": 2}}, \"r\": {{\"$value\": \"{{{Long}}}\"}}}}";
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        set.AddLayer(document);

        var refusals = new List<TokenError?>
        {
            document.SetValue(Long + ".x", 1).Error,
            document.SetAlias("a", Long + ".x").Error,
            document.SetAlias("a", "{" + Long + "..x}").Error,
            document.SetRawValue(Long + ".x", "1").Error,
            document.AddToken(Long + "{x}", "number", "1", null).Error,
            document.Delete(Long).Error,
            set.Rename("a", Long + ".x").Error,
            set.Rename(Long, "r").Error,
            set.Move("a", Long + ".nowhere").Error,
        };

        refusals.ShouldAllBe(error => error != null);
        ShouldBeBounded("edits", refusals.Select(error => error!).ToList());
    }

    [Theory]
    [InlineData("the path is gone", "{\"other\": {\"$type\": \"number\", \"$value\": 1}}")]
    [InlineData("the type changed", "{\"#\": {\"$type\": \"#\", \"$value\": 1}}")]
    [InlineData("the number does not fit", "{\"#\": {\"$type\": \"number\", \"$value\": 1e300}}")]
    public void A_handle_error_after_a_reload_quotes_long_text_by_an_excerpt(string name, string reloaded)
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load($"{{\"{Long}\": {{\"$type\": \"number\", \"$value\": 1}}}}"));
        var handle = set.Single(Long);

        set.Reload(0, reloaded.Replace("#", Long));

        var error = handle.State.Error;
        error.ShouldNotBeNull(name);
        ShouldBeBounded(name, [error]);
        ShouldBeBounded(name, set.Errors);
    }

    public static TheoryData<string> Reads { get; } = new(
        "missing path", "group", "float range", "int range", "other type", "not a number", "broken", "no type", "kept raw",
        "kept raw at the alias's end", "extra members of a missing path");

    // The exceptions a read throws for a programmer's mistake quote the path asked for and the token's $type the same way.
    [Theory]
    [MemberData(nameof(Reads))]
    public void A_read_exception_quotes_long_text_by_an_excerpt(string name)
    {
        var json = $"{{\"f{Long}\": {{\"$type\": \"number\", \"$value\": 1e300}}, \"i{Long}\": {{\"$type\": \"number\", \"$value\": 1.5}}, "
            + $"\"x{Long}\": {{\"$type\": \"{Long}\", \"$value\": 1}}, \"g{Long}\": {{\"t\": {{\"$type\": \"number\", \"$value\": 1}}}}, "
            + $"\"b{Long}\": {{\"$type\": \"number\", \"$value\": \"{{nowhere}}\"}}, \"m{Long}\": {{\"$value\": 1}}, "
            + $"\"d{Long}\": {{\"$type\": \"dimension\", \"$value\": {{\"value\": 1, \"unit\": \"em\"}}}}, \"a{Long}\": {{\"$value\": \"{{d{Long}}}\"}}}}";
        var document = TokenDocument.Load(json);
        var set = new TokenSet();
        set.AddLayer(document);
        Action read = name switch
        {
            "missing path" => () => set.GetDouble(Long + ".nope"),
            "group" => () => set.GetDouble("g" + Long),
            "float range" => () => set.GetSingle("f" + Long),
            "int range" => () => set.GetInt32("i" + Long),
            "other type" => () => set.GetDimension("x" + Long),
            "not a number" => () => set.GetDouble("x" + Long),
            "broken" => () => set.GetDouble("b" + Long),
            "no type" => () => set.GetDouble("m" + Long),
            "kept raw" => () => set.GetDimension("d" + Long),
            "kept raw at the alias's end" => () => set.GetDimension("a" + Long),
            _ => () => document.GetExtraMembers(Long + ".nope"),
        };

        var exception = Should.Throw<Exception>(read, name);

        exception.Message.Length.ShouldBeLessThanOrEqualTo(Bound, $"{name}: {exception.GetType().Name}: {exception.Message.Substring(0, Math.Min(300, exception.Message.Length))}");
        exception.Message.ShouldNotContain(Long, Case.Sensitive, name);
    }

    private static void ShouldBeBounded(string name, IReadOnlyList<TokenError> errors)
    {
        foreach (var error in errors)
        {
            error.Message.Length.ShouldBeLessThanOrEqualTo(Bound, $"{name}: {error.Kind}: {error.Message.Substring(0, Math.Min(300, error.Message.Length))}");
            error.Message.ShouldNotContain(Long, Case.Sensitive, $"{name}: {error.Kind}");
        }
    }
}
