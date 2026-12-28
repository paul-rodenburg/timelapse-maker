using System.Runtime.InteropServices.WindowsRuntime;
using TimelapseMaker.Core;
using Windows.Foundation;
using Windows.Graphics.Imaging;

namespace TimelapseMaker.Tests;

/// <summary>A temporary folder with generated images.</summary>
public sealed class TestFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("timelapse-tests-").FullName;
    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        // Objects of Windows that have read a file keep it open until they are collected.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Directory.Delete(Path, recursive: true);
    }

    /// <summary>Saves an image whose pixels come from <paramref name="color"/> (x, y) => (r, g, b).</summary>
    public async Task<string> SaveAsync(string name, int w, int h, Func<int, int, (int R, int G, int B)> color,
        DateTime? taken = null, ushort? orientation = null,
        (double Latitude, double Longitude, double Altitude)? location = null)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (r, g, b) = color(x, y);
                int i = (y * w + x) * 4;
                px[i] = (byte)Math.Clamp(b, 0, 255);
                px[i + 1] = (byte)Math.Clamp(g, 0, 255);
                px[i + 2] = (byte)Math.Clamp(r, 0, 255);
                px[i + 3] = 255;
            }
        string path = File(name);
        using var file = System.IO.File.Create(path);
        using var stream = file.AsRandomAccessStream();
        bool png = name.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        var encoder = await BitmapEncoder.CreateAsync(png ? BitmapEncoder.PngEncoderId : BitmapEncoder.JpegEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)w, (uint)h, 96, 96, px);
        var props = new BitmapPropertySet();
        if (taken is { } t)
            props["/app1/ifd/exif/{ushort=36867}"] = new BitmapTypedValue(
                t.ToString("yyyy:MM:dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), PropertyType.String);
        if (orientation is { } o) props["System.Photo.Orientation"] = new BitmapTypedValue(o, PropertyType.UInt16);
        if (location is { } place)
        {
            // Rationals are stored as the numerator in the low and the denominator in the high 32 bits.
            static ulong Rational(double v) => (1000UL << 32) | (uint)Math.Round(v * 1000);
            static BitmapTypedValue Degrees(double v) => new(new[] { Rational(Math.Floor(Math.Abs(v))), Rational(Math.Abs(v) % 1 * 60), Rational(0) }, PropertyType.UInt64Array);
            props["/app1/ifd/gps/{ushort=1}"] = new BitmapTypedValue(place.Latitude < 0 ? "S" : "N", PropertyType.String);
            props["/app1/ifd/gps/{ushort=2}"] = Degrees(place.Latitude);
            props["/app1/ifd/gps/{ushort=3}"] = new BitmapTypedValue(place.Longitude < 0 ? "W" : "E", PropertyType.String);
            props["/app1/ifd/gps/{ushort=4}"] = Degrees(place.Longitude);
            props["/app1/ifd/gps/{ushort=5}"] = new BitmapTypedValue((byte)0, PropertyType.UInt8);
            props["/app1/ifd/gps/{ushort=6}"] = new BitmapTypedValue(Rational(place.Altitude), PropertyType.UInt64);
        }
        if (props.Count > 0) await encoder.BitmapProperties.SetPropertiesAsync(props);
        await encoder.FlushAsync();
        return path;
    }

    public static ImageItem Item(string path, DateTime date) =>
        new() { Path = path, DateTaken = date, FileCreated = date, FileModified = date };
}
