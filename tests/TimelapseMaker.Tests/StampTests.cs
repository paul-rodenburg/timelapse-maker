using System.Numerics;
using Microsoft.Graphics.Canvas;
using TimelapseMaker.Core;
using Windows.Foundation;

namespace TimelapseMaker.Tests;

public class StampTests
{
    private static readonly Rect Frame = new(0, 0, 1920, 1080), Picture = new(240, 0, 1440, 1080);

    private static Stamp Measure(StampStyle style, string text = "5 maart 2024") => new(CanvasDevice.GetSharedDevice(), Frame, Picture, style, text);

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(1, 0, 90)]
    [InlineData(0.3, 1, -37)]
    public void StaysOnPicture(double x, double y, double rotation)
    {
        foreach (var size in new[] { 3.0, 12, 30 })
            foreach (var text in new[] { "1", "woensdag 25 september 2024 om 14:05", "a\nlonger line" })
            {
                using var s = Measure(new() { X = x, Y = y, Rotation = rotation, Size = size, LetterSpacing = 20 }, text);
                foreach (var corner in new Vector2[] { new(0, 0), new(s.Width, 0), new(0, s.Height), new(s.Width, s.Height) })
                {
                    var p = Vector2.Transform(corner, s.Transform);
                    Assert.InRange(p.X, Picture.Left - 0.5, Picture.Right + 0.5);
                    Assert.InRange(p.Y, Picture.Top - 0.5, Picture.Bottom + 0.5);
                }
            }
    }

    [Fact]
    public void DraggingReturnsTheSamePosition()
    {
        using var s = Measure(new() { X = 0.3, Y = 0.7, Rotation = 20 });
        var (x, y) = s.PositionFor(s.Center);
        Assert.Equal(0.3, x, 3);
        Assert.Equal(0.7, y, 3);
        Assert.Equal((1.0, 0.0), s.PositionFor(new(99999, -99999)));
    }

    [Fact]
    public void DrawsWhereItWasMeasured()
    {
        foreach (var x in new[] { 0.0, 0.5, 1 })
        {
            var style = new StampStyle { X = x, Y = 0.5, Box = false, Outline = true, Shadow = true, Size = 10 };
            using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96);
            using var s = Measure(style);
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(Windows.UI.Color.FromArgb(255, 0, 0, 255));
                s.Draw(ds);
            }
            var px = target.GetPixelBytes();
            double left = s.Center.X - s.BoundsWidth / 2, right = s.Center.X + s.BoundsWidth / 2;
            int minX = 1920, maxX = 0;
            for (int yy = 0; yy < 1080; yy += 2)
                for (int xx = 0; xx < 1920; xx++)
                    if (px[(yy * 1920 + xx) * 4 + 2] > 200) (minX, maxX) = (Math.Min(minX, xx), Math.Max(maxX, xx));
            Assert.InRange(minX, left - 2, left + 40);
            Assert.InRange(maxX, right - 40, right + 2);
        }
    }

    [Fact]
    public void FillsInTheText()
    {
        var style = new StampStyle { Template = "Dag {day}: {date}", Uppercase = true };
        Assert.Equal("DAG 3: 5 MAART 2024", style.TextFor(new(2024, 3, 5, 1, 0, 0), new(2024, 3, 3, 23, 0, 0), new("nl-NL")));
    }

    [Fact]
    public void CopiesEveryValue()
    {
        var style = new StampStyle { Template = "x", Rotation = 5, BoxRadius = 12, Italic = true };
        Assert.Equal(new TimelapseSettings { Stamp = style }.ToJson(), new TimelapseSettings { Stamp = style.Clone() }.ToJson());
    }

    [Fact]
    public void AppSettingsRoundTrip()
    {
        var s = new AppSettings { Theme = AppTheme.Dark, Language = AppLanguage.Dutch, ExportFolder = "C:\\x", Defaults = new() { SecondsPerImage = 2 } };
        Assert.Equal(s.ToJson(), AppSettings.FromJson(s.ToJson()).ToJson());
        Assert.Equal(AppTheme.System, AppSettings.FromJson("""{"Theme":42,"Defaults":null}""").Theme);
    }
}
