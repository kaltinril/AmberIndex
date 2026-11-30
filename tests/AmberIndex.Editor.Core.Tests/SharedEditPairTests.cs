using System.IO;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F04.6 (T04.6.2): a value edit made through the editor gives the after file of Phase 03's edit before/after pair, byte
/// for byte, so the editor writes exactly what the library call does.
/// </summary>
public sealed class SharedEditPairTests
{
    [Theory]
    [InlineData("set-int", "Enemy.Speed", "140")]
    [InlineData("set-double", "Enemy.Spread", "0.35")]
    [InlineData("set-double-exponent", "Enemy.Spread", "1e21")]
    [InlineData("set-crlf-bom", "water.submersion", "0.5")]
    [InlineData("set-over-alias", "spacing.gap", "8")]
    [InlineData("set-commented", "Enemy.Speed", "95.5")]
    [InlineData("set-root-token", "accent.$root", "-2.5")]
    [InlineData("set-raw-color", "brand.primary", """{ "colorSpace": "srgb", "components": [0, 0.5, 1], "alpha": 0.5 }""")]
    [InlineData("set-raw-boolean", "flags.godMode", "true")]
    public async Task An_edit_through_the_editor_gives_the_pair_s_after_file(string pair, string path, string text)
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns(pair, Read(pair + ".before")));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select(path).ShouldBeTrue();

        editor.EditValue(text).ShouldBeTrue(editor.EditMessage);

        editor.Document.ShouldNotBeNull().ToUtf8Bytes().ShouldBe(Read(pair + ".after"));
    }

    private static byte[] Read(string name)
    {
        using var stream = typeof(SharedEditPairTests).Assembly.GetManifestResourceStream("Edits/" + name + ".tokens.json").ShouldNotBeNull(name);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
