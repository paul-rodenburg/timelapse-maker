using System.Numerics;

namespace TimelapseMaker.Core;

/// <summary>Finds the sets of photos that show the same scene. The same as in the macOS app.</summary>
public static class Grouping
{
    /// <summary>How many photos have to look alike to make a timeline.</summary>
    public const int LeastMinimum = 2, MostMinimum = 1000, SuggestedMinimum = 10;

    /// <summary>The share of all pairs between two sets that has to look alike when both show the same scene.</summary>
    private const double Merging = 0.5;

    public sealed record Group(List<ImageItem> References, List<ImageItem> Images);

    /// <summary>Which photos look alike: one bit for each pair.</summary>
    private sealed class Pairs(int count)
    {
        private readonly int _words = (count + 63) / 64;
        private readonly ulong[] _bits = new ulong[(long)count * ((count + 63) / 64)];

        /// <summary>Only one thread may add pairs with the same first photo.</summary>
        public void Add(int i, int j) => _bits[(long)i * _words + j / 64] |= 1UL << (j % 64);

        public IEnumerable<int> Of(int i)
        {
            for (int w = 0; w < _words; w++)
                for (ulong row = _bits[(long)i * _words + w]; row != 0; row &= row - 1)
                    yield return w * 64 + BitOperations.TrailingZeroCount(row);
        }

        /// <summary>Only the photos before each one were filled in; this adds the ones after it.</summary>
        public void Mirror()
        {
            for (int i = 0; i < count; i++)
                foreach (int j in Of(i)) Add(j, i);
        }
    }

    /// <summary>
    /// Sets of at least the minimum number of photos, largest first. Every photo looks enough like one of the references of
    /// its set for the threshold (0..1). Photos without a fingerprint are ignored.
    /// </summary>
    public static List<Group> Find(IEnumerable<ImageItem> all, int minimum, double threshold, MatchMode mode, bool useLocation,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var items = all.Where(i => i.Features is not null).ToList();
        int n = items.Count;
        if (n < Math.Max(2, minimum)) return [];
        var options = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount };
        double Compare(int i, int j) => SimilarityScorer.Compare(items[i], items[j], mode, useLocation);

        // Other scenes can just reach the threshold too, so sets start with photos that look more alike than that.
        double strict = threshold + (1 - threshold) * 0.15;
        Pairs loose = new(n), close = new(n);
        int done = 0;
        Parallel.For(0, n, options, i =>
        {
            for (int j = 0; j < i; j++)
            {
                double score = Compare(i, j);
                if (score >= threshold) loose.Add(i, j);
                if (score >= strict) close.Add(i, j);
            }
            int d = Interlocked.Increment(ref done);
            if (d % 50 == 0 || d == n) progress?.Report((d, n));
        });
        loose.Mirror();
        close.Mirror();

        // The photo that most others look like is the center of a set and takes those along, until nothing is left.
        var taken = new bool[n];
        var centers = new List<int>();
        foreach (var pairs in new[] { close, loose })
        {
            var count = new int[n];
            for (int i = 0; i < n; i++)
                if (!taken[i]) count[i] = pairs.Of(i).Count(j => !taken[j]);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int center = -1;
                for (int i = 0; i < n; i++)
                    if (!taken[i] && count[i] > (center < 0 ? 0 : count[center])) center = i;
                if (center < 0) break;
                List<int> added = [center, .. pairs.Of(center).Where(j => !taken[j])];
                foreach (int i in added) taken[i] = true;
                foreach (int i in added)
                    foreach (int j in pairs.Of(i)) count[j]--;
                centers.Add(center);
            }
        }

        // Every photo belongs to the center that it looks most like.
        int[] Assign(IReadOnlyList<int> photos, IReadOnlyList<(int Photo, int Set)> to)
        {
            var result = new int[photos.Count];
            Parallel.For(0, photos.Count, options, p =>
            {
                var (best, highest) = (-1, threshold);
                foreach (var (photo, number) in to)
                {
                    double score = photo == photos[p] ? 2 : Compare(photo, photos[p]);
                    if (score > highest || (score == highest && best < 0)) (best, highest) = (number, score);
                }
                result[p] = best;
            });
            return result;
        }
        var set = Assign([.. Enumerable.Range(0, n)], centers.Select((photo, number) => (photo, number)).ToList());

        // The same scene in summer and winter makes several sets, with enough pairs between them to see that they belong together.
        var references = centers.ConvertAll(c => new List<int> { c });
        var sizes = new int[centers.Count];
        var between = centers.ConvertAll(_ => new Dictionary<int, int>());
        for (int i = 0; i < n; i++)
        {
            if (set[i] < 0) continue;
            sizes[set[i]]++;
            foreach (int j in loose.Of(i))
                if (set[j] >= 0 && set[j] != set[i]) between[set[i]][set[j]] = between[set[i]].GetValueOrDefault(set[j]) + 1;
        }
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var (share, a, b) = (Merging, -1, -1);
            for (int first = 0; first < between.Count; first++)
                foreach (var (second, pairs) in between[first])
                {
                    if (second < first) continue;
                    double s = pairs / ((double)sizes[first] * sizes[second]);
                    if (s > share || (s == share && (a < 0 || (first, second).CompareTo((a, b)) < 0))) (share, a, b) = (s, first, second);
                }
            if (a < 0) break;
            foreach (var (c, pairs) in between[b])
            {
                if (c == a) continue;
                between[a][c] = between[a].GetValueOrDefault(c) + pairs;
                between[c][a] = between[c].GetValueOrDefault(a) + pairs;
                between[c].Remove(b);
            }
            between[b].Clear();
            between[a].Remove(b);
            sizes[a] += sizes[b];
            references[a].AddRange(references[b]);
            for (int i = 0; i < n; i++)
                if (set[i] == b) set[i] = a;
            sizes[b] = 0;
            references[b].Clear();
        }

        // Photos of sets that are too small may still fit in one of the others.
        var large = Enumerable.Range(0, sizes.Length).Where(s => sizes[s] >= minimum).OrderByDescending(s => sizes[s]).ThenBy(s => s).ToList();
        var rest = Enumerable.Range(0, n).Where(i => set[i] < 0 || sizes[set[i]] < minimum).ToList();
        var again = Assign(rest, large.SelectMany(s => references[s].Select(r => (r, s))).ToList());
        for (int i = 0; i < rest.Count; i++) set[rest[i]] = again[i];
        return large.ConvertAll(s => new Group(references[s].ConvertAll(r => items[r]), items.Where((_, i) => set[i] == s).ToList()));
    }

    /// <summary>The timeline with the reference that looks most like the photo, or null when none looks enough like it.</summary>
    public static ProjectTimeline? Best(ImageItem item, IReadOnlyList<ProjectTimeline> timelines)
    {
        if (item.Features is null) return null;
        var (best, highest) = ((ProjectTimeline?)null, -1.0);
        foreach (var t in timelines)
        {
            double score = t.References.Select(r => SimilarityScorer.Compare(r, item, t.Settings.MatchMode, t.Settings.UseLocation)).DefaultIfEmpty(-1).Max();
            if (score * 100 >= t.Settings.SimilarityThreshold && score > highest) (best, highest) = (t, score);
        }
        return best;
    }
}
