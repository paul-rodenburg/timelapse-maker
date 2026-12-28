using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using OpenCvSharp;
using OpenCvSharp.Features2D;

namespace TimelapseMaker.Core;

/// <summary>
/// How to shift, rotate and scale a photo so that the scene stays in place. Works on coordinates measured from the
/// center of the photo, with its longest side as unit: (x, y) becomes (Re + i Im)(x + i y) + (X + i Y).
/// </summary>
public sealed record AlignPose(double Re, double Im, double X, double Y);

/// <summary>
/// Finds how photos of the same scene lie relative to each other. Every photo is matched with several others and all
/// matches are solved together, so small errors do not add up over a long series and a scene may change completely.
/// </summary>
public static class Aligner
{
    private const int LongSide = 1000, DescriptorSize = 128, QuickPoints = 300, MinInliers = 10;
    private const double Tolerance = 0.012, MaxError = 0.08;

    private sealed record Features(Point2f[] Points, float[] Descriptors);
    private sealed record Link(int A, int B, Complex Turn, Complex Shift, double Strength);

    public static bool NeedsWork(IReadOnlyList<ImageItem> images) => images.Any(i => !i.AlignChecked);

    /// <summary>Computes the poses of all given photos, which should be in order of date.</summary>
    public static async Task AlignAsync(IReadOnlyList<ImageItem> images, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var paths = images.Select(i => i.Path).ToList();
        var poses = await Task.Run(() => Compute(paths, progress, ct), ct);
        ct.ThrowIfCancellationRequested();
        for (int i = 0; i < images.Count; i++) (images[i].Pose, images[i].AlignChecked) = (poses[i], true);
    }

    private static AlignPose?[] Compute(List<string> paths, IProgress<(int, int)>? progress, CancellationToken ct)
    {
        int n = paths.Count;
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = ct };
        Cv2.SetNumThreads(1); // The loops below already use every core.
        const int steps = 1000;
        int done = 0, lastStep = -1;
        void Report(double part, int count)
        {
            int step = (int)(steps * part + steps / 3.0 * Interlocked.Increment(ref done) / Math.Max(1, count));
            if (step / 5 != Interlocked.Exchange(ref lastStep, step / 5)) progress?.Report((step, steps));
        }

        // More photos means fewer points for each, to limit the memory needed.
        int points = n <= 300 ? 2500 : n <= 800 ? 1200 : 600;
        var features = new Features?[n];
        Parallel.For(0, n, options, i => { features[i] = Detect(paths[i], points); Report(0, n); });

