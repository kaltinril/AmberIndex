using System;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// F05.3: <see cref="TokenDocumentBuilder"/> produces a new document programmatically: groups, tokens with their
/// <c>$type</c>, <c>$value</c> and metadata, and aliases, written in a new file's style (one member per line, the
/// formatting's indent and line break), the same text adding the tokens one by one to <see cref="TokenDocument.Create()"/>
/// gives; the result is an ordinary editable document that loads with no error.
/// </summary>
public sealed class DocumentBuilderTests
{
    private const string Golden = """
        {
          "Enemy": {
            "$description": "Enemy tuning",
            "Speed": {
              "$type": "number",
              "$value": 120,
              "$description": "Units per second"
            },
            "Eye": {
              "Size": {
                "$type": "dimension",
                "$value": {"value": 2, "unit": "px"}
              }
            },
            "Range": {
              "$type": "number",
              "$value": "{Enemy.Speed}",
              "$deprecated": "Use Speed"
            }
          },
          "Fade": {
            "$type": "duration",
            "$value": {"value": 150, "unit": "ms"}
          }
        }

        """;

    private static TokenDocumentBuilder Sample() => new TokenDocumentBuilder()
        .Token("Enemy.Speed", 120)
        .Describe("Enemy.Speed", "Units per second")
        .Token("Enemy.Eye.Size", new TokenDimension(2, TokenDimensionUnit.Px))
        .Alias("Enemy.Range", "Enemy.Speed", "number")
        .Deprecate("Enemy.Range", "Use Speed")
        .Describe("Enemy", "Enemy tuning")
        .Token("Fade", new TokenDuration(150, TokenDurationUnit.Milliseconds));

    [Fact]
    public void A_built_document_matches_its_golden_text_and_loads_with_no_error()
    {
        var document = Sample().Build();

        document.ToString().ShouldBe(Golden.Replace("\r\n", "\n"));
        document.Errors.ShouldBeEmpty();
        var set = new TokenSet();
        set.AddLayer(document);
        set.Errors.ShouldBeEmpty();
        set.GetDouble("Enemy.Range").ShouldBe(120);
        set.GetDimension("Enemy.Eye.Size").Value.ShouldBe(2);
    }

    // The builder writes what adding the tokens one by one to a new document writes.
    [Fact]
    public void A_built_document_is_the_text_adding_tokens_one_by_one_gives()
    {
        var added = TokenDocument.Create();
        added.AddToken("A.B", "number", "1", "First").Error.ShouldBeNull();
        added.AddToken("A.C", "color", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}", null).Error.ShouldBeNull();
        added.AddToken("D", "number", "2.5", null).Error.ShouldBeNull();

        var built = new TokenDocumentBuilder()
            .Token("A.B", 1)
            .Describe("A.B", "First")
            .Token("A.C", new TokenColor(TokenColorSpace.Srgb, 1, 0, 0))
            .Token("D", 2.5)
            .Build();

        built.ToString().ShouldBe(added.ToString());
    }

    [Fact]
    public void Formatting_sets_the_indent_and_line_break()
    {
        var built = new TokenDocumentBuilder(new TokenFormatting { Indent = "\t", NewLine = "\r\n" }).Token("A", 1).Build();

        built.ToString().ShouldBe("{\r\n\t\"A\": {\r\n\t\t\"$type\": \"number\",\r\n\t\t\"$value\": 1\r\n\t}\r\n}\r\n");
    }

    // An empty group, a raw value of a type the library keeps raw, and an edit on the built document.
    [Fact]
    public void A_built_document_is_editable()
    {
        var built = new TokenDocumentBuilder().Group("Empty").RawToken("Flags.God", "x-vendor", "false").Token("N", 1).Build();

        built.ToString().ShouldContain("\"Empty\": {}", Case.Sensitive);
        built.SetValue("N", 2).Error.ShouldBeNull();
        built.ToString().ShouldContain("\"$value\": 2", Case.Sensitive);
    }

    // The number overloads write what SetValue's write: a float as its own shortest text, an integer with every digit.
    [Fact]
    public void Float_and_integer_tokens_are_written_as_SetValue_writes_them()
    {
        var text = new TokenDocumentBuilder()
            .Token("F", 0.1f)
            .Token("I", int.MinValue)
            .Token("L", 9007199254740993L)
            .Build()
            .ToString();

        text.ShouldContain("\"$value\": 0.1\n", Case.Sensitive);
        text.ShouldContain("\"$value\": -2147483648\n", Case.Sensitive);
        text.ShouldContain("\"$value\": 9007199254740993\n", Case.Sensitive);
        new TokenDocumentBuilder().Token("U", 123456789UL).Token("M", ulong.MaxValue).Build().ToString()
            .ShouldBe("{\n  \"U\": {\n    \"$type\": \"number\",\n    \"$value\": 123456789\n  },\n  \"M\": {\n    \"$type\": \"number\",\n    \"$value\": 18446744073709551615\n  }\n}\n");
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a", float.PositiveInfinity));
        Should.Throw<ArgumentNullException>(() => new TokenDocumentBuilder().Token(null!, 1f));
        Should.Throw<ArgumentNullException>(() => new TokenDocumentBuilder().Token(null!, 1L));
    }

    [Fact]
    public void Paths_the_format_rejects_are_refused()
    {
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a..b", 1));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("$a", 1));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a{b}", 1));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a", 1).Token("a", 2));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a", 1).Token("a.b", 2));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a.b", 1).Token("a", 2));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Token("a", double.NaN));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Alias("a", "b..c"));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().RawToken("a", "x", "[1,"));
        Should.Throw<ArgumentException>(() => new TokenDocumentBuilder().Describe("missing", "x"));
        Should.Throw<ArgumentNullException>(() => new TokenDocumentBuilder().Token(null!, 1));
    }
}
