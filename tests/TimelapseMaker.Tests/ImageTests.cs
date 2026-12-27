using Microsoft.Graphics.Canvas;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class ImageTests
{
    [Fact]
    public async Task Scans_dates_and_skips_damaged_files()
    {
        using var dir = new TestFolder();
        var taken = new DateTime(2021, 7, 14, 23, 30, 5);
        await dir.SaveAsync("a.jpg", 20, 10, (_, _) => (200, 0, 0), taken);
        await dir.SaveAsync("IMG_20200102_030405.png", 20, 10, (_, _) => (0, 200, 0));
        Directory.CreateDirectory(dir.File("sub"));
        await dir.SaveAsync(@"sub\#100% x.jpg", 20, 10, (_, _) => (0, 0, 200));
        await File.WriteAllTextAsync(dir.File("broken.jpg"), "not an image");
        await File.WriteAllTextAsync(dir.File("notes.txt"), "ignored");

        var flat = await ImageScanner.ReadAllAsync(ImageScanner.ListImages(dir.Path, false));
        Assert.Equal((2, 1), (flat.Images.Count, flat.Unreadable));
        Assert.Equal((taken, DateOrigin.DateTaken), flat.Images.Single(i => i.Name == "a.jpg").GetDate(DateSource.Auto));
        Assert.Equal((new DateTime(2020, 1, 2, 3, 4, 5), DateOrigin.FileName),
            flat.Images.Single(i => i.Name.StartsWith("IMG")).GetDate(DateSource.Auto));
        Assert.Equal(3, (await ImageScanner.ReadAllAsync(ImageScanner.ListImages(dir.Path, true))).Images.Count);
    }

    [Fact]
    public async Task Loads_sideways_photos_upright_and_scaled()
    {
        using var dir = new TestFolder();
        // Orientation 6: rotate 90 degrees clockwise for display, so the left side ends up on top.
        var path = await dir.SaveAsync("r.jpg", 400, 200, (x, _) => x < 200 ? (255, 0, 0) : (0, 0, 255), orientation: 6);
        using var device = new CanvasDevice(true);
        using var bmp = (await ImageLoader.LoadAsync(device, path, 100, 100, FitMode.Fit))!;
        Assert.Equal((50u, 100u), (bmp.SizeInPixels.Width, bmp.SizeInPixels.Height));
        Assert.True(bmp.GetPixelColors(25, 10, 1, 1)[0].R > 200);
        Assert.True(bmp.GetPixelColors(25, 90, 1, 1)[0].B > 200);
        using var fill = (await ImageLoader.LoadAsync(device, path, 100, 100, FitMode.Fill))!;
        Assert.Equal((100u, 200u), (fill.SizeInPixels.Width, fill.SizeInPixels.Height));
    }

    [Fact]
    public async Task Jpeg_orientation_matches_windows_for_every_exif_value()
    {
        using var dir = new TestFolder();
        for (ushort o = 1; o <= 8; o++)
        {
            var path = await dir.SaveAsync($"{o}.jpg", 64, 32, (x, y) => (x < 32 ? 220 : 20, y < 16 ? 220 : 20, 20), orientation: o);
            var other = dir.File($"{o}.bin"); // Unknown extension: goes through the Windows decoder.
            File.Copy(path, other);
            var a = await ImageLoader.DecodeAsync(path, (_, _) => 1);
            var b = await ImageLoader.DecodeAsync(other, (_, _) => 1);
            Assert.Equal((b.Width, b.Height), (a.Width, a.Height));
            Assert.True(a.Pixels.Zip(b.Pixels).All(p => Math.Abs(p.First - p.Second) < 12), $"orientation {o}");
        }
    }

    // A house-like scene; light and shift simulate another time of day and a moved camera.
    private static Func<int, int, (int, int, int)> Scene(double light = 1, int shift = 0) => (x, y) =>
    {
        x += shift;
        var c = y < 120 ? (120, 170, 230) : (70, 130, 60);
        if (x is > 100 and < 200 && y is > 80 and < 180) c = (170, 90, 70);
        if (y is > 40 and <= 80 && Math.Abs(x - 150) < (y - 40) * 1.5) c = (90, 40, 40);
        if (x is > 135 and < 160 && y is > 130 and < 180) c = (50, 40, 30);
        if (x is > 260 and < 275 && y is > 90 and < 180) c = (80, 60, 40);
        if ((x - 267) * (x - 267) + (y - 80) * (y - 80) < 900) c = (40, 100, 40);
        return ((int)(c.Item1 * light), (int)(c.Item2 * light), (int)(c.Item3 * light));
    };

    [Fact]
    public async Task Similarity_separates_same_scene_from_others()
    {
        using var dir = new TestFolder();
        var items = new List<ImageItem>
        {
            TestFolder.Item(await dir.SaveAsync("ref.jpg", 320, 240, Scene()), default),
            TestFolder.Item(await dir.SaveAsync("same.jpg", 320, 240, Scene()), default),
            TestFolder.Item(await dir.SaveAsync("dusk.jpg", 320, 240, Scene(0.45)), default),
            TestFolder.Item(await dir.SaveAsync("moved.jpg", 320, 240, Scene(0.9, 12)), default),
            TestFolder.Item(await dir.SaveAsync("stripes.jpg", 320, 240, (x, y) => (x + y) / 20 % 2 == 0 ? (240, 200, 40) : (120, 20, 120)), default),
            TestFolder.Item(await dir.SaveAsync("circle.jpg", 320, 240, (x, y) => (x - 160) * (x - 160) + (y - 120) * (y - 120) < 8000 ? (230, 230, 230) : (30, 30, 30)), default),
        };
        await SimilarityScorer.EnsureFeaturesAsync(items, null, default);
        SimilarityScorer.Score(items, [items[0]], MatchMode.Balanced, true);
        var scores = string.Join(", ", items.Select(i => $"{i.Name} {i.Similarity:P0}"));
        Assert.True(items[1].Similarity > 0.98, scores);
        Assert.True(items[2].Similarity > 0.6 && items[3].Similarity > 0.6, scores);
        Assert.True(items[4].Similarity < 0.5 && items[5].Similarity < 0.5, scores);

        SimilarityScorer.Score(items, [items[0], items[5]], MatchMode.Balanced, true);
        Assert.True(items[5].Similarity > 0.98); // The best reference counts.
        SimilarityScorer.Score(items, [], MatchMode.Balanced, true);
        Assert.All(items, i => Assert.Null(i.Similarity));
    }
}
