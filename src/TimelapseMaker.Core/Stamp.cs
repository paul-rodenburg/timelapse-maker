using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>The date text, measured and placed on a picture. The designer uses the same measurements for dragging.</summary>
public sealed class Stamp : IDisposable
{
    private readonly StampStyle _style;
    private readonly CanvasTextFormat _format;
    private readonly CanvasTextLayout _layout;
    private readonly Vector2 _origin;
    private readonly float _size;

    public Stamp(ICanvasResourceCreator device, Rect frame, Rect picture, StampStyle style, string text)
    {
        _style = style;
        Picture = picture;
        // The size follows the frame, so it stays constant when pictures have different shapes.
        _size = (float)(Math.Min(frame.Width, frame.Height) * style.Size / 100);
        _format = new CanvasTextFormat
        {
            FontFamily = style.FontFamily,
            FontSize = _size,
            FontWeight = new Windows.UI.Text.FontWeight((ushort)(style.Bold ? 700 : 400)),
            FontStyle = style.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
            WordWrapping = CanvasWordWrapping.NoWrap,
        };
        // Lines of different lengths line up with the side of the picture they are on.
        _format.HorizontalAlignment = style.X < 0.34 ? CanvasHorizontalAlignment.Left
            : style.X > 0.66 ? CanvasHorizontalAlignment.Right : CanvasHorizontalAlignment.Center;
        _layout = new CanvasTextLayout(device, text, _format, 0, 0);
        if (style.LetterSpacing > 0)
            _layout.SetCharacterSpacing(0, text.Length, 0, _size * (float)style.LetterSpacing / 100, 0);

        var bounds = _layout.LayoutBounds;
        float padding = style.Box ? _size * (float)style.BoxPadding / 100 : 0;
        Width = (float)bounds.Width + 2 * padding;
        Height = (float)bounds.Height + padding; // The line height already contains space above and below.
        _origin = new Vector2(padding - (float)bounds.X, padding / 2 - (float)bounds.Y);

        Radians = (float)(style.Rotation * Math.PI / 180);
        double cos = Math.Abs(Math.Cos(Radians)), sin = Math.Abs(Math.Sin(Radians));
        double w = Width * cos + Height * sin, h = Width * sin + Height * cos;
        // A text that does not fit must shrink rather than run off the picture.
        Scale = (float)Math.Min(1, Math.Min(picture.Width / w, picture.Height / h));
        BoundsWidth = w * Scale;
        BoundsHeight = h * Scale;
        Center = new Vector2(
            (float)(picture.X + BoundsWidth / 2 + style.X * (picture.Width - BoundsWidth)),
            (float)(picture.Y + BoundsHeight / 2 + style.Y * (picture.Height - BoundsHeight)));
    }

    public Rect Picture { get; }
    public Vector2 Center { get; }
    public float Width { get; }
    public float Height { get; }
    public float Scale { get; }
    public float Radians { get; }

    /// <summary>Size of the upright rectangle around the rotated text, in frame units.</summary>
    public double BoundsWidth { get; }
    public double BoundsHeight { get; }

    /// <summary>Maps the unrotated text box, from (0, 0) to (Width, Height), to the frame.</summary>
    public Matrix3x2 Transform => Matrix3x2.CreateTranslation(-Width / 2, -Height / 2) * Matrix3x2.CreateScale(Scale)
        * Matrix3x2.CreateRotation(Radians) * Matrix3x2.CreateTranslation(Center);

    /// <summary>The style position that puts the center of the text at the given point of the frame.</summary>
    public (double X, double Y) PositionFor(Vector2 center)
    {
        static double Fraction(double offset, double free) => free < 0.5 ? 0.5 : Math.Clamp(offset / free, 0, 1);
        return (Fraction(center.X - Picture.X - BoundsWidth / 2, Picture.Width - BoundsWidth),
                Fraction(center.Y - Picture.Y - BoundsHeight / 2, Picture.Height - BoundsHeight));
    }

    public void Draw(CanvasDrawingSession ds)
    {
        var previous = ds.Transform;
        ds.Transform = Transform * previous;
        if (_style.Box && _style.BoxColor.A > 0)
        {
            float radius = Math.Min(Width, Height) / 2 * (float)_style.BoxRadius / 100;
            ds.FillRoundedRectangle(0, 0, Width, Height, radius, radius, _style.BoxColor);
        }
        if (_style.Shadow && _style.ShadowStrength > 0)
        {
            using var text = new CanvasCommandList(ds);
            using (var inner = text.CreateDrawingSession()) DrawText(inner);
            using var shadow = new ShadowEffect
            {
                Source = text,
                BlurAmount = Math.Max(0.5f, _size * 0.08f),
                ShadowColor = Color.FromArgb((byte)(_style.ShadowStrength * 2.55), 0, 0, 0),
            };
            ds.DrawImage(shadow, _size * 0.05f, _size * 0.06f);
        }
        DrawText(ds);
        ds.Transform = previous;
    }

    private void DrawText(CanvasDrawingSession ds)
    {
        if (_style.Outline)
        {
            using var geometry = CanvasGeometry.CreateText(_layout);
            using var round = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
            // Half of the line falls behind the letters.
            ds.DrawGeometry(geometry, _origin, _style.OutlineColor, _size * (float)_style.OutlineWidth / 50, round);
        }
        ds.DrawTextLayout(_layout, _origin, _style.Color);
    }

    public void Dispose()
    {
        _layout.Dispose();
        _format.Dispose();
    }
}
