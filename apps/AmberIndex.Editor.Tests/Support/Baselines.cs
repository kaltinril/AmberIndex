using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Shouldly;

namespace AmberIndex.Editor.Tests.Support;

/// <summary>
/// The visual regression check (F19.8): every frame a snapshot test draws is compared with its committed baseline,
/// <c>Baselines/&lt;name&gt;.png</c> embedded in this assembly, and fails when more than <see cref="MaxChangedPixels"/>
/// pixels differ by more than <see cref="ChannelTolerance"/> in any channel.
/// </summary>
/// <remarks>
/// It runs on Linux only, where CI runs the editor's tests: text is shaped and rasterized by the operating system's font
/// stack, so a frame drawn on Windows or macOS differs from the Linux baseline in every glyph. On Linux the tests draw
/// paths and values in the bundled Inter instead of the system's monospace face (<see cref="TestAppBuilder"/>), so every
/// font comes from a package and the frames do not depend on the machine's fonts.
/// <para>
/// <c>AMBERINDEX_UPDATE_BASELINES</c> set to a folder writes every frame there as its new baseline instead of comparing;
/// copy them into <c>apps/AmberIndex.Editor.Tests/Baselines/</c> after looking at them. <c>AMBERINDEX_BASELINE_DIFFS</c>
/// set to a folder writes, for a frame that fails, the frame drawn (<c>&lt;name&gt;.actual.png</c>) and a mask of the
/// pixels that differ (<c>&lt;name&gt;.diff.png</c>); CI uploads that folder when the tests fail.
/// </para>
/// </remarks>
internal static class Baselines
{
    /// <summary>The largest difference in one channel (0 to 255) that still counts as the same pixel: anti-aliasing noise.</summary>
    public const int ChannelTolerance = 24;

    /// <summary>
    /// How many pixels may differ: none of a frame's controls is smaller than this, so a moved, resized, added or removed
    /// control, or changed text, fails.
    /// </summary>
    public const int MaxChangedPixels = 40;

    /// <summary>Gets whether frames are compared: on Linux only.</summary>
    public static bool Enabled => OperatingSystem.IsLinux();

    /// <summary>Compares a drawn frame with its baseline, or writes it as the new baseline (see the remarks).</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="name">The baseline's name, without <c>.png</c>; unique across the snapshot tests.</param>
    public static void Check(Bitmap frame, string name)
    {
        if (!Enabled)
        {
            return;
        }

        // Both sides go through PNG, so the comparison sees the pixels a baseline file holds, in one pixel format.
        using var encoded = new MemoryStream();
        frame.Save(encoded, PngBitmapEncoderOptions.Default);
        if (Environment.GetEnvironmentVariable("AMBERINDEX_UPDATE_BASELINES") is { Length: > 0 } updates)
        {
            Directory.CreateDirectory(updates);
            File.WriteAllBytes(Path.Combine(updates, name + ".png"), encoded.ToArray());
            return;
        }

        using var stored = typeof(Baselines).Assembly.GetManifestResourceStream("Baselines/" + name + ".png")
            ?? throw new ShouldAssertException(
                $"The frame '{name}' has no baseline. Run the editor's tests on Linux with AMBERINDEX_UPDATE_BASELINES set to a "
                + "folder, look at the frame, and commit it as apps/AmberIndex.Editor.Tests/Baselines/" + name + ".png.");
        encoded.Position = 0;
        using var actual = WriteableBitmap.Decode(encoded);
        using var expected = WriteableBitmap.Decode(stored);
        actual.PixelSize.ShouldBe(expected.PixelSize, $"The frame '{name}' is not the size of its baseline.");

        var (changed, diff) = Compare(actual, expected);
        if (changed <= MaxChangedPixels)
        {
            diff?.Dispose();
            return;
        }

        if (Environment.GetEnvironmentVariable("AMBERINDEX_BASELINE_DIFFS") is { Length: > 0 } diffs)
        {
            Directory.CreateDirectory(diffs);
            File.WriteAllBytes(Path.Combine(diffs, name + ".actual.png"), encoded.ToArray());
            diff!.Save(Path.Combine(diffs, name + ".diff.png"), PngBitmapEncoderOptions.Default);
        }

        diff?.Dispose();
        throw new ShouldAssertException(
            $"The frame '{name}' differs from its baseline in {changed} pixels (at most {MaxChangedPixels} may). If the change "
            + "is intended, update the baseline (Baselines.cs explains how); AMBERINDEX_BASELINE_DIFFS shows what changed.");
    }

    // Counts the pixels that differ beyond the tolerance and draws them red over a faded copy of the baseline.
    private static (int Changed, WriteableBitmap? Diff) Compare(WriteableBitmap actual, WriteableBitmap expected)
    {
        using var a = actual.Lock();
        using var e = expected.Lock();
        a.Format.ShouldBe(e.Format);
        var width = a.Size.Width;
        var height = a.Size.Height;
        var rowA = new byte[width * 4];
        var rowE = new byte[width * 4];
        var mask = new byte[width * height * 4];
        var changed = 0;
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(a.Address + (y * a.RowBytes), rowA, 0, rowA.Length);
            Marshal.Copy(e.Address + (y * e.RowBytes), rowE, 0, rowE.Length);
            for (var x = 0; x < width; x++)
            {
                var i = x * 4;
                var differs = false;
                for (var c = 0; c < 4; c++)
                {
                    differs |= Math.Abs(rowA[i + c] - rowE[i + c]) > ChannelTolerance;
                }

                var m = ((y * width) + x) * 4;
                if (differs)
                {
                    changed++;
                }

                // The same byte order as the frames (Bgra8888 or Rgba8888); red and blue swap with it, so the mark is a
                // channel-symmetric magenta on a faded gray copy.
                var gray = (byte)(((rowE[i] + rowE[i + 1] + rowE[i + 2]) / 3 / 3) + 170);
                mask[m] = differs ? (byte)255 : gray;
                mask[m + 1] = differs ? (byte)0 : gray;
                mask[m + 2] = differs ? (byte)255 : gray;
                mask[m + 3] = 255;
            }
        }

        if (changed <= MaxChangedPixels)
        {
            return (changed, null);
        }

        var diff = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), a.Format, AlphaFormat.Opaque);
        using (var d = diff.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(mask, y * width * 4, d.Address + (y * d.RowBytes), width * 4);
            }
        }

        return (changed, diff);
    }
}
