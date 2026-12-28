using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;

namespace TimelapseMaker.Core;

public sealed record ScanResult(List<ImageItem> Images, int Unreadable);

public static partial class ImageScanner
{
    public static readonly string[] Extensions =
        [".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".jxr", ".dng"];

    private static readonly HashSet<string> ExtensionSet = new(Extensions, StringComparer.OrdinalIgnoreCase);

    public static bool IsImage(string path) => ExtensionSet.Contains(Path.GetExtension(path));

    /// <summary>Lists the images in a folder without opening them.</summary>
    public static List<string> ListImages(string folder, bool recursive) =>
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
        }).Where(IsImage).ToList();

    public static async Task<ScanResult> ReadAllAsync(
        IReadOnlyCollection<string> files, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var images = new ConcurrentBag<ImageItem>();
        int done = 0, unreadable = 0;
        await Parallel.ForEachAsync(files,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
            async (file, _) =>
            {
                if (await ReadAsync(file) is { } item) images.Add(item);
                else Interlocked.Increment(ref unreadable);
                int d = Interlocked.Increment(ref done);
                if (d % 25 == 0 || d == files.Count) progress?.Report((d, files.Count));
            });
        return new([.. images], unreadable);
    }

    /// <summary>Reads one image's dates, or returns null when it is not a readable image.</summary>
    public static async Task<ImageItem?> ReadAsync(string path)
    {
        try
        {
            if (await ReadMetadataAsync(path) is not var (taken, location)) return null;
            var info = new FileInfo(path);
            return new ImageItem
            {
                Path = path,
                DateTaken = taken,
                FileNameDate = DateFromFileName(info.Name),
                FileCreated = info.CreationTime,
                FileModified = info.LastWriteTime,
                FileSize = info.Length,
                Location = location,
            };
        }
        catch (Exception) // Codecs report damaged files with many different exception types.
        {
            return null;
        }
    }

    /// <summary>Returns null, or throws, when the file is not a readable image.</summary>
    private static async Task<(DateTime? Taken, GeoPoint? Location)?> ReadMetadataAsync(string path)
    {
        if (RawImage.IsRaw(path)) return RawImage.ReadMetadata(path);
        try
        {
            if (!BundledCodec.WithoutWindows || !BundledCodec.Supports(path))
            {
                using var stream = ImageLoader.OpenRead(path);
                var decoder = await BitmapDecoder.CreateAsync(stream);
                return (await ReadDateTakenAsync(decoder), await ReadLocationAsync(decoder));
            }
        }
        catch (Exception) when (BundledCodec.Supports(path)) { } // The extension for this format may not be installed.
        return BundledCodec.ReadMetadata(path);
    }

    private static async Task<DateTime?> ReadDateTakenAsync(BitmapDecoder decoder)
    {
        // The raw EXIF text is the camera's own clock; prefer it over the time-zone-converted system property.
        const string original = "/app1/ifd/exif/{ushort=36867}";
        if (decoder.DecoderInformation.CodecId == BitmapDecoder.JpegDecoderId
            && await GetAsync(original) is string text
            && DateTime.TryParseExact(text.Trim('\0', ' '), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var exif)
            && IsPlausible(exif))
            return exif;

        return await GetAsync("System.Photo.DateTaken") is DateTimeOffset taken && IsPlausible(taken.LocalDateTime)
            ? taken.LocalDateTime
            : null;

        async Task<object?> GetAsync(string name) => (await ReadPropertiesAsync(decoder, name)).GetValueOrDefault(name);
    }

    private static async Task<GeoPoint?> ReadLocationAsync(BitmapDecoder decoder)
    {
        // Read from the EXIF data itself: Windows leaves System.GPS.Latitude and Longitude empty here.
        foreach (var root in new[] { "/app1/ifd/gps", "/ifd/gps" }) // JPEG, and TIFF or HEIF.
        {
            string Tag(int number) => $"{root}/{{ushort={number}}}";
            var p = await ReadPropertiesAsync(decoder, [.. Enumerable.Range(1, 6).Select(Tag)]);
            object? Get(int number) => p.GetValueOrDefault(Tag(number));
            if (Degrees(Get(2), Get(1), "S") is not { } latitude || Degrees(Get(4), Get(3), "W") is not { } longitude) continue;
            double? altitude = Get(6) is ulong a ? Rational(a) * (Get(5) is byte and 1 ? -1 : 1) : null;
            return GeoPoint.Create(latitude, longitude, altitude);
        }
        return null;

        // The numerator is in the low 32 bits and the denominator in the high ones.
        static double Rational(ulong v) => (uint)v / (double)(v >> 32);
        static double? Degrees(object? value, object? hemisphere, string negative)
        {
            if (value is not ulong[] { Length: 3 } v) return null;
            double degrees = Rational(v[0]) + Rational(v[1]) / 60 + Rational(v[2]) / 3600;
            return !double.IsFinite(degrees) ? null : hemisphere as string == negative ? -degrees : degrees;
        }
    }

    private static async Task<Dictionary<string, object?>> ReadPropertiesAsync(BitmapDecoder decoder, params string[] names)
    {
        try
        {
            var found = await decoder.BitmapProperties.GetPropertiesAsync(names);
            return found.ToDictionary(p => p.Key, p => (object?)p.Value.Value);
        }
        catch (Exception) { return []; } // Properties not supported by this format.
    }

    internal static bool IsPlausible(DateTime d) => d.Year is >= 1900 and < 2200;

    /// <summary>Recognizes names such as IMG_20240131_142530.jpg, IMG-20240131-WA0001.jpg and 2024-01-31 14.25.30.png.</summary>
    public static DateTime? DateFromFileName(string name)
    {
        var m = FileNameDateRegex().Match(name);
        if (!m.Success) return null;
        int Get(string g) => m.Groups[g].Success ? int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        int y = Get("y"), mo = Get("m"), d = Get("d");
        return d <= DateTime.DaysInMonth(y, mo) ? new DateTime(y, mo, d, Get("h"), Get("i"), Get("s")) : null;
    }

    [GeneratedRegex(@"(?<!\d)(?<y>(?:19|20)\d\d)(?<sep>[-_.]?)(?<m>0[1-9]|1[0-2])\k<sep>(?<d>0[1-9]|[12]\d|3[01])(?:(?:[-_. T]{0,3}|\s(?:at|om)\s)(?<h>[01]\d|2[0-3])[-_.]?(?<i>[0-5]\d)[-_.]?(?<s>[0-5]\d)(?=\D|\d{3}(?:\D|$)|$)|(?!\d))",
        RegexOptions.CultureInvariant)]
    private static partial Regex FileNameDateRegex();
}
