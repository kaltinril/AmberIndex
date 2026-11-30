using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Support;

/// <summary>
/// Runs an edit over an edit before/after pair under <c>Fixtures/Edits/</c> and checks the result byte for byte, in both
/// load modes, together with what every applied edit promises (T03.10.1): the tree's spans are exact and the edited
/// document is the model its saved bytes load as, with the same findings.
/// </summary>
internal static class EditPairs
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The variants of an LF pair <see cref="Variant"/> builds.</summary>
    public static readonly string[] VariantNames = ["LF", "CRLF", "CR", "BOM", "tabs"];

    public static byte[] Before(string name) => Fixture.ReadBytes("Edits/" + name + ".before.tokens.json");

    public static byte[] After(string name) => Fixture.ReadBytes("Edits/" + name + ".after.tokens.json");

    /// <summary>Applies <paramref name="edit"/> to the pair's before file and checks it gives the after file.</summary>
    public static void Check(string name, Func<TokenDocument, TokenEditResult> edit, bool lenientOnly = false) =>
        Check(name, Before(name), After(name), edit, lenientOnly);

    /// <summary>
    /// Applies <paramref name="edit"/> to <paramref name="before"/> and checks it gives <paramref name="after"/>, in both
    /// load modes, or only the lenient one for a file whose trailing commas <c>Strict</c> new text does not copy.
    /// </summary>
    public static void Check(string label, byte[] before, byte[] after, Func<TokenDocument, TokenEditResult> edit, bool lenientOnly = false)
    {
        foreach (var strict in lenientOnly ? new[] { false } : new[] { false, true })
        {
            var options = new TokenLoadOptions { Strict = strict };
            var document = TokenDocument.Load(before, options);
            var where = $"{label}, Strict = {strict}";

            var result = edit(document);

            result.Error.ShouldBeNull($"{where}: {result.Error?.Kind} {result.Error?.Message}");
            result.Applied.ShouldBeTrue(where);
            document.Version.ShouldBe(1, where);
            var edited = document.ToUtf8Bytes();
            Visible(edited).ShouldBe(Visible(after), where);
            edited.ShouldBe(after, where);

            TreeSpans.Check(document);
            var reloaded = TokenDocument.Load(after, options);
            Describe(document.Errors).ShouldBe(Describe(reloaded.Errors), where);
            ModelSnapshot.Of(document).ShouldBe(ModelSnapshot.Of(reloaded), where);
        }
    }

    /// <summary>Every pair name crossed with every variant name.</summary>
    public static TheoryData<string, string> WithVariants(IEnumerable<string> names)
    {
        var data = new TheoryData<string, string>();
        foreach (var name in names)
        {
            foreach (var variant in VariantNames)
            {
                data.Add(name, variant);
            }
        }

        return data;
    }

    /// <summary>
    /// Returns an LF-only pair rewritten as <paramref name="variant"/>: every LF as CRLF or CR, a UTF-8 BOM in front, or
    /// each leading two-space indent step as a tab. New text copies its neighbours, so the edit applied to the rewritten
    /// before file must give the rewritten after file.
    /// </summary>
    public static (byte[] Before, byte[] After) Variant(string name, string variant)
    {
        var before = Text(Before(name));
        var after = Text(After(name));
        foreach (var text in new[] { before, after })
        {
            text.ShouldNotContain("\r", Case.Sensitive, $"{name}: a variant pair is written with LF only");
            text.ShouldNotStartWith("\uFEFF", Case.Sensitive, $"{name}: a variant pair has no BOM");
        }

        return (Rewrite(before, variant), Rewrite(after, variant));
    }

    public static string[] Describe(IReadOnlyList<TokenError> errors) =>
        errors.Select(e => $"{e.Kind} {e.Severity} {e.Path} {e.Line}:{e.Column}").ToArray();

    public static string Text(byte[] bytes) => StrictUtf8.GetString(bytes);

    /// <summary>The text with line breaks and a BOM made visible, so a failed comparison shows where endings differ.</summary>
    public static string Visible(byte[] bytes) =>
        Text(bytes).Replace("\uFEFF", "<BOM>").Replace("\r", "\\r").Replace("\n", "\\n\n");

    private static byte[] Rewrite(string text, string variant)
    {
        var rewritten = variant switch
        {
            "LF" => text,
            "CRLF" => text.Replace("\n", "\r\n"),
            "CR" => text.Replace("\n", "\r"),
            "BOM" => "\uFEFF" + text,
            "tabs" => string.Join("\n", text.Split('\n').Select(Tabs)),
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown variant."),
        };

        return StrictUtf8.GetBytes(rewritten);
    }

    private static string Tabs(string line)
    {
        var spaces = 0;
        while (spaces < line.Length && line[spaces] == ' ')
        {
            spaces++;
        }

        spaces.ShouldBe(spaces / 2 * 2, $"the tabs variant needs two-space indent steps: '{line}'");
        return new string('\t', spaces / 2) + line.Substring(spaces);
    }
}
