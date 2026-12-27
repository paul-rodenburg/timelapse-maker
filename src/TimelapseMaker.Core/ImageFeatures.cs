using System.Numerics.Tensors;

namespace TimelapseMaker.Core;

/// <summary>
/// Compact visual fingerprint: where edges are and how they run (composition, largely independent of
/// lighting) plus the colors per region. Works offline; it recognizes the same scene, not the same concept.
/// </summary>
public sealed class ImageFeatures
{
    private const int Size = 80, Border = 1, Full = Size + 2 * Border, Cells = 10, CellSize = Size / Cells, Bins = 8, ColorGrid = 4;

    private readonly float[] _edges;  // Cells * Cells * Bins
    private readonly float[] _colors; // ColorGrid * ColorGrid * (L, a, b)

    private ImageFeatures(float[] edges, float[] colors) => (_edges, _colors) = (edges, colors);

    /// <summary>Changes whenever fingerprints are computed differently, so that stored ones are not mixed up.</summary>
    public const int FormatVersion = 1;

    public void Write(BinaryWriter writer)
    {
        foreach (float v in _edges) writer.Write((Half)v);
        foreach (float v in _colors) writer.Write((Half)v);
    }

    public static ImageFeatures Read(BinaryReader reader)
    {
        var edges = new float[Cells * Cells * Bins];
        var colors = new float[ColorGrid * ColorGrid * 3];
        for (int i = 0; i < edges.Length; i++) edges[i] = (float)reader.ReadHalf();
        for (int i = 0; i < colors.Length; i++) colors[i] = (float)reader.ReadHalf();
        return new(edges, colors);
    }

    public static async Task<ImageFeatures?> ComputeAsync(string path)
    {
        try
        {
            var image = await ImageLoader.DecodeAsync(path, (w, h) => 2.0 * Full / Math.Min(w, h));
            return FromPixels(ImageLoader.Resize(image, Full, Full).Pixels);
        }
        catch (Exception) { return null; }
    }

    private static ImageFeatures FromPixels(byte[] bgra)
    {
        const int full = Full;
        var light = new float[full * full];
        var colors = new float[ColorGrid * ColorGrid * 3];
        for (int y = 0; y < full; y++)
            for (int x = 0; x < full; x++)
            {
                int i = y * full + x;
                var (l, a, b) = ToOklab(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]);
                light[i] = l;
                int c = (y * ColorGrid / full * ColorGrid + x * ColorGrid / full) * 3;
                colors[c] += l; colors[c + 1] += a; colors[c + 2] += b;
            }
        float perRegion = full * full / (float)(ColorGrid * ColorGrid);
        for (int i = 0; i < colors.Length; i++) colors[i] /= perRegion;

