using System.Globalization;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>Draws one timelapse frame. Used for both preview and export, so what you see is what you get.</summary>
public static class FrameRenderer
{
    /// <param name="width">Frame width in drawing units; scale via the session's transform.</param>
    /// <param name="next">Image to blend in, with opacity <paramref name="blend"/>.</param>
    public static void Draw(CanvasDrawingSession ds, float width, float height, TimelapseSettings s,
        CanvasBitmap? current, CanvasBitmap? next, float blend, DateTime? date, CultureInfo culture)
    {
        var frame = new Rect(0, 0, width, height);
        using (ds.CreateLayer(1, frame)) DrawImage(ds, frame, s, current);
        if (next is not null && blend > 0)
            using (ds.CreateLayer(blend, frame)) DrawImage(ds, frame, s, next);
        if (s.ShowDate && date is { } d) DrawStamp(ds, frame, PictureArea(frame, s, blend >= 0.5f && next is not null ? next : current), s,
                DateFormats.Format(d, s, culture));
    }

    private static void DrawImage(CanvasDrawingSession ds, Rect frame, TimelapseSettings s, CanvasBitmap? bitmap)
    {
        ds.FillRectangle(frame, s.Background switch
        {
            BackgroundColor.White => Color.FromArgb(255, 255, 255, 255),
            BackgroundColor.Gray => Color.FromArgb(255, 64, 64, 64),
            _ => Color.FromArgb(255, 0, 0, 0),
        });
        if (bitmap is null) return;

        var source = bitmap.Bounds;
        if (s.FitMode == FitMode.BlurredBackground)
        {
            using var blur = new GaussianBlurEffect
            {
                Source = bitmap,
                BlurAmount = (float)Math.Clamp(Math.Max(source.Width, source.Height) * 0.02, 1, 100),
                BorderMode = EffectBorderMode.Hard,
                Optimization = EffectOptimization.Speed,
            };
            ds.DrawImage(blur, frame, CropToAspect(source, frame.Width / frame.Height));
            ds.FillRectangle(frame, Color.FromArgb(90, 0, 0, 0));
        }

        if (s.FitMode == FitMode.Fill)
        {
            ds.DrawImage(bitmap, frame, CropToAspect(source, frame.Width / frame.Height), 1,
                CanvasImageInterpolation.HighQualityCubic);
            return;
        }
        ds.DrawImage(bitmap, PictureArea(frame, s, bitmap), source, 1, CanvasImageInterpolation.HighQualityCubic);
    }

    /// <summary>The part of the frame covered by the picture itself, without bars or blurred background.</summary>
    private static Rect PictureArea(Rect frame, TimelapseSettings s, CanvasBitmap? bitmap)
    {
        if (bitmap is null || s.FitMode == FitMode.Fill) return frame;
        var source = bitmap.Bounds;
        double scale = Math.Min(frame.Width / source.Width, frame.Height / source.Height);
        double w = source.Width * scale, h = source.Height * scale;
        return new Rect((frame.Width - w) / 2, (frame.Height - h) / 2, w, h);
    }

    private static Rect CropToAspect(Rect r, double aspect)
    {
        double w = Math.Min(r.Width, r.Height * aspect), h = Math.Min(r.Height, r.Width / aspect);
        return new Rect((r.Width - w) / 2, (r.Height - h) / 2, w, h);
    }

    private static void DrawStamp(CanvasDrawingSession ds, Rect frame, Rect picture, TimelapseSettings s, string text)
    {
        // The size follows the frame, so it stays constant when pictures have different shapes.
        float unit = (float)Math.Min(frame.Width, frame.Height);
        float width = (float)picture.Width, height = (float)picture.Height;
        float size = unit * (float)s.StampSize / 100;
        float margin = unit * 0.035f, padX = size * 0.5f, padY = size * 0.22f;

        using var format = new CanvasTextFormat
        {
            FontFamily = "Segoe UI",
            FontSize = size,
            FontWeight = new Windows.UI.Text.FontWeight(600),
            WordWrapping = CanvasWordWrapping.NoWrap,
        };
        using var layout = new CanvasTextLayout(ds, text, format, 0, 0);
        var b = layout.LayoutBounds;
        float textW = (float)b.Width, textH = (float)b.Height;

        // A long format on a narrow picture must shrink rather than run off the edge.
        float scale = Math.Min(1, (width - 2 * margin) / (textW + 2 * padX));
        float boxW = (textW + 2 * padX) * scale, boxH = (textH + 2 * padY) * scale;
        float x = s.StampPosition switch
        {
            StampPosition.TopLeft or StampPosition.BottomLeft => margin,
            StampPosition.TopCenter or StampPosition.BottomCenter => (width - boxW) / 2,
            _ => width - margin - boxW,
        };
        float y = s.StampPosition <= StampPosition.TopRight ? margin : height - margin - boxH;

        var color = s.StampColor switch
        {
            StampColor.Black => Color.FromArgb(255, 0, 0, 0),
            StampColor.Yellow => Color.FromArgb(255, 255, 221, 64),
            StampColor.Orange => Color.FromArgb(255, 255, 140, 40),
            _ => Color.FromArgb(255, 255, 255, 255),
        };
        bool darkText = s.StampColor == StampColor.Black;
        byte contrast = darkText ? (byte)255 : (byte)0;

        var previous = ds.Transform;
        ds.Transform = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation((float)picture.X + x, (float)picture.Y + y) * previous;
        var origin = new Vector2(padX - (float)b.X, padY - (float)b.Y);
        if (s.StampBox)
        {
            ds.FillRoundedRectangle(0, 0, textW + 2 * padX, textH + 2 * padY, size * 0.3f, size * 0.3f,
                Color.FromArgb(150, contrast, contrast, contrast));
        }
        else
        {
            // Without a box, an outline keeps the date readable on any picture.
            using var outline = CanvasGeometry.CreateText(layout);
            using var round = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
            ds.DrawGeometry(outline, origin, Color.FromArgb(170, contrast, contrast, contrast), size * 0.1f, round);
        }
        ds.DrawTextLayout(layout, origin, color);
        ds.Transform = previous;
    }
}
