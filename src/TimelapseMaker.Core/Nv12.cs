namespace TimelapseMaker.Core;

/// <summary>Converts to the format video encoders work in: full-size brightness, half-size color.</summary>
public static class Nv12
{
    // BT.709 limited range, in 16.16 fixed point.
    private static int Fix(double v) => (int)Math.Round(v * 65536);
    private static readonly int
        Yr = Fix(0.2126 * 219 / 255), Yg = Fix(0.7152 * 219 / 255), Yb = Fix(0.0722 * 219 / 255),
        Ur = Fix(-0.2126 / 1.8556 * 224 / 255), Ug = Fix(-0.7152 / 1.8556 * 224 / 255), Ub = Fix(0.5 * 224 / 255),
        Vr = Fix(0.5 * 224 / 255), Vg = Fix(-0.7152 / 1.5748 * 224 / 255), Vb = Fix(-0.0722 / 1.5748 * 224 / 255);

    /// <param name="bgra">Tightly packed top-down pixels; width and height must be even.</param>
    public static byte[] FromBgra(byte[] bgra, int width, int height)
    {
        var result = new byte[width * height * 3 / 2];
        int yr = Yr, yg = Yg, yb = Yb, ur = Ur, ug = Ug, ub = Ub, vr = Vr, vg = Vg, vb = Vb;
        Parallel.For(0, height / 2, pair =>
        {
            int top = pair * 2;
            for (int y = top; y < top + 2; y++)
            {
                var src = bgra.AsSpan(y * width * 4, width * 4);
                var dst = result.AsSpan(y * width, width);
                for (int x = 0; x < dst.Length; x++)
                {
                    var p = src.Slice(x * 4, 4);
                    dst[x] = (byte)((yr * p[2] + yg * p[1] + yb * p[0] + (16 << 16) + 32768) >> 16);
                }
            }
            var a = bgra.AsSpan(top * width * 4, width * 4);
            var b = bgra.AsSpan((top + 1) * width * 4, width * 4);
            var uv = result.AsSpan(width * height + pair * width, width);
            for (int x = 0; x < width; x += 2)
            {
                var p = a.Slice(x * 4, 8);
                var q = b.Slice(x * 4, 8);
                int blue = p[0] + p[4] + q[0] + q[4], green = p[1] + p[5] + q[1] + q[5], red = p[2] + p[6] + q[2] + q[6];
                // The sums hold four pixels, hence two extra bits of shift.
                uv[x] = (byte)((ur * red + ug * green + ub * blue + (128 << 18) + (1 << 17)) >> 18);
                uv[x + 1] = (byte)((vr * red + vg * green + vb * blue + (128 << 18) + (1 << 17)) >> 18);
            }
        });
        return result;
    }
}
