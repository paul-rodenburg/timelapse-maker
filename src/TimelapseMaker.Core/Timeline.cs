namespace TimelapseMaker.Core;

/// <summary>What is on screen at one moment: image Index, blending into Index + 1 when Blend > 0.</summary>
public readonly record struct TimelinePosition(int Index, float Blend);

/// <summary>Pure timing logic, shared by the player and the exporter so that both behave the same.</summary>
public sealed class Timeline
{
    private const double ShortestShare = 0.2; // Of the normal duration, for photos taken in quick succession.

    private readonly double[] _starts; // One more than there are images: the last is the end of the final image.
    private readonly double _transition;

    public Timeline(int count, TimelapseSettings s) : this(Equal(count, s), s) { }

    public Timeline(IReadOnlyList<ImageItem> images, TimelapseSettings s)
        : this(s.DateTiming ? ByDate(images.Select(i => i.GetDate(s.DateSource).Date).ToList(), s) : Equal(images.Count, s), s) { }

    private Timeline(double[] durations, TimelapseSettings s)
    {
        Count = durations.Length;
        _starts = new double[Count + 1];
        for (int i = 0; i < Count; i++) _starts[i + 1] = _starts[i] + durations[i];
        _transition = s.Transition == Transition.None ? 0 : Math.Max(0, s.TransitionSeconds);
        Duration = Count == 0 ? 0 : _starts[^1] + Math.Max(0, s.EndHoldSeconds);
    }

    public int Count { get; }
    public double Duration { get; }

    /// <summary>When the last image has had its own time, before the extra time at the end.</summary>
    public double End => _starts[^1];

    public double StartOf(int index) => _starts[index];

    public TimelinePosition At(double seconds)
    {
        if (Count == 0) return default;
        // The epsilon keeps frame times such as 3 * 0.1 from landing just before the image they start.
        int found = Array.BinarySearch(_starts, 0, Count, seconds + 1e-6);
        int index = Math.Clamp(found >= 0 ? found : ~found - 1, 0, Count - 1);
        if (_transition <= 0 || index == Count - 1) return new(index, 0);
        double transition = Math.Min(_transition, _starts[index + 1] - _starts[index]);
        double intoTransition = seconds - (_starts[index + 1] - transition);
        return new(index, intoTransition <= 1e-6 ? 0 : (float)Math.Min(1, intoTransition / transition));
    }

    /// <summary>How far the time is within an image, from 0 to 1.</summary>
    public double Within(int index, double seconds) =>
        Math.Clamp((seconds - _starts[index]) / (_starts[index + 1] - _starts[index]), 0, 1);

    public int FrameCount(int fps) => Count == 0 ? 0 : Math.Max(1, (int)Math.Round(Duration * fps));

    private static double Normal(TimelapseSettings s) => Math.Max(TimelapseSettings.MinSecondsPerImage, s.SecondsPerImage);

    private static double[] Equal(int count, TimelapseSettings s)
    {
        var durations = new double[count];
        Array.Fill(durations, Normal(s));
        return durations;
    }

    /// <summary>
    /// Shows each photo for as long as it took until the next one, relative to the others. The total stays the same as
    /// with equal durations. Limits keep a break of months from freezing the video.
    /// </summary>
    private static double[] ByDate(List<DateTime> dates, TimelapseSettings s)
    {
        var durations = Equal(dates.Count, s);
        if (dates.Count < 3) return durations;
        double normal = Normal(s), shortest = Math.Max(TimelapseSettings.MinSecondsPerImage, normal * ShortestShare);
        double longest = normal * Math.Max(1.5, s.LongestGap);
        int n = dates.Count - 1; // The last photo has no next one and keeps the normal duration.
        var gaps = new double[n];
        for (int i = 0; i < n; i++) gaps[i] = Math.Abs((dates[i + 1] - dates[i]).TotalSeconds);
        if (gaps.Max() <= 0) return durations;

        double Duration(int i, double scale) => Math.Clamp(gaps[i] * scale, shortest, longest);
        double low = 0, high = longest / gaps.Where(g => g > 0).Min();
        for (int step = 0; step < 100; step++)
        {
            double middle = (low + high) / 2, total = 0;
            for (int i = 0; i < n; i++) total += Duration(i, middle);
            if (total < n * normal) low = middle;
            else high = middle;
        }
        for (int i = 0; i < n; i++) durations[i] = Duration(i, high);
        return durations;
    }
}
