using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.References;

/// <summary>
/// <see cref="TokenReferenceContext"/>: aliases to files relative to a base folder, alias suggestion, resolution of a
/// reference to each value type, every <see cref="TokenReferenceErrorKind"/>, and reload. Files are served from memory.
/// </summary>
public sealed class TokenReferenceContextTests
{
    private const string Red = """{"colorSpace": "srgb", "components": [1, 0, 0]}""";
    private const string Px1 = """{"value": 1, "unit": "px"}""";

    private static readonly string Every = $$$"""
        {"n": {"$type": "number", "$value": 1.5}, "whole": {"$type": "number", "$value": 3},
         "c": {"$type": "color", "$value": {{{Red}}}}, "w": {"$type": "dimension", "$value": {"value": 2, "unit": "px"}},
         "ms": {"$type": "duration", "$value": {"value": 200, "unit": "ms"}}, "ease": {"$type": "cubicBezier", "$value": [0.5, 0, 1, 1]},
         "font": {"$type": "fontFamily", "$value": "Inter"}, "bold": {"$type": "fontWeight", "$value": "bold"},
         "dashed": {"$type": "strokeStyle", "$value": "dashed"},
         "border": {"$type": "border", "$value": {"color": "{c}", "width": "{w}", "style": "{dashed}"}},
         "move": {"$type": "transition", "$value": {"duration": "{ms}", "delay": {"value": 0, "unit": "ms"}, "timingFunction": "{ease}"}},
         "drop": {"$type": "shadow", "$value": {"color": "{c}", "offsetX": {{{Px1}}}, "offsetY": {{{Px1}}}, "blur": "{w}", "spread": {{{Px1}}}}},
         "fade": {"$type": "gradient", "$value": [{"color": "{c}", "position": 0}, {"color": {{{Red}}}, "position": 1}]},
         "body": {"$type": "typography", "$value": {"fontFamily": "{font}", "fontSize": "{w}", "fontWeight": "{bold}", "letterSpacing": {{{Px1}}}, "lineHeight": 1.5}},
         "group": {"inner": {"$type": "number", "$value": 1}},
         "broken": {"$type": "number", "$value": "{nowhere}"}}
        """;

    private static readonly string Base = Path.GetFullPath("content");

    private readonly Dictionary<string, string> disk = new(StringComparer.Ordinal);
    private readonly List<string> opened = [];

    private TokenReferenceContext NewContext() => new(Base, Open);

    [Fact]
    public void A_relative_file_resolves_against_the_base_directory()
    {
        disk[Full("../Boss.tokens.json")] = """{"Shubby": {"Eye": {"SpreadRight": {"$type": "number", "$value": 12}}}}""";
        var context = NewContext();
        context.AddFile("Boss", "../Boss.tokens.json");

        context.TryResolveSingle(Ref("RelativeX = {Boss:Shubby.Eye.SpreadRight}"), out var value, out var error).ShouldBeTrue();

        value.ShouldBe(12f);
        error.ShouldBeNull();
        context.BaseDirectory.ShouldBe(Base);
        context.Files.ShouldBe(new Dictionary<string, string> { ["Boss"] = "../Boss.tokens.json" });
    }

