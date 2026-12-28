using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Sdcb.LibRaw;
using SkiaSharp;

namespace TimelapseMaker.Core;

/// <summary>Develops DNG photos. Windows only opens them when a separate codec happens to be installed.</summary>
internal static class RawImage
{
    public static bool IsRaw(string path) => Path.GetExtension(path).Equals(".dng", StringComparison.OrdinalIgnoreCase);

    /// <summary>Develops the photo upright in sRGB, at half size when that is enough.</summary>
    public static DecodedImage Decode(string path, Func<double, double, double> scaleFor)
    {
        // LibRaw keeps reading from this memory until it is disposed, so it may not move or be released before that.
        byte[] file;
        using (var stream = ImageLoader.Open(path))
        {
            file = GC.AllocateUninitializedArray<byte>(checked((int)stream.Length), pinned: true);
            stream.ReadExactly(file);
        }
        try { return Decode(path, file, scaleFor); }
        finally { GC.KeepAlive(file); }
    }

    private static DecodedImage Decode(string path, byte[] file, Func<double, double, double> scaleFor)
    {
        using var raw = RawContext.FromBuffer(file);
        DecodedImage image;
        // Whether the photo is sideways is not known yet, so half size has to be enough either way.
        bool half = Math.Max(scaleFor(raw.Width, raw.Height), scaleFor(raw.Height, raw.Width)) <= 0.5;
        try { image = Develop(raw, half); }
        // Kinds of compression that cannot be developed usually still come with a preview.
        catch (LibRawException) { image = Preview(raw) ?? throw new InvalidDataException($"Unsupported DNG: {path}"); }

        double scale = scaleFor(image.Width, image.Height);
        return scale >= 0.75 ? image : ImageLoader.Resize(image,
            Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)));
    }

    private static DecodedImage Develop(RawContext raw, bool half)
    {
        raw.Unpack();
        raw.DcrawProcess(o =>
        {
            o.HalfSize = half;
            o.UseCameraWb = true;
            o.NoAutoBright = true; // Brightness per photo would make a timelapse flicker.
            o.OutputColor = LibRawColorSpace.SRGB;
            o.OutputBps = 16;
            o.Gamma[0] = o.Gamma[1] = 1;
        });
        using var result = raw.MakeDcrawMemoryImage();
        var source = MemoryMarshal.Cast<byte, ushort>(result.AsSpan<byte>());
        int channels = result.Channels;
        var pixels = new byte[result.Width * result.Height * 4];
        for (int i = 0, s = 0; i < pixels.Length; i += 4, s += channels)
        {
            pixels[i] = ToneCurve[source[s + (channels >= 3 ? 2 : 0)]];
            pixels[i + 1] = ToneCurve[source[s + (channels >= 3 ? 1 : 0)]];
            pixels[i + 2] = ToneCurve[source[s]];
            pixels[i + 3] = 255;
        }
        return new(pixels, result.Width, result.Height);
    }

    private static DecodedImage? Preview(RawContext raw)
    {
        try
        {
            raw.UnpackThumbnail(0);
            using var thumbnail = raw.MakeDcrawMemoryThumbnail();
            using var codec = SKCodec.Create(new MemoryStream(thumbnail.AsSpan<byte>().ToArray()));
            if (codec is null) return null;
            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var bitmap = SKBitmap.Decode(codec, info);
            return bitmap is null ? null : new(bitmap.GetPixelSpan().ToArray(), info.Width, info.Height);
        }
        catch (LibRawException) { return null; }
    }

    /// <summary>
    /// Linear light to sRGB with the contrast cameras give their own JPEGs. Measured on pairs of a DNG and JPEG that
    /// a drone made of the same scene, which agreed closely from sunset to full daylight.
    /// </summary>
    private static readonly byte[] ToneCurve = CreateToneCurve();

    private static byte[] CreateToneCurve()
    {
        double[] light = [0, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.35, 0.5, 0.8, 1];
        double[] value = [0, 9, 18, 34, 73, 121, 170, 215, 237, 250, 255];
        // Interpolate between square roots, where the points are evenly spread, with a monotone cubic.
        var x = Array.ConvertAll(light, Math.Sqrt);
        int n = x.Length;
        var slope = new double[n - 1];
        for (int i = 0; i < n - 1; i++) slope[i] = (value[i + 1] - value[i]) / (x[i + 1] - x[i]);
        var tangent = new double[n];
        (tangent[0], tangent[^1]) = (slope[0], slope[^1]);
        for (int i = 1; i < n - 1; i++) tangent[i] = 2 * slope[i - 1] * slope[i] / (slope[i - 1] + slope[i]);

        var curve = new byte[65536];
        for (int v = 0, k = 0; v < curve.Length; v++)
        {
            double p = Math.Sqrt(v / 65535.0);
            while (k < n - 2 && p > x[k + 1]) k++;
            double h = x[k + 1] - x[k], t = (p - x[k]) / h, t2 = t * t, t3 = t2 * t;
            curve[v] = (byte)Math.Clamp(Math.Round((2 * t3 - 3 * t2 + 1) * value[k] + (t3 - 2 * t2 + t) * h * tangent[k]
                + (3 * t2 - 2 * t3) * value[k + 1] + (t3 - t2) * h * tangent[k + 1]), 0, 255);
        }
        return curve;
    }

    /// <summary>Reads the date and place from the file's own tags. Null when it is not a DNG.</summary>
    public static (DateTime? Taken, GeoPoint? Location)? ReadMetadata(string path)
    {
        using var file = ImageLoader.Open(path);
        var tiff = new Tiff(file);
        if (!tiff.IsValid) return null;
        var main = tiff.Directory(tiff.First);
        if (!main.ContainsKey(50706)) return null; // DNGVersion

        DateTime? taken = null;
        var exif = main.ContainsKey(0x8769) ? tiff.Directory((long)tiff.Number(main, 0x8769)) : [];
        foreach (var text in new[] { tiff.Text(exif, 36867), tiff.Text(main, 306) })
            if (DateTime.TryParseExact(text, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                && ImageScanner.IsPlausible(date))
            {
                taken = date;
                break;
            }

        GeoPoint? location = null;
        if (main.ContainsKey(0x8825))
        {
            var gps = tiff.Directory((long)tiff.Number(main, 0x8825));
            double latitude = tiff.Degrees(gps, 2) * (tiff.Text(gps, 1) == "S" ? -1 : 1);
            double longitude = tiff.Degrees(gps, 4) * (tiff.Text(gps, 3) == "W" ? -1 : 1);
            double altitude = tiff.Number(gps, 6);
            location = GeoPoint.Create(latitude, longitude, altitude * (tiff.Number(gps, 5) == 1 ? -1 : 1));
        }
        return (taken, location);
    }

    /// <summary>Just enough of the TIFF format, on which DNG is based, to read single values.</summary>
    private sealed class Tiff
    {
        private readonly record struct Entry(int Type, uint Count, byte[] Value);

        private readonly Stream _file;
        private readonly bool _little;

        public Tiff(Stream file)
        {
            _file = file;
            var header = Read(0, 8);
            _little = header is [(byte)'I', (byte)'I', ..];
            IsValid = (_little || header is [(byte)'M', (byte)'M', ..]) && UInt16(header, 2) == 42;
            if (IsValid) First = UInt32(header, 4);
        }

        public bool IsValid { get; }
        public long First { get; }

        private byte[] Read(long position, int count)
        {
            var data = new byte[count];
            if (position < 0 || position > _file.Length - count) return data; // Zeros, so nothing is found.
            _file.Position = position;
            _file.ReadExactly(data);
            return data;
        }

        private ushort UInt16(byte[] d, int i) =>
            _little ? BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i)) : BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(i));
        private uint UInt32(byte[] d, int i) =>
            _little ? BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(i)) : BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(i));

        public Dictionary<int, object> Directory(long position)
        {
            var result = new Dictionary<int, object>();
            int count = UInt16(Read(position, 2), 0);
            var data = Read(position + 2, count * 12);
            for (int i = 0; i < data.Length; i += 12)
                result[UInt16(data, i)] = new Entry(UInt16(data, i + 2), UInt32(data, i + 4), data[(i + 8)..(i + 12)]);
            return result;
        }

        private byte[]? Data(Dictionary<int, object> directory, int tag, int size, int maximum)
        {
            if (!directory.TryGetValue(tag, out var found) || found is not Entry e) return null;
            int length = (int)Math.Min((long)e.Count * size, maximum);
            return length <= 4 ? e.Value : Read(UInt32(e.Value, 0), length);
        }

        public string Text(Dictionary<int, object> directory, int tag) =>
            Data(directory, tag, 1, 256) is { } data ? Encoding.ASCII.GetString(data).Split('\0')[0].Trim() : "";

        /// <summary>The first number of a tag, or NaN when it is absent.</summary>
        public double Number(Dictionary<int, object> directory, int tag)
        {
            if (!directory.TryGetValue(tag, out var found) || found is not Entry e) return double.NaN;
            return e.Type switch
            {
                1 => e.Value[0],
                3 => UInt16(e.Value, 0),
                4 or 13 => UInt32(e.Value, 0),
                5 => Rational(Read(UInt32(e.Value, 0), 8), 0),
                _ => double.NaN,
            };
        }

        public double Degrees(Dictionary<int, object> directory, int tag) => Data(directory, tag, 8, 24) is { Length: 24 } d
            ? Rational(d, 0) + Rational(d, 8) / 60 + Rational(d, 16) / 3600 : double.NaN;

        private double Rational(byte[] d, int i) => UInt32(d, i) / (double)UInt32(d, i + 4);
    }
}
