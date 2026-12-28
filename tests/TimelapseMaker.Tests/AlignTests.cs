using System.Numerics;
using Microsoft.Graphics.Canvas;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class AlignTests
{
    /// <summary>A photo of an endless wall with irregular blocks, seen shifted (in pixels), turned and enlarged.</summary>
    private static Task<string> Wall(TestFolder dir, string name, double dx, double dy, double degrees, double zoom, int seed = 1, int light = 0) =>
        dir.SaveAsync(name, 800, 600, (px, py) =>
        {
            var p = new Complex(px - 400 - dx, py - 300 - dy) / Complex.FromPolarCoordinates(zoom, degrees * Math.PI / 180);
            int value = 0;
            foreach (int size in new[] { 90, 37, 15 })
                value += (int)((uint)HashCode((int)Math.Floor(p.Real / size), (int)Math.Floor(p.Imaginary / size), size + seed) % 80);
            return (value + light, value + light, value + light);
        });

    private static int HashCode(int a, int b, int c)
    {
        uint h = unchecked((uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791));
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (int)(h & 0x7fffffff);
    }

    private static Complex Turn(AlignPose p) => new(p.Re, p.Im);

    [Fact]
    public async Task FindsShiftTurnAndScale()
    {
        using var dir = new TestFolder();
        (double X, double Y, double Degrees, double Zoom)[] views = [(0, 0, 0, 1), (40, -25, 4, 1.1), (-30, 10, -3, 0.9), (15, 30, 2, 1.2)];
        var images = new List<ImageItem>();
        for (int i = 0; i < views.Length; i++)
            images.Add(TestFolder.Item(await Wall(dir, $"{i}.png", views[i].X, views[i].Y, views[i].Degrees, views[i].Zoom, light: i * 12), new(2024, 1, 1 + i)));
        images.Add(TestFolder.Item(await Wall(dir, "other.png", 0, 0, 0, 1, seed: 999), new(2024, 2, 1)));
        images.Add(TestFolder.Item(dir.File("missing.png"), new(2024, 2, 2)));
        await Aligner.AlignAsync(images);

        Assert.All(images, i => Assert.True(i.AlignChecked));
        Assert.Null(images[4].Pose); // Another scene and an unreadable file.
        Assert.Null(images[5].Pose);
        // The same spot on the wall must land in the same place in every aligned photo.
        foreach (var spot in new[] { new Complex(0, 0), new(150, 80), new(-120, 100) })
        {
            var places = views.Select((v, i) =>
            {
                var seen = spot * Complex.FromPolarCoordinates(v.Zoom, v.Degrees * Math.PI / 180) + new Complex(v.X, v.Y);
                return Turn(images[i].Pose!) * seen / 800 + new Complex(images[i].Pose!.X, images[i].Pose!.Y);
            }).ToArray();
            foreach (var place in places) Assert.InRange((place - places[0]).Magnitude * 800, 0, 2.5);
        }
    }

    [Fact]
    public async Task DrawsPhotosInTheirAlignedPlace()
    {
        using var dir = new TestFolder();
        // A white square, 40 pixels off the center of the photo, on red.
        var path = await dir.SaveAsync("a.png", 320, 180, (x, y) => Math.Abs(x - 200) < 10 && Math.Abs(y - 90) < 10 ? (255, 255, 255) : (200, 0, 0));
        var s = new TimelapseSettings { AutoAlign = true, ShowDate = false, AlignEdges = AlignEdges.Background };
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        using var bitmap = await ImageLoader.LoadAsync(device, path, 320, 180, FitMode.Fit);
        foreach (var fit in Enum.GetValues<FitMode>())
        {
            s.FitMode = fit;
            var px = Render(device, s, new(bitmap, new AlignPose(1, 0, -40 / 320.0, 0)));
            Assert.Equal((255, 255, 255), px(160, 90)); // Shifted to the center.
            Assert.Equal((200, 0, 0), px(60, 20));
            if (fit != FitMode.BlurredBackground) Assert.Equal((0, 0, 0), px(310, 90)); // Left empty by the shift.
            Assert.Equal((255, 255, 255), Render(device, s, new(bitmap))(200, 90)); // Not aligned.
        }
        s.FitMode = FitMode.Fit;
        s.AlignEdges = AlignEdges.Blur;
        Assert.True(Render(device, s, new(bitmap, new AlignPose(1, 0, -40 / 320.0, 0)))(310, 90).Item1 > 150);
        s.AlignEdges = AlignEdges.Background;
        s.AlignZoom = 150;
        Assert.Equal((200, 0, 0), Render(device, s, new(bitmap, new AlignPose(1, 0, -40 / 320.0, 0)))(310, 90)); // Zoomed out of view.
    }

    internal static Func<int, int, (int, int, int)> Render(CanvasDevice device, TimelapseSettings s, Picture picture)
    {
        using var target = new CanvasRenderTarget(device, 320, 180, 96);
        using (var ds = target.CreateDrawingSession()) FrameRenderer.Draw(ds, 320, 180, s, picture, default, 0, null);
        return Reader(target);
    }

    internal static Func<int, int, (int, int, int)> Reader(CanvasRenderTarget target)
    {
        var bytes = target.GetPixelBytes();
        int width = (int)target.SizeInPixels.Width;
        return (x, y) => (bytes[(y * width + x) * 4 + 2], bytes[(y * width + x) * 4 + 1], bytes[(y * width + x) * 4]);
    }
}
