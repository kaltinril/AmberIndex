using System;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// New documents (F03.9): <see cref="TokenDocument.Create()"/> is <c>{}</c> and a newline in the default style (two-space
/// indent, LF), <see cref="TokenDocument.Create(TokenFormatting)"/> takes the indent and line break new text uses until the
/// file has members to copy, and a file built from either loads back as the same model.
/// </summary>
public sealed class NewDocumentTests
{
    [Fact]
    public void Create_is_the_empty_object_fixture()
    {
        var document = TokenDocument.Create();

        document.ToUtf8Bytes().ShouldBe(Fixture.ReadBytes("empty-object.tokens.json"));
        document.ToString().ShouldBe("{}\n");
        document.Errors.ShouldBeEmpty();
        document.Version.ShouldBe(0);
        ModelSnapshot.Of(document).ShouldBe(ModelSnapshot.Of(TokenDocument.Load("{}\n")));
    }

    [Fact]
    public void Created_document_is_built_into_the_golden_file()
    {
        var document = TokenDocument.Create();
        document.ToUtf8Bytes().ShouldBe(EditPairs.Before("create-add"));

        Build(document);

        EditPairs.Visible(document.ToUtf8Bytes()).ShouldBe(EditPairs.Visible(EditPairs.After("create-add")));
        document.Version.ShouldBe(4);
        var reloaded = TokenDocument.Load(document.ToUtf8Bytes());
        ModelSnapshot.Of(document).ShouldBe(ModelSnapshot.Of(reloaded));
        EditPairs.Describe(document.Errors).ShouldBe(EditPairs.Describe(reloaded.Errors));
    }

    [Theory]
    [InlineData("\t", "\n", "tabs")]
    [InlineData("  ", "\r\n", "CRLF")]
    [InlineData("  ", "\r", "CR")]
    public void Created_document_writes_with_its_formatting(string indent, string newline, string variant)
    {
        var (before, after) = EditPairs.Variant("create-add", variant);
        var document = TokenDocument.Create(new TokenFormatting { Indent = indent, NewLine = newline });
        document.ToUtf8Bytes().ShouldBe(before);

        Build(document);

        EditPairs.Visible(document.ToUtf8Bytes()).ShouldBe(EditPairs.Visible(after));
    }

    [Fact]
    public void Formatting_defaults_to_two_spaces_and_LF()
    {
        var formatting = new TokenFormatting();

        formatting.Indent.ShouldBe("  ");
        formatting.NewLine.ShouldBe("\n");
        TokenDocument.Create(formatting).ToString().ShouldBe("{}\n");
    }

    [Fact]
    public void Formatting_is_copied_when_the_document_is_created()
    {
        var formatting = new TokenFormatting { Indent = "\t" };
        var document = TokenDocument.Create(formatting);
        formatting.Indent = "    ";

        document.AddGroup("a").Applied.ShouldBeTrue();

        document.ToString().ShouldBe("{\n\t\"a\": {}\n}\n");
    }

    [Theory]
    [InlineData("x", "\n")]
    [InlineData(" \n", "\n")]
    [InlineData("  ", "\n\r")]
    [InlineData("  ", "")]
    [InlineData("  ", " ")]
    [InlineData("", "\n")]
    public void Formatting_that_is_not_an_indent_and_a_line_break_throws(string indent, string newline)
    {
        Should.Throw<ArgumentException>(() => TokenDocument.Create(new TokenFormatting { Indent = indent, NewLine = newline })).ParamName.ShouldBe("formatting");
    }

    [Fact]
    public void Null_arguments_throw_ArgumentNullException()
    {
        Should.Throw<ArgumentNullException>(() => TokenDocument.Create(null!)).ParamName.ShouldBe("formatting");
        Should.Throw<ArgumentNullException>(() => new TokenFormatting { Indent = null! }).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => new TokenFormatting { NewLine = null! }).ParamName.ShouldBe("value");
    }

    private static void Build(TokenDocument document)
    {
        document.AddToken("Enemy.Speed", "number", "120", null).Error.ShouldBeNull();
        document.AddToken("Enemy.Spread", "number", "1.5", "Bullet spread.").Error.ShouldBeNull();
        document.AddGroup("Boss").Error.ShouldBeNull();
        document.SetDescription(string.Empty, "Game tuning.").Error.ShouldBeNull();
    }
}
