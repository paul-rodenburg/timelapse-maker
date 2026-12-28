using System.Globalization;
using Microsoft.Graphics.Canvas;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class ProgressTests
{
    private static List<ImageItem> OnDays(params int[] days) =>
        [.. days.Select(d => TestFolder.Item($"{d}.jpg", new DateTime(2024, 1, 1).AddDays(d)))];

    private static double[] Durations(Timeline t) => [.. Enumerable.Range(0, t.Count).Select(i => (i + 1 < t.Count ? t.StartOf(i + 1) : t.End) - t.StartOf(i))];

    [Fact]
    public void DateTimingFollowsTheGapsAndKeepsTheTotal()
    {
        var s = new TimelapseSettings { SecondsPerImage = 1, EndHoldSeconds = 0 };
        var images = OnDays(0, 1, 2, 5, 6);
        Assert.Equal([1, 1, 1, 1, 1], Durations(new(images, s))); // Off by default.
        s.DateTiming = true;
        var d = Durations(new(images, s));
        Assert.Equal(3, d[2] / d[0], 3);
        Assert.Equal(5, d.Sum(), 3);
        images.Reverse();
        Assert.Equal(d[2], Durations(new(images, s))[1], 3);
    }

    [Fact]
    public void DateTimingLimitsLongBreaksAndQuickSeries()
    {
        var s = new TimelapseSettings { SecondsPerImage = 1, EndHoldSeconds = 0, DateTiming = true, LongestGap = 3 };
        var d = Durations(new(OnDays(0, 1, 2, 3, 4, 5, 6, 400, 401, 402), s));
        Assert.Equal(3, d[6], 3);
        Assert.Equal(10, d.Sum(), 3);
        Assert.All(d, x => Assert.InRange(x, 0.2, 3.001));
        Assert.Equal([1, 1, 1], Durations(new(OnDays(4, 4, 4), s))); // All at the same moment.
        Assert.Equal(0, new Timeline([], s).Duration);
    }

    [Fact]
    public void ShortImagesStillFitTheirTransition()
    {
        var s = new TimelapseSettings { SecondsPerImage = 1, DateTiming = true, Transition = Transition.Crossfade, TransitionSeconds = 0.8 };
        var t = new Timeline(OnDays(0, 1, 100, 200, 300), s);
        for (double time = 0; time < t.Duration; time += 0.01) Assert.InRange(t.At(time).Blend, 0, 1);
        Assert.InRange(t.At(t.StartOf(1) - 0.001).Blend, 0.9f, 1f);
        Assert.Equal(0, t.At(t.StartOf(1)).Blend);
    }

    [Fact]
    public void FollowsTimeOrDates()
    {
        var s = new TimelapseSettings { SecondsPerImage = 1, EndHoldSeconds = 2 };
        var images = OnDays(0, 10, 100);
        var timeline = new Timeline(images, s);
        var track = new ProgressTrack(images, timeline, s, CultureInfo.InvariantCulture);
        Assert.Equal([0, 0.5, 1, 1], new[] { 0, 1.5, 3, 5 }.Select(track.At));
        s.ProgressFollows = ProgressFollows.Dates;
        track = new(images, timeline, s, CultureInfo.InvariantCulture);
        Assert.Equal([0, 0.05, 0.1, 1, 1], new[] { 0, 0.5, 1, 2, 5 }.Select(x => Math.Round(track.At(x), 6)));
        images.Reverse();
        Assert.Equal(0.9, new ProgressTrack(images, timeline, s, CultureInfo.InvariantCulture).At(1), 6);
        Assert.Equal(1, new ProgressTrack(OnDays(3), new(OnDays(3), s), s, CultureInfo.InvariantCulture).At(1));
    }

    [Fact]
    public void DrawsWhereAndHowItWasAsked()
    {
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        var s = new TimelapseSettings { ProgressColor = new() { A = 255, R = 255 }, ProgressTrackColor = new() { A = 255, B = 255 }, ProgressThickness = 5 };
        (int, int, int) red = (255, 0, 0), blue = (0, 0, 255), black = (0, 0, 0);
        var px = Draw(0.5);
        Assert.Equal((red, blue, black), (px(100, 176), px(220, 176), px(100, 100)));
        s.ProgressPlace = ProgressPlace.Top;
        s.ProgressMargin = 10;
        s.ProgressWidth = 50;
        px = Draw(0.5);
        Assert.Equal((black, red, blue, black), (px(40, 22), px(120, 22), px(200, 22), px(120, 5)));
        foreach (var look in Enum.GetValues<ProgressLook>())
            foreach (var place in Enum.GetValues<ProgressPlace>())
            {
                (s.ProgressLook, s.ProgressPlace, s.ProgressDates) = (look, place, true);
                foreach (double value in new[] { 0, 0.3, 1 }) Draw(value);
            }

        Func<int, int, (int, int, int)> Draw(double value)
        {
            var images = OnDays(0, 10, 11, 100);
            using var target = new CanvasRenderTarget(device, 320, 180, 96);
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(new Windows.UI.Color { A = 255 });
                new ProgressTrack(images, new(images, s), s, CultureInfo.InvariantCulture).Draw(ds, 320, 180, value);
            }
            return AlignTests.Reader(target);
        }
    }
}
