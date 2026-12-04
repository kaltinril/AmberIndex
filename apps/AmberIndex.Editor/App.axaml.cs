namespace AmberIndex.Editor;

using Avalonia;
using Avalonia.Markup.Xaml;

/// <summary>The editor's application: the Fluent theme with the editor's palette, icons and styles.</summary>
public sealed partial class App : Application
{
    /// <inheritdoc/>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
