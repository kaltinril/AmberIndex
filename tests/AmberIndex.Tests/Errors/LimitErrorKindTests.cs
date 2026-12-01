using System;
using System.IO;
using System.Linq;
using System.Text;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Errors;

/// <summary>
/// T13.1.1, T13.1.2: the default limits (accepted by default, 2026-11-30): a document larger than
/// <see cref="TokenLoadOptions.MaxFileSize"/> (16 MB) is <see cref="TokenErrorKind.FileTooLarge"/> and read no further, and
/// a chain of whole-value references longer than <see cref="TokenLoadOptions.MaxAliasChainLength"/> (1,024 links) is
/// <see cref="TokenErrorKind.AliasChainTooLong"/> at the first token past it. Each is an error, never an exception, and each
/// option raises its limit.
/// </summary>
public sealed class LimitErrorKindTests
{
    [Fact]
    public void The_defaults_are_16_MB_and_1024_links()
    {
        var options = new TokenLoadOptions();

        options.MaxFileSize.ShouldBe(16L * 1024 * 1024);
        options.MaxAliasChainLength.ShouldBe(1024);
        Should.Throw<ArgumentOutOfRangeException>(() => options.MaxFileSize = 0);
        Should.Throw<ArgumentOutOfRangeException>(() => options.MaxAliasChainLength = 0);
    }

    // A document of exactly the limit loads; one byte more is FileTooLarge, kept byte for byte, on every input route.
    [Fact]
    public void A_document_past_the_default_size_is_FileTooLarge_and_kept()
    {
        var limit = (int)new TokenLoadOptions().MaxFileSize;
        var fits = Padded(limit);
        var over = Padded(limit + 1);

        TokenDocument.Load(fits).Errors.ShouldBeEmpty();
        foreach (var document in new[]
        {
            TokenDocument.Load(over),
            TokenDocument.Load(new MemoryStream(over)),
            TokenDocument.Load(Encoding.UTF8.GetString(over)),
        })
        {
            document.Errors.Select(e => (e.Kind, e.Severity, e.Path)).ShouldBe([(TokenErrorKind.FileTooLarge, TokenErrorSeverity.Error, (string?)null)]);
            document.Root.ShouldBeNull();
            document.ToUtf8Bytes().SequenceEqual(over).ShouldBeTrue();
        }
    }

    [Fact]
    public void MaxFileSize_raises_and_lowers_the_limit()
    {
        var bytes = Encoding.UTF8.GetBytes("{\"a\": {\"$type\": \"number\", \"$value\": 1}}");

        TokenDocument.Load(bytes, new TokenLoadOptions { MaxFileSize = bytes.Length }).Errors.ShouldBeEmpty();
        TokenDocument.Load(bytes, new TokenLoadOptions { MaxFileSize = bytes.Length - 1 }).Errors.Select(e => e.Kind).ShouldBe([TokenErrorKind.FileTooLarge]);
        TokenDocument.Load(Padded((16 * 1024 * 1024) + 1), new TokenLoadOptions { MaxFileSize = 32L * 1024 * 1024 }).Errors.ShouldBeEmpty();
    }

    // An edit is refused, the document unchanged, when its text would pass the document's limit.
    [Fact]
    public void An_edit_that_would_pass_the_limit_is_refused()
    {
        const string Json = "{\"a\": {\"$type\": \"number\", \"$value\": 1}}";
        var document = TokenDocument.Load(Json, new TokenLoadOptions { MaxFileSize = Json.Length + 10 });

        var result = document.SetDescription("a", new string('x', 20));

        result.Error.ShouldNotBeNull();
        result.Error.Kind.ShouldBe(TokenErrorKind.FileTooLarge);
        document.ToString().ShouldBe(Json);
        document.Options.MaxFileSize.ShouldBe(Json.Length + 10);
    }

    // A chain of exactly the limit resolves; the next token is AliasChainTooLong, and every token after it depends on it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_chain_past_the_default_length_is_AliasChainTooLong(bool pointers)
    {
        var limit = new TokenLoadOptions().MaxAliasChainLength;
        var resolved = TokenResolver.Resolve(TokenDocument.Load(Chain(limit + 3, pointers)));

        resolved.TryGet("t" + limit, out var last).ShouldBeTrue();
        last.IsBroken.ShouldBeFalse();
        last.Value!.Value.GetRawText().ShouldBe("5");
        resolved.Errors.Select(e => (e.Kind, e.Path)).ShouldBe([
            (TokenErrorKind.AliasChainTooLong, (string?)("t" + (limit + 1))),
            (TokenErrorKind.DependsOnBrokenToken, "t" + (limit + 2)),
            (TokenErrorKind.DependsOnBrokenToken, "t" + (limit + 3))], ignoreOrder: true);
    }

    [Fact]
    public void MaxAliasChainLength_raises_and_lowers_the_limit()
    {
        TokenResolver.Resolve(TokenDocument.Load(Chain(3, pointers: false), new TokenLoadOptions { MaxAliasChainLength = 2 }))
            .Errors.Select(e => (e.Kind, e.Path)).ShouldBe([(TokenErrorKind.AliasChainTooLong, (string?)"t3")]);
        TokenResolver.Resolve(TokenDocument.Load(Chain(5_000, pointers: false), new TokenLoadOptions { MaxAliasChainLength = 5_000 }))
            .Errors.ShouldBeEmpty();
    }

    // In a token set each token is held to the limit of the layer it is written in.
    [Fact]
    public void A_set_holds_each_token_to_its_own_layer_s_limit()
    {
        var set = new TokenSet();
        set.AddLayer(TokenDocument.Load(Chain(3, pointers: false), new TokenLoadOptions { MaxAliasChainLength = 10 }));
        set.AddLayer(TokenDocument.Load("{\"u\": {\"$value\": \"{t3}\"}}", new TokenLoadOptions { MaxAliasChainLength = 3 }));

        set.Errors.Select(e => (e.Kind, e.Path, e.LayerIndex)).ShouldBe([(TokenErrorKind.AliasChainTooLong, (string?)"u", 1)]);
        set.GetDouble("t3").ShouldBe(5);
    }

    // {"$type": "number", "t0": 5, "t1": {t0}, ... "tn": {t(n-1)}}, written last to first, by alias or whole-token pointer.
    private static string Chain(int links, bool pointers)
    {
        var json = new StringBuilder("{\"$type\": \"number\"");
        for (var i = links; i >= 1; i--)
        {
            json.Append(", \"t").Append(i).Append(pointers ? "\": {\"$ref\": \"#/t" : "\": {\"$value\": \"{t").Append(i - 1).Append(pointers ? "\"}" : "}\"}");
        }

        return json.Append(", \"t0\": {\"$value\": 5}}").ToString();
    }

    // "{" spaces "}": a valid empty document of exactly the given size in bytes.
    private static byte[] Padded(int size)
    {
        var bytes = new byte[size];
        bytes.AsSpan().Fill((byte)' ');
        bytes[0] = (byte)'{';
        bytes[size - 1] = (byte)'}';
        return bytes;
    }
}
