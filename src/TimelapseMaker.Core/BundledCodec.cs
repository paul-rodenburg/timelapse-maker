using System.Globalization;
using ImageMagick;

namespace TimelapseMaker.Core;

/// <summary>
/// Opens HEIC, AVIF and WebP photos when Windows cannot. Windows needs extensions from the Microsoft Store for them, and
/// not every computer has those.
/// </summary>
internal static class BundledCodec
{
    /// <summary>For tests: behave as on a computer without the extensions.</summary>
    public static bool WithoutWindows { get; set; }

    public static bool Supports(string path) => FormatOf(path) is not null;

    private static MagickFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".heic" or ".heif" => MagickFormat.Heic,
        ".avif" => MagickFormat.Avif,
        ".webp" => MagickFormat.WebP,
        _ => null,
    };

    /// <summary>Upright, in sRGB.</summary>
    public static DecodedImage Decode(string path, Func<double, double, double> scaleFor)
    {
        using var image = new MagickImage();
        using (var file = ImageLoader.Open(path)) image.Read(file, new MagickReadSettings { Format = FormatOf(path)!.Value });
        image.AutoOrient();
        if (image.GetColorProfile() is not null) image.TransformColorSpace(ColorProfiles.SRGB);

        int width = (int)image.Width, height = (int)image.Height;
        using var source = image.GetPixelsUnsafe();
        var pixels = source.ToByteArray(PixelMapping.BGRA)!;
        if (image.HasAlpha)
            for (int i = 0; i < pixels.Length; i += 4)
                for (int c = 0; c < 3; c++) pixels[i + c] = (byte)((pixels[i + c] * pixels[i + 3] + 127) / 255);

        double scale = scaleFor(width, height);
        var result = new DecodedImage(pixels, width, height);
        return scale >= 1 ? result : ImageLoader.Resize(result,
            Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    public static (DateTime? Taken, GeoPoint? Location) ReadMetadata(string path)
    {
        using var image = new MagickImage();
        using (var file = ImageLoader.Open(path))
        {
            var settings = new MagickReadSettings { Format = FormatOf(path)!.Value };
            if (settings.Format == MagickFormat.WebP) image.Read(file, settings); // Ping skips the EXIF data of WebP.
            else image.Ping(file, settings);
        }
        if (image.GetExifProfile() is not { } exif) return default;

        DateTime? taken = DateTime.TryParseExact(exif.GetValue(ExifTag.DateTimeOriginal)?.Value.Trim('\0', ' '), "yyyy:MM:dd HH:mm:ss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && ImageScanner.IsPlausible(date) ? date : null;
        if (Degrees(exif.GetValue(ExifTag.GPSLatitude)?.Value) is not { } latitude
            || Degrees(exif.GetValue(ExifTag.GPSLongitude)?.Value) is not { } longitude) return (taken, null);
        if (exif.GetValue(ExifTag.GPSLatitudeRef)?.Value.StartsWith('S') == true) latitude = -latitude;
        if (exif.GetValue(ExifTag.GPSLongitudeRef)?.Value.StartsWith('W') == true) longitude = -longitude;
        double? altitude = exif.GetValue(ExifTag.GPSAltitude)?.Value.ToDouble() * (exif.GetValue(ExifTag.GPSAltitudeRef)?.Value == 1 ? -1 : 1);
        return (taken, GeoPoint.Create(latitude, longitude, altitude));

        static double? Degrees(Rational[]? v) =>
            v is { Length: 3 } ? v[0].ToDouble() + v[1].ToDouble() / 60 + v[2].ToDouble() / 3600 : null;
    }
}