    [Fact]
    public void Every_supported_type_resolves_to_what_the_file_s_TokenSet_reads()
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        var direct = new TokenSet();
        direct.AddLayer(TokenDocument.Load(Every));

        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(1.5);
        Resolve<float>(context.TryResolveSingle, "n").ShouldBe(1.5f);
        Resolve<int>(context.TryResolveInt32, "whole").ShouldBe(3);
        Resolve<TokenDimension>(context.TryResolveDimension, "w").ShouldBe(new TokenDimension(2, TokenDimensionUnit.Px));
        Resolve<TokenDuration>(context.TryResolveDuration, "ms").ShouldBe(direct.GetDuration("ms"));
        Resolve<TokenFontWeight>(context.TryResolveFontWeight, "bold").ShouldBe(direct.GetFontWeight("bold"));
        Resolve<TokenFontFamily>(context.TryResolveFontFamily, "font").ShouldBe(direct.GetFontFamily("font"));
        Resolve<TokenColor>(context.TryResolveColor, "c").ShouldBe(new TokenColor(TokenColorSpace.Srgb, 1, 0, 0));
        Resolve<TokenCubicBezier>(context.TryResolveCubicBezier, "ease").ShouldBe(direct.GetCubicBezier("ease"));
        Resolve<TokenStrokeStyle>(context.TryResolveStrokeStyle, "dashed").ShouldBe(direct.GetStrokeStyle("dashed"));
        Resolve<TokenBorder>(context.TryResolveBorder, "border").ShouldBe(direct.GetBorder("border"));
        Resolve<TokenTransition>(context.TryResolveTransition, "move").ShouldBe(direct.GetTransition("move"));
        Resolve<TokenShadow>(context.TryResolveShadow, "drop").ShouldBe(direct.GetShadow("drop"));
        Resolve<TokenGradient>(context.TryResolveGradient, "fade").ShouldBe(direct.GetGradient("fade"));
        Resolve<TokenTypography>(context.TryResolveTypography, "body").ShouldBe(direct.GetTypography("body"));
        Resolve<RawTokenValue>(context.TryResolveRaw, "border").GetRawText().ShouldBe(direct.GetRaw("border").GetRawText());
    }

    [Fact]
    public void A_file_is_read_once_however_many_references_and_aliases_use_it()
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        context.AddFile("Again", "./sub/../all.tokens.json");

        context.TryResolveDouble(Ref("{All:n}"), out _, out _).ShouldBeTrue();
        context.TryResolveColor(Ref("{All:c}"), out _, out _).ShouldBeTrue();
        context.TryResolveDouble(Ref("{Again:n}"), out _, out _).ShouldBeTrue();

        opened.ShouldBe([Full("all.tokens.json")]);
    }

    [Fact]
    public void An_unknown_alias_is_UnknownAlias()
    {
        var context = NewContext();

        var error = Fails(context, "X = {Boss:Eye}");

        error.Kind.ShouldBe(TokenReferenceErrorKind.UnknownAlias);
        error.FilePath.ShouldBeNull();
        error.Reference.ShouldBe(Ref("X = {Boss:Eye}"));
        error.Message.ShouldContain("'Boss'", Case.Sensitive);
        opened.ShouldBeEmpty();
    }

    [Fact]
    public void A_file_that_does_not_exist_is_MissingFile()
    {
        var context = NewContext();
        context.AddFile("Boss", "Boss.tokens.json");

        var error = Fails(context, "{Boss:Eye}");

        error.Kind.ShouldBe(TokenReferenceErrorKind.MissingFile);
        error.FilePath.ShouldBe(Full("Boss.tokens.json"));
        error.Message.ShouldContain(Full("Boss.tokens.json"), Case.Sensitive);
    }

    [Fact]
    public void A_file_that_cannot_be_opened_is_UnreadableFile()
    {
        var context = new TokenReferenceContext(Base, _ => throw new IOException("locked"));
        context.AddFile("Boss", "Boss.tokens.json");

        var error = Fails(context, "{Boss:Eye}");

        error.Kind.ShouldBe(TokenReferenceErrorKind.UnreadableFile);
        error.Message.ShouldContain("locked", Case.Sensitive);
        context.TryGetTokenSet("Boss", out _).ShouldBeFalse();
    }

    [Fact]
    public void A_file_that_is_not_JSON_is_UnreadableFile_with_its_load_error()
    {
        disk[Full("Boss.tokens.json")] = "{ not json";
        var context = NewContext();
        context.AddFile("Boss", "Boss.tokens.json");

        var error = Fails(context, "{Boss:Eye}");

        error.Kind.ShouldBe(TokenReferenceErrorKind.UnreadableFile);
        error.TokenError.ShouldNotBeNull().Kind.ShouldBe(TokenErrorKind.MalformedJson);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("n.deeper")]
    [InlineData("group")]
    public void A_path_with_no_token_is_MissingToken(string path)
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");

        var error = Fails(context, "{All:" + path + "}");

        error.Kind.ShouldBe(TokenReferenceErrorKind.MissingToken);
        error.FilePath.ShouldBe(Full("all.tokens.json"));
        error.Message.ShouldContain("'" + path + "'", Case.Sensitive);
    }

    [Fact]
    public void A_token_in_error_is_TokenInError_with_the_token_s_error()
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");

        var error = Fails(context, "{All:broken}");

        error.Kind.ShouldBe(TokenReferenceErrorKind.TokenInError);
        var tokenError = error.TokenError.ShouldNotBeNull();
        tokenError.Kind.ShouldBe(TokenErrorKind.MissingAliasTarget);
        tokenError.Path.ShouldBe("broken");
        error.Message.ShouldContain(tokenError.Message, Case.Sensitive);
    }

    [Fact]
    public void A_token_of_another_type_is_WrongType_naming_its_type()
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");

        context.TryResolveSingle(Ref("{All:c}"), out var value, out var error).ShouldBeFalse();

        value.ShouldBe(0f);
        error.ShouldNotBeNull().Kind.ShouldBe(TokenReferenceErrorKind.WrongType);
        error.ActualType.ShouldBe("color");
        error.Message.ShouldContain("color", Case.Sensitive);
        error.Message.ShouldContain("number", Case.Sensitive);
        context.TryResolveInt32(Ref("{All:n}"), out _, out var fraction).ShouldBeFalse();
        fraction.ShouldNotBeNull().Kind.ShouldBe(TokenReferenceErrorKind.WrongType);
    }

    [Fact]
    public void Reload_reads_the_file_again_into_the_same_set_and_raises_Changed()
    {
        disk[Full("all.tokens.json")] = """{"n": {"$type": "number", "$value": 1}}""";
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        context.TryGetTokenSet("All", out var tokens).ShouldBeTrue();
        var changes = new List<TokenChange>();
        tokens.Changed += args => changes.AddRange(args.Changes);
        disk[Full("all.tokens.json")] = """{"n": {"$type": "number", "$value": 2}}""";

        context.Reload("All").ShouldBeTrue();

        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(2);
        context.TryGetTokenSet("All", out var after).ShouldBeTrue();
        after.ShouldBeSameAs(tokens);
        changes.ShouldHaveSingleItem().Path.ShouldBe("n");
    }

    [Fact]
    public void A_reload_that_breaks_a_token_keeps_its_last_good_value()
    {
        disk[Full("all.tokens.json")] = """{"n": {"$type": "number", "$value": 1}}""";
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(1);
        disk[Full("all.tokens.json")] = """{"n": {"$type": "number", "$value": "{gone}"}}""";

        context.Reload("All").ShouldBeTrue();

        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(1);
    }

    [Fact]
    public void A_reload_that_cannot_read_the_file_keeps_its_tokens()
    {
        disk[Full("all.tokens.json")] = """{"n": {"$type": "number", "$value": 1}}""";
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(1);
        disk.Clear();

        context.Reload("All").ShouldBeFalse();

        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(1);
    }

    [Fact]
    public void A_reload_after_a_missing_file_appears_reads_it()
    {
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        Fails(context, "{All:n}").Kind.ShouldBe(TokenReferenceErrorKind.MissingFile);
        disk[Full("all.tokens.json")] = """{"n": {"$type": "number", "$value": 4}}""";

        context.Reload("All").ShouldBeTrue();

        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(4);
        context.Reload("Unknown").ShouldBeFalse();
    }

    [Fact]
    public void Removing_an_alias_forgets_it_and_its_file_once_no_alias_names_the_file()
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");
        context.AddFile("Again", "all.tokens.json");
        Resolve<double>(context.TryResolveDouble, "n").ShouldBe(1.5);

        context.RemoveFile("All").ShouldBeTrue();
        Fails(context, "{All:n}").Kind.ShouldBe(TokenReferenceErrorKind.UnknownAlias);
        context.TryResolveDouble(Ref("{Again:n}"), out _, out _).ShouldBeTrue();
        context.RemoveFile("Again").ShouldBeTrue();
        context.AddFile("All", "all.tokens.json");
        context.TryResolveDouble(Ref("{All:n}"), out _, out _).ShouldBeTrue();

        opened.Count.ShouldBe(2);
        context.RemoveFile("Nope").ShouldBeFalse();
    }

    [Fact]
    public void AddFile_refuses_a_taken_alias_or_one_a_reference_cannot_hold()
    {
        var context = NewContext();
        context.AddFile("Boss", "Boss.tokens.json");

        Should.Throw<ArgumentException>(() => context.AddFile("Boss", "Other.tokens.json"));
        Should.Throw<ArgumentException>(() => context.AddFile("Bo:ss", "Other.tokens.json"));
        Should.Throw<ArgumentException>(() => context.AddFile("", "Other.tokens.json"));
        Should.Throw<ArgumentException>(() => context.AddFile("Other", ""));
    }

    [Theory]
    [InlineData("Boss.tokens.json", "Boss")]
    [InlineData("Boss.TOKENS.JSON", "Boss")]
    [InlineData("sub/Boss.tokens.json", "Boss")]
    [InlineData("Boss.json", "Boss")]
    [InlineData("Boss", "Boss")]
    [InlineData("My Boss.tokens.json", "My Boss")]
    [InlineData("Bo{s}s.tokens.json", "Boss")]
    [InlineData("{}.tokens.json", "Tokens")]
    [InlineData(".tokens.json", "Tokens")]
    public void A_new_alias_is_the_file_name_without_its_token_extension(string path, string alias)
    {
        NewContext().SuggestAlias(path).ShouldBe(alias);
    }

    [Theory]
    [InlineData("Boss.tokens.json", new[] { "Boss" }, "Boss2")]
    [InlineData("Boss.tokens.json", new[] { "Boss", "Boss2" }, "Boss3")]
    [InlineData("Level1.tokens.json", new[] { "Level1" }, "Level2")]
    [InlineData("Level0.tokens.json", new[] { "Level0" }, "Level2")]
    [InlineData("Shot09.tokens.json", new[] { "Shot09" }, "Shot10")]
    [InlineData("Wave99.tokens.json", new[] { "Wave99" }, "Wave100")]
    public void A_clashing_alias_is_numbered(string path, string[] taken, string alias)
    {
        var context = NewContext();
        foreach (var name in taken)
        {
            context.AddFile(name, "other/" + name + ".tokens.json");
        }

        context.SuggestAlias(path).ShouldBe(alias);
    }

    [Fact]
    public void A_file_that_already_has_an_alias_keeps_it()
    {
        var context = NewContext();
        context.AddFile("Enemy", "../Boss.tokens.json");

        context.SuggestAlias(Full("../Boss.tokens.json")).ShouldBe("Enemy");
        context.SuggestAlias("sub/../../Boss.tokens.json").ShouldBe("Enemy");
    }

    [Fact]
    public void A_file_loads_with_its_full_path_as_its_source_path()
    {
        disk[Full("all.tokens.json")] = Every;
        var context = NewContext();
        context.AddFile("All", "all.tokens.json");

        context.TryGetTokenSet("All", out var tokens).ShouldBeTrue();

        tokens.Layers.ShouldHaveSingleItem().SourcePath.ShouldBe(Full("all.tokens.json"));
        context.TryGetTokenSet("Unknown", out _).ShouldBeFalse();
    }

    private delegate bool TryResolveMethod<T>(TokenReference reference, out T value, out TokenReferenceError? error);

    private static TokenReference Ref(string text)
    {
        TokenReference.TryParse(text, out var reference).ShouldBeTrue();
        return reference;
    }

    private static T Resolve<T>(TryResolveMethod<T> method, string path)
    {
        method(Ref("{All:" + path + "}"), out var value, out var error).ShouldBeTrue(error?.Message);
        error.ShouldBeNull();
        return value;
    }

    private static TokenReferenceError Fails(TokenReferenceContext context, string text)
    {
        context.TryResolveRaw(Ref(text), out _, out var error).ShouldBeFalse();
        return error.ShouldNotBeNull();
    }

    private static string Full(string relative) => Path.GetFullPath(Path.Combine(Base, relative));

    private Stream Open(string fullPath)
    {
        opened.Add(fullPath);
        return disk.TryGetValue(fullPath, out var json)
            ? new MemoryStream(Encoding.UTF8.GetBytes(json))
            : throw new FileNotFoundException("Not found.", fullPath);
    }
}