        // A quick comparison finds the photos that are worth matching in detail.
        int reach = n <= 400 ? n : 200;
        var quick = new List<(int A, int B)>();
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < Math.Min(n, i + reach); j++)
                if (features[i] is not null && features[j] is not null) quick.Add((i, j));
        var counts = new int[quick.Count];
        done = 0;
        Parallel.For(0, quick.Count, options, k =>
        {
            counts[k] = Match(features[quick[k].A]!, features[quick[k].B]!, QuickPoints).Count;
            Report(1 / 3.0, quick.Count);
        });
        var best = new List<(int Count, int Pair)>[n];
        for (int i = 0; i < n; i++) best[i] = [];
        for (int k = 0; k < quick.Count; k++)
        {
            best[quick[k].A].Add((counts[k], k));
            best[quick[k].B].Add((counts[k], k));
        }
        var chosen = best.SelectMany(b => b.OrderByDescending(x => x.Count).Take(8).Select(x => x.Pair)).ToHashSet();
        for (int k = 0; k < quick.Count; k++) if (quick[k].B - quick[k].A <= 5) chosen.Add(k);

        var pairs = chosen.ToArray();
        var links = new Link?[pairs.Length];
        done = 0;
        Parallel.For(0, pairs.Length, options, k =>
        {
            var (a, b) = quick[pairs[k]];
            links[k] = Connect(a, b, features[a]!, features[b]!);
            Report(2 / 3.0, pairs.Length);
        });
        return Solve(n, links.OfType<Link>().ToList());
    }

    private static Features? Detect(string path, int count)
    {
        try
        {
            var image = ImageLoader.DecodeAsync(path, (w, h) => LongSide / Math.Max(w, h)).GetAwaiter().GetResult();
            double scale = Math.Min(1, (double)LongSide / Math.Max(image.Width, image.Height));
            image = ImageLoader.Resize(image, Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
            using var color = Mat.FromPixelData(image.Height, image.Width, MatType.CV_8UC4, image.Pixels);
            using var gray = new Mat();
            Cv2.CvtColor(color, gray, ColorConversionCodes.BGRA2GRAY);
            // Evens out shadows and sunlight, which differ more between photos than the scene itself.
            using var contrast = Cv2.CreateCLAHE(3, new Size(8, 8));
            contrast.Apply(gray, gray);
            using var sift = SIFT.Create(count, 3, 0.02);
            using var descriptors = new Mat();
            sift.DetectAndCompute(gray, null, out var found, descriptors);
            if (found.Length < MinInliers) return null;
            descriptors.GetArray(out float[] all);

            var order = Enumerable.Range(0, found.Length).OrderByDescending(i => found[i].Response).Take(count).ToArray();
            var points = new Point2f[order.Length];
            var sorted = new float[order.Length * DescriptorSize];
            float longest = Math.Max(image.Width, image.Height);
            for (int i = 0; i < order.Length; i++)
            {
                var p = found[order[i]].Pt;
                points[i] = new((p.X - image.Width / 2f) / longest, (p.Y - image.Height / 2f) / longest);
                var from = all.AsSpan(order[i] * DescriptorSize, DescriptorSize);
                var to = sorted.AsSpan(i * DescriptorSize, DescriptorSize);
                // The square root of the share of the total compares better than the plain values.
                TensorPrimitives.Divide(from, TensorPrimitives.Sum((ReadOnlySpan<float>)from) + 1e-6f, to);
                TensorPrimitives.Sqrt(to, to);
            }
            return new(points, sorted);
        }
        catch (Exception e) when (e is not (OperationCanceledException or DllNotFoundException or TypeInitializationException))
        {
            return null; // An unreadable photo simply is not aligned.
        }
    }

    /// <summary>Points that are clearly each other's best match, among the strongest ones of both photos.</summary>
    private static List<(int A, int B)> Match(Features a, Features b, int limit)
    {
        int na = Math.Min(limit, a.Points.Length), nb = Math.Min(limit, b.Points.Length);
        var bestA = new float[nb]; // Best score with any point of A, and which one.
        var fromB = new int[nb];
        Array.Fill(bestA, -1);
        var toB = new int[na];
        for (int i = 0; i < na; i++)
        {
            var da = a.Descriptors.AsSpan(i * DescriptorSize, DescriptorSize);
            float first = -1, second = -1;
            int index = -1;
            for (int j = 0; j < nb; j++)
            {
                float s = TensorPrimitives.Dot(da, b.Descriptors.AsSpan(j * DescriptorSize, DescriptorSize));
                if (s > first) (first, second, index) = (s, first, j);
                else if (s > second) second = s;
                if (s > bestA[j]) (bestA[j], fromB[j]) = (s, i);
            }
            // Distances: 2 - 2s is the squared one.
            toB[i] = 1 - first < 0.85f * 0.85f * (1 - second) ? index : -1;
        }
        var matches = new List<(int, int)>();
        for (int i = 0; i < na; i++) if (toB[i] >= 0 && fromB[toB[i]] == i) matches.Add((i, toB[i]));
        return matches;
    }

    private static Link? Connect(int a, int b, Features fa, Features fb)
    {
        var matches = Match(fa, fb, int.MaxValue);
        if (matches.Count < MinInliers) return null;
        var pa = matches.ConvertAll(m => fa.Points[m.A]).ToArray();
        var pb = matches.ConvertAll(m => fb.Points[m.B]).ToArray();
        using var ma = Mat.FromPixelData(pa.Length, 1, MatType.CV_32FC2, pa);
        using var mb = Mat.FromPixelData(pb.Length, 1, MatType.CV_32FC2, pb);
        using var inliers = new Mat();
        using var m = Cv2.EstimateAffinePartial2D(ma, mb, inliers, RobustEstimationAlgorithms.RANSAC, Tolerance, 5000, 0.999);
        if (m is null || m.Empty()) return null;
        int count = Cv2.CountNonZero(inliers);
        var turn = new Complex(m.At<double>(0, 0), m.At<double>(1, 0));
        // Anything beyond this is a coincidence rather than the same scene from about the same place.
        if (count < MinInliers || count < 0.3 * matches.Count || turn.Magnitude is < 0.5 or > 2 || Math.Abs(turn.Phase) > 0.35) return null;
        return new(a, b, turn, new(m.At<double>(0, 2), m.At<double>(1, 2)), Math.Sqrt(Math.Min(count, 100)));
    }

    private static AlignPose?[] Solve(int n, List<Link> links)
    {
        var poses = new AlignPose?[n];
        if (links.Count == 0) return poses;
        var weights = links.Select(l => l.Strength * l.Strength).ToArray();
        var errors = new double[links.Count];
        Complex[] turn = [], shift = [];
        for (int round = 0; round < 12; round++)
        {
            // A link says turn[a] = turn[b] * Turn and shift[a] = shift[b] + turn[b] * Shift.
            var logs = LeastSquares(n, links, weights, links.Select(l => Complex.Log(l.Turn)).ToArray());
            turn = Array.ConvertAll(logs, Complex.Exp);
            shift = LeastSquares(n, links, weights, links.Select(l => turn[l.B] * l.Shift).ToArray());
            for (int k = 0; k < links.Count; k++)
            {
                var l = links[k];
                errors[k] = Corners.Max(p => (turn[l.A] * p + shift[l.A] - turn[l.B] * (l.Turn * p + l.Shift) - shift[l.B]).Magnitude);
                // Links that contradict the others lose their influence.
                double doubt = 1 + errors[k] / 0.02 * (errors[k] / 0.02);
                weights[k] = l.Strength * l.Strength / (doubt * doubt);
            }
        }

        // Photos from clearly different places form separate groups, each with its own average position.
        var group = Enumerable.Range(0, n).ToArray();
        int Root(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
        for (int k = 0; k < links.Count; k++) if (errors[k] < MaxError) group[Root(links[k].A)] = Root(links[k].B);
        foreach (var members in Enumerable.Range(0, n).GroupBy(Root).Where(g => g.Count() > 1).Select(g => g.ToList()))
        {
            var average = Complex.Exp(new(Median(members.Select(i => Math.Log(turn[i].Magnitude))), Median(members.Select(i => turn[i].Phase))));
            var center = new Complex(Median(members.Select(i => (shift[i] / average).Real)), Median(members.Select(i => (shift[i] / average).Imaginary)));
            foreach (int i in members)
            {
                Complex z = turn[i] / average, t = shift[i] / average - center;
                poses[i] = new(z.Real, z.Imaginary, t.Real, t.Imaginary);
            }
        }
        return poses;
    }

    private static readonly Complex[] Corners = [new(0.3, 0.2), new(-0.3, -0.2), new(0.3, -0.2), new(-0.3, 0.2)];

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    /// <summary>Finds x for which x[A] - x[B] is closest to the target of each link, by conjugate gradients.</summary>
    private static Complex[] LeastSquares(int n, List<Link> links, double[] weights, Complex[] targets)
    {
        var x = new Complex[n];
        var r = new Complex[n];
        // Preconditioning with the diagonal keeps the number of steps low.
        var diagonal = new double[n];
        Array.Fill(diagonal, 1e-6); // Fixes the position of photos without links.
        for (int k = 0; k < links.Count; k++)
        {
            var (a, b) = (links[k].A, links[k].B);
            r[a] += weights[k] * targets[k];
            r[b] -= weights[k] * targets[k];
            diagonal[a] += weights[k];
            diagonal[b] += weights[k];
        }
        var p = new Complex[n];
        var ap = new Complex[n];
        double rz = 0;
        for (int i = 0; i < n; i++) { p[i] = r[i] / diagonal[i]; rz += Dot(r[i], p[i]); }
        double stop = rz * 1e-18;
        for (int step = 0; step < 4 * n + 50 && rz > stop && rz > 0; step++)
        {
            for (int i = 0; i < n; i++) ap[i] = 1e-6 * p[i];
            for (int k = 0; k < links.Count; k++)
            {
                var d = weights[k] * (p[links[k].A] - p[links[k].B]);
                ap[links[k].A] += d;
                ap[links[k].B] -= d;
            }
            double pap = 0;
            for (int i = 0; i < n; i++) pap += Dot(p[i], ap[i]);
            if (pap <= 0) break;
            double alpha = rz / pap, next = 0;
            for (int i = 0; i < n; i++)
            {
                x[i] += alpha * p[i];
                r[i] -= alpha * ap[i];
                next += Dot(r[i], r[i] / diagonal[i]);
            }
            for (int i = 0; i < n; i++) p[i] = r[i] / diagonal[i] + next / rz * p[i];
            rz = next;
        }
        return x;

        static double Dot(Complex a, Complex b) => a.Real * b.Real + a.Imaginary * b.Imaginary;
    }
}
