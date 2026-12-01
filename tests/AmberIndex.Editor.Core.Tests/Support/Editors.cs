using System.Threading.Tasks;
using Xunit;

namespace AmberIndex.Editor.Core.Tests.Support;

/// <summary>Opens token JSON in a new <see cref="EditorViewModel"/> through a faked file picker.</summary>
internal static class Editors
{
    public static async Task<EditorViewModel> OpenAsync(string json, string name = "game.tokens.json")
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns(name, json));
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        return editor;
    }
}
