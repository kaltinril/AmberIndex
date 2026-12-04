using Avalonia;
using Avalonia.Headless;
using AmberIndex.Editor.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

// One UI thread serves every test; running them one at a time keeps one test's awaits from interleaving with another's.
[assembly: Xunit.CollectionBehavior(Xunit.CollectionBehavior.CollectionPerAssembly)]

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The editor's own App on Avalonia's headless platform, drawn with Skia as the desktop head draws it, so layout, text
/// and rendered frames are real while no window is shown.
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
