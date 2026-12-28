using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Foundation;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>A photo to draw, with how to align it.</summary>
public readonly record struct Picture(CanvasBitmap? Bitmap, AlignPose? Pose = null);

/// <summary>Draws one timelapse frame. Used for both preview and export, so what you see is what you get.</summary>
public static class FrameRenderer
{
    /// <param name="width">Frame width in drawing units; scale via the session's transform.</param>
    /// <param name="next">Image to blend in, with opacity <paramref name="blend"/>.</param>
    /// <param name="text">Date text to draw on the picture, or null for none.</param>
    public static void Draw(CanvasDrawingSession ds, float width, float height, TimelapseSettings s,
        Picture current, Picture next, float blend, string? text)
    {
        var frame = new Rect(0, 0, width, height);
        using (ds.CreateLayer(1, frame)) DrawImage(ds, frame, s, current);
        if (next.Bitmap is not null && blend > 0)
            using (ds.CreateLayer(blend, frame)) DrawImage(ds, frame, s, next);
        if (!s.ShowDate || string.IsNullOrWhiteSpace(text)) return;
        using var stamp = new Stamp(ds, frame, PictureArea(frame, s, blend >= 0.5f && next.Bitmap is not null ? next.Bitmap : current.Bitmap), s.Stamp, text);
        stamp.Draw(ds);
    }

    private static void DrawImage(CanvasDrawingSession ds, Rect frame, TimelapseSettings s, Picture picture)
    {
        ds.FillRectangle(frame, s.Background switch
        {
            BackgroundColor.White => Color.FromArgb(255, 255, 255, 255),
            BackgroundColor.Gray => Color.FromArgb(255, 64, 64, 64),
            _ => Color.FromArgb(255, 0, 0, 0),
        });
        if (picture.Bitmap is not { } bitmap) return;

        var source = bitmap.Bounds;
        if (s.FitMode == FitMode.BlurredBackground)
        {
            using var blur = Blur(bitmap);
            ds.DrawImage(blur, frame, CropToAspect(source, frame.Width / frame.Height));
            ds.FillRectangle(frame, Color.FromArgb(90, 0, 0, 0));
        }

        if (s.AutoAlign && picture.Pose is { } pose)
        {
            DrawAligned(ds, frame, s, bitmap, pose);
            return;
        }
        if (s.FitMode == FitMode.Fill)
        {
            ds.DrawImage(bitmap, frame, CropToAspect(source, frame.Width / frame.Height), 1,
                CanvasImageInterpolation.HighQualityCubic);
            return;
        }
        ds.DrawImage(bitmap, PictureArea(frame, s, bitmap), source, 1, CanvasImageInterpolation.HighQualityCubic);
    }

    private static void DrawAligned(CanvasDrawingSession ds, Rect frame, TimelapseSettings s, CanvasBitmap bitmap, AlignPose pose)
    {
        var source = bitmap.Bounds;
        var area = PictureArea(frame, s, bitmap);
        double fit = Math.Max(area.Width / source.Width, area.Height / source.Height); // Equal unless edges are cropped.
        double unit = Math.Max(source.Width, source.Height) * fit, zoom = s.AlignZoom / 100;
        var (re, im) = ((float)(pose.Re * zoom * fit), (float)(pose.Im * zoom * fit));
        var place = Matrix3x2.CreateTranslation((float)(-source.Width / 2), (float)(-source.Height / 2))
            * new Matrix3x2(re, im, -im, re,
                (float)(area.X + area.Width / 2 + pose.X * zoom * unit), (float)(area.Y + area.Height / 2 + pose.Y * zoom * unit));

        using var clip = ds.CreateLayer(1, area);
        if (s.AlignEdges == AlignEdges.Blur)
        {
            using var blur = Blur(bitmap);
            ds.DrawImage(blur, area, CropToAspect(source, area.Width / area.Height));
        }
        var previous = ds.Transform;
        ds.Transform = place * previous;
        ds.DrawImage(bitmap, source, source, 1, CanvasImageInterpolation.HighQualityCubic);
        ds.Transform = previous;
    }

    private static GaussianBlurEffect Blur(CanvasBitmap bitmap) => new()
    {
        Source = bitmap,
        BlurAmount = (float)Math.Clamp(Math.Max(bitmap.Bounds.Width, bitmap.Bounds.Height) * 0.02, 1, 100),
        BorderMode = EffectBorderMode.Hard,
        Optimization = EffectOptimization.Speed,
    };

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
