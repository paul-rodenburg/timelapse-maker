using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;

namespace TimelapseMaker.Core;

public sealed record ScanResult(List<ImageItem> Images, int Unreadable);

public static partial class ImageScanner
{
    public static readonly string[] Extensions =
        [".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".jxr"];

    private static readonly HashSet<string> ExtensionSet = new(Extensions, StringComparer.OrdinalIgnoreCase);

    public static bool IsImage(string path) => ExtensionSet.Contains(Path.GetExtension(path));

    public static async Task<ScanResult> ScanAsync(
        string folder, bool recursive, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var files = await Task.Run(() => Directory.EnumerateFiles(folder, "*", new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
        }).Where(IsImage).ToList(), ct);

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
            var info = new FileInfo(path);
            using var stream = ImageLoader.OpenRead(path);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            return new ImageItem
            {
                Path = path,
                DateTaken = await ReadDateTakenAsync(decoder),
                FileNameDate = DateFromFileName(info.Name),
                FileCreated = info.CreationTime,
                FileModified = info.LastWriteTime,
            };
        }
        catch (Exception) // Codecs report damaged files with many different exception types.
        {
            return null;
        }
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

        async Task<object?> GetAsync(string name)
        {
            try
            {
                var found = await decoder.BitmapProperties.GetPropertiesAsync(new[] { name });
                return found.TryGetValue(name, out var v) ? v.Value : null;
            }
            catch (Exception) { return null; } // Property not supported by this format.
        }
    }

    private static bool IsPlausible(DateTime d) => d.Year is >= 1900 and < 2200;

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
