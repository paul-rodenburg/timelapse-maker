using System.Globalization;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>The progress bar on the video: where it is at any moment, and how it is drawn.</summary>
public sealed class ProgressTrack
{
    private readonly TimelapseSettings _settings;
    private readonly Timeline _timeline;
    private readonly DateTime[] _dates;
    private readonly float[] _marks;
    private readonly string _from = "", _to = "";

    public ProgressTrack(IReadOnlyList<ImageItem> images, Timeline timeline, TimelapseSettings settings, CultureInfo culture)
    {
        (_settings, _timeline) = (settings, timeline);
        _dates = images.Select(i => i.GetDate(settings.DateSource).Date).ToArray();
        _marks = new float[_dates.Length];
        for (int i = 0; i < _marks.Length; i++) _marks[i] = (float)At(timeline.StartOf(i));
        if (_dates.Length == 0) return;
        // Dates on the same day would be the same text twice.
        var format = _dates[0].Date == _dates[^1].Date ? "t" : "d MMM yyyy";
        (_from, _to) = (_dates[0].ToString(format, culture), _dates[^1].ToString(format, culture));
    }

    /// <summary>The filled part of the bar, from 0 to 1.</summary>
    public double At(double seconds)
    {
        if (_dates.Length == 0) return 0;
        if (_settings.ProgressFollows == ProgressFollows.Dates && _dates[0] != _dates[^1])
        {
            int index = _timeline.At(seconds).Index;
            var date = index == _dates.Length - 1 ? _dates[index]
                : _dates[index] + (_dates[index + 1] - _dates[index]) * _timeline.Within(index, seconds);
            return Math.Clamp((date - _dates[0]) / (_dates[^1] - _dates[0]), 0, 1);
        }
        return Math.Clamp(seconds / _timeline.End, 0, 1);
    }

    public void Draw(CanvasDrawingSession ds, float width, float height, double value)
    {
        var s = _settings;
        float side = Math.Min(width, height), thickness = side * (float)s.ProgressThickness / 100;
        float length = width * (float)s.ProgressWidth / 100, x = (width - length) / 2;
        float margin = side * (float)s.ProgressMargin / 100;
        // Marks and the marker stick out, and must stay in the frame.
        float reach = s.ProgressLook == ProgressLook.Bar ? thickness / 2 : thickness * 1.5f;
        bool top = s.ProgressPlace == ProgressPlace.Top;
        float y = top ? margin + reach : height - margin - reach;
        if (s.ProgressLook != ProgressLook.Bar) (x, length) = (Math.Max(x, reach), Math.Min(length, width - 2 * reach));
        // A bar across the full width looks better with square ends.
        float radius = s.ProgressWidth >= 100 && s.ProgressLook == ProgressLook.Bar ? 0 : thickness / 2;
        float filled = length * (float)value;

        ds.FillRoundedRectangle(x, y - thickness / 2, length, thickness, radius, radius, s.ProgressTrackColor);
        if (s.ProgressLook == ProgressLook.Timeline)
        {
            float line = Math.Max(1, thickness * 0.3f), last = float.NegativeInfinity;
            foreach (float mark in _marks)
            {
                float at = x + length * mark;
                if (at - last < line * 2) continue; // Photos close together would become one block.
                last = at;
                ds.FillRectangle(at - line / 2, y - thickness * 1.3f, line, thickness * 2.6f, mark <= value ? s.ProgressColor : s.ProgressTrackColor);
            }
        }
        // Clipping, rather than a shorter rounded bar, keeps the left end the same shape from the start.
        if (filled > 0)
            using (ds.CreateLayer(1, new Rect(x, 0, filled, height)))
                ds.FillRoundedRectangle(x, y - thickness / 2, length, thickness, radius, radius, s.ProgressColor);
        if (s.ProgressLook != ProgressLook.Bar) ds.FillCircle(x + filled, y, thickness * 1.5f, s.ProgressColor);

        if (!s.ProgressDates) return;
        float size = side * 0.028f, gap = size * 0.5f, inset = Math.Max(x, size * 0.8f);
        DrawLabel(_from, CanvasHorizontalAlignment.Left);
        DrawLabel(_to, CanvasHorizontalAlignment.Right);

        void DrawLabel(string text, CanvasHorizontalAlignment side)
        {
            using var format = new CanvasTextFormat
            {
                FontFamily = "Segoe UI", FontSize = size, FontWeight = new(600), WordWrapping = CanvasWordWrapping.NoWrap,
                HorizontalAlignment = side,
            };
            using var layout = new CanvasTextLayout(ds, text, format, width - 2 * inset, 0);
            var at = new Vector2(inset, top ? y + reach + gap : y - reach - gap - (float)layout.LayoutBounds.Height);
            // Readable on both light and dark pictures.
            ds.DrawTextLayout(layout, at + new Vector2(size * 0.06f), Color.FromArgb(190, 0, 0, 0));
            ds.DrawTextLayout(layout, at, Color.FromArgb(255, 255, 255, 255));
        }
    }
}
