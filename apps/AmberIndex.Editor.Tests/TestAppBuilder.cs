using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using AmberIndex.Editor.Tests;
using AmberIndex.Editor.Tests.Support;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

// One UI thread serves every test; running them one at a time keeps one test's awaits from interleaving with another's.
[assembly: Xunit.CollectionBehavior(Xunit.CollectionBehavior.CollectionPerAssembly)]

namespace AmberIndex.Editor.Tests;

/// <summary>
/// The editor's own App on Avalonia's headless platform, drawn with Skia as the desktop head draws it, so layout, text
/// and rendered frames are real while no window is shown. Where frames are compared with their baselines (Linux), paths
/// and values are drawn in the bundled Inter instead of the system's monospace face, so no frame depends on the
/// machine's fonts (<see cref="Baselines"/>).
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .AfterSetup(builder =>
        {
            if (Baselines.Enabled)
            {
                builder.Instance!.Resources["Amber.MonoFont"] = new FontFamily("fonts:Inter#Inter, $Default");
            }
        });
}
