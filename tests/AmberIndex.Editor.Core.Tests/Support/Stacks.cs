using System.Text;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests.Support;

/// <summary>Opens a two-layer stack, a base file and an override file on top, through a faked file picker.</summary>
internal static class Stacks
{
    public const string BaseName = "base.tokens.json";
    public const string HardName = "hard.tokens.json";

    /// <summary>CRLF line endings, a comment and an odd number spelling, so a rewrite of the wrong bytes shows.</summary>
    public const string Base =
        "{\r\n  // tuning\r\n  \"Enemy\": {\r\n    \"$type\": \"number\",\r\n    \"$description\": \"Every enemy\",\r\n"
        + "    \"Speed\": { \"$value\": 120.0 },\r\n    \"Hp\": { \"$value\": 10, \"$description\": \"Hit points\" },\r\n"
        + "    \"Run\": { \"$value\": \"{Enemy.Speed}\" }\r\n  }\r\n}\r\n";

    /// <summary>Overrides Speed, adds Rage, and names the base's Hp.</summary>
    public const string Hard =
        "{\n\t\"Enemy\": {\n\t\t\"Speed\": { \"$value\": 150 },\n\t\t\"Rage\": { \"$value\": \"{Enemy.Hp}\" }\n\t}\n}\n";

    public static FakeFileAccess Files() => new FakeFileAccess().Returns(BaseName, Base, "base").Returns(HardName, Hard, "hard");

    public static async Task<EditorViewModel> OpenAsync(FakeFileAccess? files = null, FakePrompt? prompt = null)
    {
        files ??= Files();
        var editor = prompt is null ? new EditorViewModel(files) : new EditorViewModel(files, prompt);
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        return editor;
    }

    /// <summary>Returns the layer's current text.</summary>
    public static string Text(this EditorLayer layer) => Encoding.UTF8.GetString(layer.Document.ToUtf8Bytes());
}
