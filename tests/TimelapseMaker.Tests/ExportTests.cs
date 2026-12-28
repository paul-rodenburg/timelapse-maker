using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using TimelapseMaker.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;

namespace TimelapseMaker.Tests;

/// <summary>
/// Exports run one at a time. Windows' own reader keeps videos open for a while, and deleting several of them at the
/// same moment could block forever.
/// </summary>
[CollectionDefinition(nameof(ExportTests), DisableParallelization = true)]
public sealed class ExportTests;

public abstract class ExportTestBase
{
    protected static readonly CultureInfo Dutch = new("nl-NL");

    // Top half in the given color, bottom half blue: reveals flipped and shifted frames.
    protected static async Task<List<ImageItem>> Images(TestFolder dir, params (int, int, int)[] tops)
    {
        var list = new List<ImageItem>();
        foreach (var top in tops)
            list.Add(TestFolder.Item(await dir.SaveAsync($"{list.Count}.png", 640, 360, (_, y) => y < 180 ? top : (0, 0, 200)),
                new DateTime(2024, 1, 1 + list.Count)));
        return list;
    }

    protected static async Task<(int R, int G, int B)[]> PixelsAsync(string video, double seconds, params (double X, double Y)[] points)
    {
        var clip = await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(video));
        var composition = new MediaComposition();
        composition.Clips.Add(clip);
        var v = clip.GetVideoEncodingProperties();
        using var image = await composition.GetThumbnailAsync(TimeSpan.FromSeconds(seconds), (int)v.Width, (int)v.Height, VideoFramePrecision.NearestFrame);
        var decoder = await BitmapDecoder.CreateAsync(image);
        var px = (await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new(),
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData();
        return points.Select(p =>
        {
            int i = ((int)(p.Y * decoder.PixelHeight) * (int)decoder.PixelWidth + (int)(p.X * decoder.PixelWidth)) * 4;
            return ((int)px[i + 2], (int)px[i + 1], (int)px[i]);
        }).ToArray();
    }

    // Thumbnails from MediaComposition are decoded with the wrong matrix (ffmpeg shows the files are exact), so only
    // check which channels are lit here. Nv12Tests covers the precise colors.
    protected static void Near((int R, int G, int B) expected, (int R, int G, int B) actual)
    {
        static (bool, bool, bool) Lit((int R, int G, int B) c) => (c.R > 100, c.G > 100, c.B > 100);
        Assert.True(Lit(expected) == Lit(actual), $"expected {expected}, got {actual}");
    }

    protected static async Task CheckExportAsync(VideoCodec codec, AspectRatio aspect, bool hardware)
    {
        using var dir = new TestFolder();
        var images = await Images(dir, (200, 0, 0), (0, 200, 0), (200, 200, 200));
        var s = new TimelapseSettings
        {
            Codec = codec, AspectRatio = aspect, Resolution = Resolution.P720, SecondsPerImage = 0.5,
            EndHoldSeconds = 0.5, ShowDate = false, FitMode = FitMode.Fill,
        };
        var output = dir.File("out.mp4");
        await File.WriteAllTextAsync(output, "old file to replace");
        double last = 0;
        Assert.Equal(0, await VideoExporter.ExportAsync(images, s, Dutch, output, new Sync(p => last = p), allowHardware: hardware));
        Assert.Equal(1, last);

        var clip = await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(output));
        Assert.InRange(clip.OriginalDuration.TotalSeconds, 1.95, 2.05);
        var v = clip.GetVideoEncodingProperties();
        Assert.Equal(s.FrameSize, ((int)v.Width, (int)v.Height));

        (int, int, int)[] tops = [(200, 0, 0), (0, 200, 0), (200, 200, 200)];
        for (int i = 0; i < 3; i++)
        {
            var px = await PixelsAsync(output, i * 0.5 + 0.25, (0.5, 0.2), (0.5, 0.8));
            Near(tops[i], px[0]);
            Near((0, 0, 200), px[1]);
        }
        Assert.Empty(Directory.GetFiles(dir.Path, "*.partial"));
    }

    protected sealed class Sync(Action<double> action) : IProgress<double>
    {
        public void Report(double value) => action(value);
    }
}

// Separate classes, because xUnit runs classes in parallel.
[Collection(nameof(ExportTests))]
public class H264ExportTests : ExportTestBase
{
    [Fact] public Task Exports_correct_picture_order_and_length() => CheckExportAsync(VideoCodec.H264, AspectRatio.Landscape16x9, hardware: true);
}

[Collection(nameof(ExportTests))]
public class HevcExportTests : ExportTestBase
{
    [Fact] public Task Exports_correct_picture_order_and_length() => CheckExportAsync(VideoCodec.Hevc, AspectRatio.Landscape16x9, hardware: true);
}

[Collection(nameof(ExportTests))]
public class PortraitExportTests : ExportTestBase
{
    [Fact] public Task Exports_correct_picture_order_and_length() => CheckExportAsync(VideoCodec.H264, AspectRatio.Portrait9x16, hardware: true);
}

[Collection(nameof(ExportTests))]
public class SoftwareExportTests : ExportTestBase
{
    [Fact] public Task Exports_correct_picture_order_and_length() => CheckExportAsync(VideoCodec.H264, AspectRatio.Landscape16x9, hardware: false);
}

[Collection(nameof(ExportTests))]
public class ExportFailureTests : ExportTestBase
{
    [Fact]
    public async Task Unreadable_image_repeats_the_previous_one()
    {
        using var dir = new TestFolder();
        var images = await Images(dir, (200, 0, 0), (0, 200, 0), (200, 200, 200));
        await File.WriteAllTextAsync(images[1].Path, "damaged after scanning");
        var s = new TimelapseSettings { Resolution = Resolution.P720, EndHoldSeconds = 0, ShowDate = false };
        Assert.Equal(1, await VideoExporter.ExportAsync(images, s, Dutch, dir.File("out.mp4")));
        Near((200, 0, 0), (await PixelsAsync(dir.File("out.mp4"), 0.75, (0.5, 0.2)))[0]);
    }

    [Fact]
    public async Task Cancelling_keeps_the_existing_file()
    {
        using var dir = new TestFolder();
        var images = await Images(dir, (200, 0, 0), (0, 200, 0));
        var output = dir.File("out.mp4");
        await File.WriteAllTextAsync(output, "keep me");
        using var cts = new CancellationTokenSource();
        var s = new TimelapseSettings { SecondsPerImage = 60, Resolution = Resolution.P720 };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            VideoExporter.ExportAsync(images, s, Dutch, output, new Sync(p => { if (p > 0.005) cts.Cancel(); }), cts.Token));
        Assert.Equal("keep me", await File.ReadAllTextAsync(output));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.partial"));
    }
}

public class Nv12Tests
{
    [Theory] // Reference values for BT.709 limited range.
    [InlineData(255, 255, 255, 235, 128, 128)]
    [InlineData(0, 0, 0, 16, 128, 128)]
    [InlineData(255, 0, 0, 63, 102, 240)]
    [InlineData(0, 255, 0, 173, 42, 26)]
    [InlineData(0, 0, 255, 32, 240, 118)]
    public void Converts_with_the_hd_color_matrix(byte r, byte g, byte b, byte y, byte u, byte v)
    {
        var bgra = Enumerable.Repeat(new[] { b, g, r, (byte)255 }, 4 * 2).SelectMany(p => p).ToArray();
        var expected = Enumerable.Repeat(y, 8).Concat(new[] { u, v, u, v }).ToArray();
        Assert.Equal(expected, Nv12.FromBgra(bgra, 4, 2));
    }
}
