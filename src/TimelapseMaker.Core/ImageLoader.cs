using Microsoft.Graphics.Canvas;
using SkiaSharp;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace TimelapseMaker.Core;

/// <summary>Upright, premultiplied BGRA pixels in the sRGB color space.</summary>
public readonly record struct DecodedImage(byte[] Pixels, int Width, int Height);

public static class ImageLoader
{
    private const double MaxTextureSize = 16384;

    public static IRandomAccessStream OpenRead(string path) => Open(path).AsRandomAccessStream();

    internal static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>Loads an image, not much larger than needed for the given frame. Null when unreadable.</summary>
    public static async Task<CanvasBitmap?> LoadAsync(
        ICanvasResourceCreator device, string path, int frameWidth, int frameHeight, FitMode fit)
    {
        try
        {
            var image = await DecodeAsync(path, (w, h) =>
            {
                double sx = frameWidth / w, sy = frameHeight / h;
                double scale = fit == FitMode.Fill ? Math.Max(sx, sy) : Math.Min(sx, sy);
                return Math.Min(scale, MaxTextureSize / Math.Max(w, h));
            });
            return CanvasBitmap.CreateFromBytes(device, image.Pixels, image.Width, image.Height,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, 96);
        }
        catch (Exception e) when (!device.Device.IsDeviceLost(e.HResult))
        {
            return null;
        }
    }

    /// <param name="scaleFor">Gives the wanted scale for the upright width and height. The result is never enlarged,
    /// and for JPEG may be up to an eighth of the original size larger than asked.</param>
    public static async Task<DecodedImage> DecodeAsync(string path, Func<double, double, double> scaleFor)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jpe" or ".jfif"
            && DecodeJpeg(path, scaleFor) is { } jpeg)
            return jpeg;

        if (RawImage.IsRaw(path)) return RawImage.Decode(path, scaleFor);

        if (!BundledCodec.Supports(path)) return await DecodeWithWindowsAsync(path, scaleFor);
        try
        {
            if (!BundledCodec.WithoutWindows) return await DecodeWithWindowsAsync(path, scaleFor); // Several times faster.
        }
        catch (Exception) { } // The extension for this format is not installed, or the file is damaged.
        return BundledCodec.Decode(path, scaleFor);
    }

    /// <summary>The size of the upright photo, without decoding it when possible.</summary>
    public static async Task<(int Width, int Height)> SizeAsync(string path)
    {
        if (!RawImage.IsRaw(path))
        {
            try
            {
                using var stream = OpenRead(path);
                var decoder = await BitmapDecoder.CreateAsync(stream);
                return ((int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight);
            }
            catch (Exception) when (BundledCodec.Supports(path)) { } // The extension for this format may not be installed.
        }
        var size = (Width: 0, Height: 0);
        await DecodeAsync(path, (w, h) =>
        {
            size = ((int)w, (int)h);
            return 0.05;
        });
        return size;
    }

    private static async Task<DecodedImage> DecodeWithWindowsAsync(string path, Func<double, double, double> scaleFor)
    {
        using var stream = OpenRead(path);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        double w = decoder.OrientedPixelWidth, h = decoder.OrientedPixelHeight;
        double scale = Math.Min(1, scaleFor(w, h));
        int width = (int)Math.Max(1, Math.Round(w * scale)), height = (int)Math.Max(1, Math.Round(h * scale));

        // BitmapTransform scales before rotating, so a sideways photo needs its dimensions swapped.
        bool sideways = decoder.PixelWidth != decoder.OrientedPixelWidth;
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)(sideways ? height : width),
            ScaledHeight = (uint)(sideways ? width : height),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        async Task<byte[]> Read(ColorManagementMode mode) =>
            (await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                ExifOrientationMode.RespectExifOrientation, mode)).DetachPixelData();
        byte[] pixels;
        try { pixels = await Read(ColorManagementMode.ColorManageToSRgb); }
        catch (Exception) { pixels = await Read(ColorManagementMode.DoNotColorManage); } // Broken color profile.
        return new(pixels, width, height);
    }

    /// <summary>
    /// Decodes straight to a reduced size. Windows' own decoder always unpacks every pixel first, which takes
    /// several times longer for the 48 megapixel photos that drones and phones make.
    /// </summary>
    private static DecodedImage? DecodeJpeg(string path, Func<double, double, double> scaleFor)
    {
        using var file = Open(path);
        using var codec = SKCodec.Create(file);
        if (codec is null) return null;

        bool sideways = codec.EncodedOrigin >= SKEncodedOrigin.LeftTop;
        var full = codec.Info;
        double scale = Math.Min(1, sideways ? scaleFor(full.Height, full.Width) : scaleFor(full.Width, full.Height));
        // JPEG offers steps of one eighth. The tolerance avoids a larger step because of rounding.
        int eighths = Math.Clamp((int)Math.Ceiling(scale * 8 - 0.01), 1, 8);
        var size = codec.GetScaledDimensions(eighths / 8f);

        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul, srgb);
        var pixels = new byte[info.BytesSize];
        SKCodecResult result;
        unsafe
        {
            fixed (byte* p = pixels) result = codec.GetPixels(info, (nint)p);
        }
        // Incomplete input still gives the readable part of the picture.
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;
        return Upright(pixels, size.Width, size.Height, codec.EncodedOrigin);
    }

    /// <summary>Scales by averaging, for fingerprints and thumbnails.</summary>
    public static DecodedImage Resize(DecodedImage image, int width, int height)
    {
        var (pixels, w, h) = image;
        var result = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int y0 = (int)((long)y * h / height), y1 = Math.Max(y0 + 1, (int)((y + 1L) * h / height));
            for (int x = 0; x < width; x++)
            {
                int x0 = (int)((long)x * w / width), x1 = Math.Max(x0 + 1, (int)((x + 1L) * w / width));
                long b = 0, g = 0, r = 0, a = 0, n = (y1 - y0) * (long)(x1 - x0);
                for (int sy = y0; sy < y1; sy++)
                    for (int i = (sy * w + x0) * 4, end = i + (x1 - x0) * 4; i < end; i += 4)
                    {
                        b += pixels[i]; g += pixels[i + 1]; r += pixels[i + 2]; a += pixels[i + 3];
                    }
                int o = (y * width + x) * 4;
                result[o] = (byte)(b / n);
                result[o + 1] = (byte)(g / n);
                result[o + 2] = (byte)(r / n);
                result[o + 3] = (byte)(a / n);
            }
        }
        return new(result, width, height);
    }

    private static DecodedImage Upright(byte[] source, int w, int h, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return new(source, w, h);
        bool sideways = origin >= SKEncodedOrigin.LeftTop;
        int rw = sideways ? h : w, rh = sideways ? w : h;
        var result = new byte[source.Length];
        var src = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(source);
        var dst = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(result.AsSpan());
        for (int y = 0; y < rh; y++)
            for (int x = 0; x < rw; x++)
            {
                var (sx, sy) = origin switch
                {
                    SKEncodedOrigin.TopRight => (w - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (w - 1 - x, h - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, h - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (y, h - 1 - x),
                    SKEncodedOrigin.RightBottom => (w - 1 - y, h - 1 - x),
                    _ => (w - 1 - y, x), // LeftBottom
                };
                dst[y * rw + x] = src[sy * w + sx];
            }
        return new(result, rw, rh);
    }
}