        var edges = new float[Cells * Cells * Bins];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = (y + Border) * full + x + Border;
                float gx = light[i + 1] - light[i - 1], gy = light[i + full] - light[i - full];
                float magnitude = MathF.Sqrt(gx * gx + gy * gy);
                // Direction modulo 180 degrees: a dark-to-light edge equals a light-to-dark one (day versus night).
                float angle = MathF.Atan2(gy, gx) / MathF.PI;
                if (angle < 0) angle += 1;
                float bin = angle * Bins;
                int b0 = (int)bin % Bins;
                float f = bin - MathF.Floor(bin);
                int cell = (y / CellSize * Cells + x / CellSize) * Bins;
                edges[cell + b0] += magnitude * (1 - f);
                edges[cell + (b0 + 1) % Bins] += magnitude * f;
            }

        // Normalize per cell for light independence. The constant keeps noise in flat areas (sky) small.
        for (int c = 0; c < edges.Length; c += Bins)
        {
            var cell = edges.AsSpan(c, Bins);
            TensorPrimitives.Divide(cell, TensorPrimitives.Norm(cell) + 0.6f, cell);
        }
        // Remove what every image has in common, so unrelated images score around zero.
        for (int b = 0; b < Bins; b++)
        {
            float mean = 0;
            for (int c = b; c < edges.Length; c += Bins) mean += edges[c];
            mean /= Cells * Cells;
            for (int c = b; c < edges.Length; c += Bins) edges[c] -= mean;
        }
        return new(edges, colors);
    }

    /// <summary>Similarity from 0 (nothing alike) to 1 (identical).</summary>
    public double CompareTo(ImageFeatures other, MatchMode mode)
    {
        double Composition()
        {
            // Try small shifts, so a handheld photo of the same scene still matches.
            double best = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    best = Math.Max(best, Correlate(_edges, other._edges, dx, dy));
            return Math.Sqrt(best); // Spread the useful range over the slider.
        }
        double Colors()
        {
            double sum = 0;
            for (int i = 0; i < _colors.Length; i += 3)
            {
                // Brightness counts less than hue: it changes with the weather and time of day.
                double l = (_colors[i] - other._colors[i]) * 0.35;
                double a = _colors[i + 1] - other._colors[i + 1], b = _colors[i + 2] - other._colors[i + 2];
                sum += Math.Sqrt(l * l + a * a + b * b);
            }
            return Math.Exp(-sum / (ColorGrid * ColorGrid) * 12);
        }
        return Math.Clamp(mode switch
        {
            MatchMode.Composition => Composition(),
            MatchMode.Colors => Colors(),
            _ => 0.7 * Composition() + 0.3 * Colors(),
        }, 0, 1);
    }

    private static double Correlate(float[] a, float[] b, int dx, int dy)
    {
        double dot = 0, na = 0, nb = 0;
        int width = (Cells - Math.Abs(dx)) * Bins;
        for (int y = Math.Max(0, -dy); y < Cells - Math.Max(0, dy); y++)
        {
            var ra = a.AsSpan((y * Cells + Math.Max(0, -dx)) * Bins, width);
            var rb = b.AsSpan(((y + dy) * Cells + Math.Max(0, dx)) * Bins, width);
            dot += TensorPrimitives.Dot(ra, rb);
            na += TensorPrimitives.SumOfSquares(ra);
            nb += TensorPrimitives.SumOfSquares(rb);
        }
        // Two images without any detail are equal as far as composition goes.
        if (na < 1e-6 && nb < 1e-6) return 1;
        return na < 1e-6 || nb < 1e-6 ? 0 : dot / Math.Sqrt(na * nb);
    }

    private static (float L, float A, float B) ToOklab(byte r8, byte g8, byte b8)
    {
        float r = Linear[r8], g = Linear[g8], b = Linear[b8];
        float l = MathF.Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
        float m = MathF.Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
        float s = MathF.Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);
        return (0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
                1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
                0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
    }

    private static readonly float[] Linear = Enumerable.Range(0, 256)
        .Select(i => i / 255f).Select(c => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f)).ToArray();
}

public static class SimilarityScorer
{
    /// <summary>Computes missing fingerprints in parallel.</summary>
    public static async Task EnsureFeaturesAsync(
        IReadOnlyCollection<ImageItem> images, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        var missing = images.Where(i => i.Features is null).ToList();
        int done = 0;
        await Parallel.ForEachAsync(missing,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
            async (item, _) =>
            {
                item.Features = await ImageFeatures.ComputeAsync(item.Path);
                int d = Interlocked.Increment(ref done);
                if (d % 10 == 0 || d == missing.Count) progress?.Report((d, missing.Count));
            });
    }

    /// <summary>Scores each image against its best matching reference.</summary>
    public static void Score(IEnumerable<ImageItem> images, IReadOnlyList<ImageItem> references, MatchMode mode, bool useLocation)
    {
        foreach (var item in images)
            item.Similarity = references.Count == 0 || item.Features is null ? null : references.Max(r => Compare(r, item, mode, useLocation));
    }

    public static double Compare(ImageItem reference, ImageItem item, MatchMode mode, bool useLocation)
    {
        if (reference.Features is not { } a || item.Features is not { } b) return 0;
        double visual = a.CompareTo(b, mode);
        if (!useLocation || reference.Location is not { } from || item.Location is not { } to) return visual;

        // The same spot makes the same view likely, even when a building site has changed beyond recognition.
        // The picture must still agree: location closes only part of the gap to a perfect score.
        double distance = from.DistanceTo(to);
        const double nearby = 10, bonus = 0.35, elsewhere = 150, penalty = 0.85;
        return distance > elsewhere
            ? visual * penalty
            : visual + (1 - visual) * bonus * Math.Exp(-Math.Pow(distance / nearby, 2));
    }
}
