using System.Text;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class DngTests
{
    /// <summary>Writes the raw data of a camera with a red, a green and a blue vertical band.</summary>
    internal static string Save(TestFolder dir, string name, int w = 240, int h = 160, double latitude = -33.5, ushort orientation = 1)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write(0u); // Position of the directory, filled in at the end.
        uint Put(Action write) { uint at = (uint)data.Position; write(); if (data.Position % 2 == 1) writer.Write((byte)0); return at; }
        uint Rationals(params (int, int)[] v) => Put(() => { foreach (var (a, b) in v) { writer.Write(a); writer.Write(b); } });
        uint Directory(params (int Tag, int Type, int Count, uint Value)[] entries) => Put(() =>
        {
            writer.Write((ushort)entries.Length);
            foreach (var (tag, type, count, value) in entries.OrderBy(e => e.Tag))
            {
                writer.Write((ushort)tag); writer.Write((ushort)type); writer.Write(count); writer.Write(value);
            }
            writer.Write(0u);
        });
        uint Text(string s) => Put(() => writer.Write(Encoding.ASCII.GetBytes(s + "\0")));

        uint pixels = Put(() =>
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int color = (y % 2, x % 2) switch { (0, 0) => 0, (1, 1) => 2, _ => 1 }; // RGGB
                    writer.Write((ushort)(x * 3 / w == color ? 12000 : 400));
                }
        });
        uint exif = Directory((36867, 2, 20, Text("2024:05:06 07:08:09")));
        uint gps = Directory((1, 2, 2, latitude < 0 ? 'S' : (uint)'N'), (3, 2, 2, 'E'),
            (2, 5, 3, Rationals(((int)Math.Abs(latitude), 1), ((int)(Math.Abs(latitude) % 1 * 60), 1), (0, 1))),
            (4, 5, 3, Rationals((5, 1), (30, 1), (0, 1))), (6, 5, 1, Rationals((25, 2))));
        uint camera = Text("Test Camera");
        // The camera sees colors as sRGB does; this is the matrix from XYZ to sRGB.
        uint matrix = Rationals((32406, 10000), (-15372, 10000), (-4986, 10000), (-9689, 10000), (18758, 10000), (415, 10000),
            (557, 10000), (-2040, 10000), (10570, 10000));
        uint directory = Directory((254, 4, 1, 0), (256, 4, 1, (uint)w), (257, 4, 1, (uint)h), (258, 3, 1, 16), (259, 3, 1, 1),
            (262, 3, 1, 32803), (271, 2, 12, camera), (272, 2, 12, camera), (273, 4, 1, pixels), (274, 3, 1, orientation), (277, 3, 1, 1),
            (278, 4, 1, (uint)h), (279, 4, 1, (uint)(w * h * 2)), (33421, 3, 2, 0x00020002), (33422, 1, 4, 0x02010100),
            (34665, 4, 1, exif), (34853, 4, 1, gps), (50706, 1, 4, 0x00000401), (50708, 2, 12, camera), (50717, 4, 1, 16383),
            (50721, 10, 9, matrix), (50728, 5, 3, Rationals((1, 1), (1, 1), (1, 1))), (50778, 3, 1, 21));
        data.Position = 4;
        writer.Write(directory);
        File.WriteAllBytes(dir.File(name), data.ToArray());
        return dir.File(name);
    }

    [Theory]
    [InlineData(240)]
    [InlineData(80)]
    public async Task DevelopsColors(int width)
    {
        using var dir = new TestFolder();
        var image = await ImageLoader.DecodeAsync(Save(dir, "é.dng"), (w, _) => width / w);
        Assert.InRange(image.Width, width - 2, width + 2);
        for (int band = 0; band < 3; band++)
        {
            int i = (image.Height / 2 * image.Width + (int)((band + 0.5) * image.Width / 3)) * 4;
            int[] rgb = [image.Pixels[i + 2], image.Pixels[i + 1], image.Pixels[i]];
            Assert.True(rgb[band] == rgb.Max() && rgb[band] > 150 && rgb.Order().ElementAt(1) < 130, $"band {band}: {string.Join(" ", rgb)}");
        }
    }

    [Fact]
    public async Task TurnsUpright()
    {
        using var dir = new TestFolder();
        var image = await ImageLoader.DecodeAsync(Save(dir, "a.dng", orientation: 6), (_, _) => 1);
        Assert.True(image.Height > image.Width);
    }

    [Fact]
    public async Task ReadsDateAndPlace()
    {
        using var dir = new TestFolder();
        var item = await ImageScanner.ReadAsync(Save(dir, "a.DNG"));
        Assert.Equal(new DateTime(2024, 5, 6, 7, 8, 9), item!.DateTaken);
        Assert.Equal(new GeoPoint(-33.5, 5.5, 12.5), item.Location);
    }

    [Fact]
    public async Task DamagedFilesAreSkipped()
    {
        using var dir = new TestFolder();
        await File.WriteAllTextAsync(dir.File("text.dng"), "This is not a photo at all.");
        await File.WriteAllBytesAsync(dir.File("empty.dng"), []);
        await File.WriteAllBytesAsync(dir.File("header.dng"), [(byte)'I', (byte)'I', 42, 0, 255, 255, 255, 127]);
        foreach (var file in Directory.GetFiles(dir.Path)) Assert.Null(await ImageScanner.ReadAsync(file));
        // Cut off after the metadata would be gone too, so damage the reference to the pixels instead.
        var bytes = await File.ReadAllBytesAsync(Save(dir, "a.dng"));
        await File.WriteAllBytesAsync(dir.File("cut.dng"), bytes[..(bytes.Length / 2)]);
        await Assert.ThrowsAnyAsync<Exception>(() => ImageLoader.DecodeAsync(dir.File("cut.dng"), (_, _) => 1));
    }

    private static readonly DateTime Shot = new(2024, 5, 6, 7, 8, 9); // The date in the DNG files.

    private static Task Jpeg(TestFolder dir, string name, DateTime? taken = null) => dir.SaveAsync(name, 60, 40, (_, _) => (200, 0, 0), taken);

    private static async Task<(Project Project, string[] Names)> AddAsync(TestFolder dir, params string[] sources)
    {
        var project = new Project();
        await project.AddAsync(sources.Select(s => new PhotoSource(dir.File(s), Directory.Exists(dir.File(s)), true)));
        return (project, Names(dir, project));
    }

    private static string[] Names(TestFolder dir, Project project) => [.. project.Images.Select(i => Path.GetRelativePath(dir.Path, i.Path)).Order()];

    [Fact]
    public async Task JpegWinsInOneFolderAndWhenPickedByHand()
    {
        using var dir = new TestFolder();
        await Jpeg(dir, "a.JPG"); // Without a date: next to each other the name is enough.
        foreach (var name in new[] { "a.DNG", "b.dng" }) Save(dir, name);
        await Jpeg(dir, "c.jpg");
        Assert.Equal(["a.JPG", "b.dng", "c.jpg"], (await AddAsync(dir, "")).Names);
        Assert.Equal(["a.JPG", "b.dng"], (await AddAsync(dir, "a.DNG", "b.dng", "a.JPG")).Names);
        Assert.Equal(["a.DNG"], (await AddAsync(dir, "a.DNG")).Names); // Only the DNG was asked for.
    }

    [Fact]
    public async Task JpegWinsInSeparateFoldersOnlyForTheSameShot()
    {
        using var dir = new TestFolder();
        foreach (var name in new[] { "raw", "jpg" }) Directory.CreateDirectory(dir.File(name));
        foreach (var name in new[] { @"raw\same.dng", @"raw\reused.dng", @"raw\undated.dng" }) Save(dir, name);
        await Jpeg(dir, @"jpg\SAME.jpg", Shot);
        await Jpeg(dir, @"jpg\reused.jpg", Shot.AddDays(1));
        await Jpeg(dir, @"jpg\undated.jpg");
        Assert.Equal([@"jpg\reused.jpg", @"jpg\SAME.jpg", @"jpg\undated.jpg", @"raw\reused.dng", @"raw\undated.dng"], (await AddAsync(dir, "")).Names);
    }

    [Fact]
    public async Task LaterJpegTakesThePlaceOfTheDng()
    {
        using var dir = new TestFolder();
        foreach (var name in new[] { "a.dng", "b.dng" }) Save(dir, name);
        var (project, _) = await AddAsync(dir, "");
        var a = project.Images.Single(i => i.Name == "a.dng");
        (a.Manual, a.Locked, a.Accepted, a.Similarity) = (ManualChoice.Exclude, true, true, 0.8);
        await Jpeg(dir, "a.jpg", Shot);
        var result = await project.CheckForNewAsync();
        Assert.Equal((0, 1), (result.Added.Count, result.Replaced));
        Assert.Equal(["a.jpg", "b.dng"], Names(dir, project));
        var jpeg = project.Images.Single(i => i.Name == "a.jpg");
        Assert.Equal((ManualChoice.Exclude, true, true, 0.8, 1), (jpeg.Manual, jpeg.Locked, jpeg.Accepted, jpeg.Similarity, jpeg.Batch));
        result = await project.CheckForNewAsync();
        Assert.Equal((0, 0), (result.Added.Count, result.Replaced));
    }

    [Fact]
    public async Task ProjectsThatHaveBothAreCleanedUp()
    {
        using var dir = new TestFolder();
        await Jpeg(dir, "a.jpg", Shot);
        var (project, _) = await AddAsync(dir, "");
        project.Images.Add((await ImageScanner.ReadAsync(Save(dir, "a.dng")))!);
        Assert.Equal(1, (await project.CheckForNewAsync()).Replaced);
        Assert.Equal(["a.jpg"], Names(dir, project));
    }

    [Fact]
    public async Task DngIsUsedWhenTheJpegIsDamaged()
    {
        using var dir = new TestFolder();
        Save(dir, "a.dng");
        await File.WriteAllTextAsync(dir.File("a.jpg"), "damaged");
        Assert.Equal(["a.dng"], (await AddAsync(dir, "")).Names);
    }
}
