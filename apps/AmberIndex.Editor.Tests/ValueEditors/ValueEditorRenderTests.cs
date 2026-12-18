using System;
using System.IO;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>
/// Every editor draws in both themes inside a details card. To look at them, set AMBERINDEX_EDITOR_SNAPSHOT_DIR to a
/// folder: each render is then also written there as <c>editors-&lt;sample&gt;-&lt;theme&gt;.png</c> (the only time these
/// tests touch the disk).
/// </summary>
public sealed class ValueEditorRenderTests
{
    public static TheoryData<string, string> Renders()
    {
        var data = new TheoryData<string, string>();
        foreach (var path in ValueEditorRoundTripTests.Paths)
        {
            data.Add(path, "light");
            data.Add(path, "dark");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Renders))]
    public Task Each_editor_draws_in_each_theme(string path, string theme) => Headless.Run(() =>
    {
        var editor = ValueEditorFactory.Create(ValueEditorRoundTripTests.TypeOf(path), Samples.Get(path)).ShouldNotBeNull();

        Render(editor, $"editors-{path}-{theme}.png", theme);
    });

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public Task The_color_picker_draws_in_each_theme(string theme) => Headless.Run(() =>
    {
        var editor = new ColorEditor(Samples.Get<TokenColor>("colorAlpha"));
        var picker = editor.Picker;
        editor.PickerFlyout.Content = null;
        picker.Color = ColorEditor.ToAvalonia(editor.TypedValue);

        // Avalonia's ColorSpectrum draws its gradient on a background task, so whether a frame holds it depends on timing:
        // the picker is drawn and checked, but not compared with a baseline.
        Render(picker, $"editors-colorpicker-{theme}.png", theme, width: 460, compareWithBaseline: false);
    });

    /// <summary>Draws <paramref name="content"/> in a details card, checks it drew something, and writes the PNG when asked.</summary>
    internal static void Render(Control content, string fileName, string theme, double width = 600, bool compareWithBaseline = true)
    {
        var card = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(20),
            Margin = new Thickness(16),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Child = content,
        };
        var window = new Window
        {
            Width = width,
            Height = 1200,
            Content = card,
            RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
        };
        window[!Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty] = window.GetResourceObservable("Amber.WindowBackground").ToBinding();
        window.Show();
        Ui.Settle();
        window.Height = Math.Ceiling(card.Bounds.Height + 32);
        Ui.Settle();

        content.Bounds.Width.ShouldBeGreaterThan(100);
        content.Bounds.Height.ShouldBeGreaterThan(20);
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var origin = content.TranslatePoint(default, window).ShouldNotBeNull();
        Ui.DistinctColors(frame, (int)origin.X, (int)origin.Y, (int)content.Bounds.Width, (int)Math.Min(content.Bounds.Height, frame.PixelSize.Height - origin.Y)).ShouldBeGreaterThan(8);

        if (Environment.GetEnvironmentVariable("AMBERINDEX_EDITOR_SNAPSHOT_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, fileName), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        if (compareWithBaseline)
        {
            Baselines.Check(frame, Path.GetFileNameWithoutExtension(fileName));
        }

        window.Close();
    }
}
