using ImageMagick;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

/// <summary>Reads modern photo formats like a computer without extra extensions for Windows.</summary>
[Collection(nameof(BundledCodecTests))]
[CollectionDefinition(nameof(BundledCodecTests), DisableParallelization = true)] // Changes a switch for the whole process.
public sealed class BundledCodecTests : IDisposable
{
    public BundledCodecTests() => BundledCodec.WithoutWindows = true;
    public void Dispose() => BundledCodec.WithoutWindows = false;

    // A small HEIC photo is not here, because making one needs a licensed encoder. It is read by the same library as AVIF.
    [Theory]
    [InlineData("a.avif", MagickFormat.Avif)]
    [InlineData("a.webp", MagickFormat.WebP)]
    public async Task ReadsPhotosWithoutWindows(string name, MagickFormat format)
    {
        using var dir = new TestFolder();
        using (var image = new MagickImage(MagickColors.Red, 200, 100) { Quality = 95 })
        {
            using var right = new MagickImage(MagickColors.Blue, 100, 100);
            image.Composite(right, 100, 0);
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.DateTimeOriginal, "2024:05:06 07:08:09");
            exif.SetValue(ExifTag.GPSLatitudeRef, "S");
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(33), new Rational(30), new Rational(0)]);
            exif.SetValue(ExifTag.GPSLongitudeRef, "E");
            exif.SetValue(ExifTag.GPSLongitude, [new Rational(5), new Rational(30), new Rational(0)]);
            image.SetProfile(exif);
            image.Write(dir.File(name), format);
        }
        var item = await ImageScanner.ReadAsync(dir.File(name));
        Assert.Equal(new DateTime(2024, 5, 6, 7, 8, 9), item!.DateTaken);
        Assert.Equal(new GeoPoint(-33.5, 5.5, null), item.Location);

        var decoded = await ImageLoader.DecodeAsync(dir.File(name), (_, _) => 0.5);
        Assert.Equal((100, 50), (decoded.Width, decoded.Height));
        int left = (25 * 100 + 20) * 4, other = (25 * 100 + 80) * 4;
        Assert.True(decoded.Pixels[left + 2] > 200 && decoded.Pixels[left] < 50, "red");
        Assert.True(decoded.Pixels[other] > 200 && decoded.Pixels[other + 2] < 50, "blue");
    }

    [Fact]
    public async Task DamagedPhotosAreSkipped()
    {
        using var dir = new TestFolder();
        foreach (var name in new[] { "a.heic", "a.avif", "a.webp" })
        {
            await File.WriteAllTextAsync(dir.File(name), "not a photo");
            Assert.Null(await ImageScanner.ReadAsync(dir.File(name)));
        }
    }
}
