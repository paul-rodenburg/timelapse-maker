namespace TimelapseMaker.Core;

/// <summary>What is on screen at one moment: image Index, blending into Index + 1 when Blend > 0.</summary>
public readonly record struct TimelinePosition(int Index, float Blend);

/// <summary>Pure timing logic, shared by the player and the exporter so that both behave the same.</summary>
public sealed class Timeline
{
    private readonly double _perImage, _transition;

    public Timeline(int count, TimelapseSettings s)
    {
        Count = count;
        _perImage = Math.Max(TimelapseSettings.MinSecondsPerImage, s.SecondsPerImage);
        _transition = s.Transition == Transition.None ? 0 : Math.Clamp(s.TransitionSeconds, 0, _perImage);
        Duration = count == 0 ? 0 : count * _perImage + Math.Max(0, s.EndHoldSeconds);
    }

    public int Count { get; }
    public double Duration { get; }

    public double StartOf(int index) => index * _perImage;

    public TimelinePosition At(double seconds)
    {
        if (Count == 0) return default;
        // The epsilon keeps frame times such as 3 * 0.1 from landing just before the image they start.
        int index = Math.Clamp((int)Math.Floor(seconds / _perImage + 1e-6), 0, Count - 1);
        if (_transition <= 0 || index == Count - 1) return new(index, 0);
        double intoTransition = seconds - StartOf(index) - (_perImage - _transition);
        return new(index, intoTransition <= 1e-6 ? 0 : (float)Math.Min(1, intoTransition / _transition));
    }

    public int FrameCount(int fps) => Count == 0 ? 0 : Math.Max(1, (int)Math.Round(Duration * fps));
}
