using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Foundation;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>Draws one timelapse frame. Used for both preview and export, so what you see is what you get.</summary>
public static class FrameRenderer
{
    /// <param name="width">Frame width in drawing units; scale via the session's transform.</param>
    /// <param name="next">Image to blend in, with opacity <paramref name="blend"/>.</param>
    /// <param name="text">Date text to draw on the picture, or null for none.</param>
    public static void Draw(CanvasDrawingSession ds, float width, float height, TimelapseSettings s,
        CanvasBitmap? current, CanvasBitmap? next, float blend, string? text)
    {
        var frame = new Rect(0, 0, width, height);
        using (ds.CreateLayer(1, frame)) DrawImage(ds, frame, s, current);
        if (next is not null && blend > 0)
            using (ds.CreateLayer(blend, frame)) DrawImage(ds, frame, s, next);
        if (!s.ShowDate || string.IsNullOrWhiteSpace(text)) return;
        using var stamp = new Stamp(ds, frame, PictureArea(frame, s, blend >= 0.5f && next is not null ? next : current), s.Stamp, text);
        stamp.Draw(ds);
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
    public static Rect PictureArea(Rect frame, TimelapseSettings s, CanvasBitmap? bitmap)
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
}
