using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>How the date text looks and where it is, as edited in the text designer.</summary>
public sealed partial class StampStyle : ObservableObject
{
    // Text
    [ObservableProperty] public partial string Template { get; set; } = "{date}";
    [ObservableProperty] public partial int DateFormatIndex { get; set; }
    [ObservableProperty] public partial string CustomDateFormat { get; set; } = "ddd d MMM yyyy, HH:mm";
    [ObservableProperty] public partial bool Uppercase { get; set; }

    /// <summary>
    /// Position as a fraction of the free space around the text: 0 touches the left or top edge of the picture and
    /// 1 the right or bottom edge. The text therefore always stays on the picture, however long the date is.
    /// </summary>
    [ObservableProperty] public partial double X { get; set; } = 0.97;
    [ObservableProperty] public partial double Y { get; set; } = 0.96;
    [ObservableProperty] public partial double Rotation { get; set; }

    // Font. Sizes are percentages: of the video's shortest side for the text, of the text size for everything else.
    [ObservableProperty] public partial string FontFamily { get; set; } = "Segoe UI";
    [ObservableProperty] public partial double Size { get; set; } = 5;
    [ObservableProperty] public partial bool Bold { get; set; } = true;
    [ObservableProperty] public partial bool Italic { get; set; }
    [ObservableProperty] public partial double LetterSpacing { get; set; }
    [ObservableProperty] public partial Color Color { get; set; } = Color.FromArgb(255, 255, 255, 255);

    [ObservableProperty] public partial bool Box { get; set; } = true;
    [ObservableProperty] public partial Color BoxColor { get; set; } = Color.FromArgb(150, 0, 0, 0);
    [ObservableProperty] public partial double BoxPadding { get; set; } = 45;
    [ObservableProperty] public partial double BoxRadius { get; set; } = 30;

    [ObservableProperty] public partial bool Outline { get; set; }
    [ObservableProperty] public partial Color OutlineColor { get; set; } = Color.FromArgb(255, 0, 0, 0);
    [ObservableProperty] public partial double OutlineWidth { get; set; } = 10;

    [ObservableProperty] public partial bool Shadow { get; set; }
    [ObservableProperty] public partial double ShadowStrength { get; set; } = 70;

    public const double MinSize = 1.5, MaxSize = 30;

    public StampStyle Clone()
    {
        var copy = new StampStyle();
        copy.CopyFrom(this);
        return copy;
    }

    public void CopyFrom(StampStyle other)
    {
        foreach (var p in typeof(StampStyle).GetProperties())
            if (p.CanWrite && p.CanRead) p.SetValue(this, p.GetValue(other));
    }

    /// <summary>Brings values from a file back within the range the designer allows.</summary>
    public void Repair()
    {
        static double Clamp(double v, double min, double max, double fallback) => double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
        var d = new StampStyle();
        Template = string.IsNullOrWhiteSpace(Template) ? d.Template : Template;
        FontFamily = string.IsNullOrWhiteSpace(FontFamily) ? d.FontFamily : FontFamily;
        CustomDateFormat ??= d.CustomDateFormat;
        DateFormatIndex = Math.Clamp(DateFormatIndex, 0, DateFormats.CustomIndex);
        X = Clamp(X, 0, 1, d.X);
        Y = Clamp(Y, 0, 1, d.Y);
        Rotation = Clamp(Rotation, -180, 180, 0);
        Size = Clamp(Size, MinSize, MaxSize, d.Size);
        LetterSpacing = Clamp(LetterSpacing, 0, 100, 0);
        BoxPadding = Clamp(BoxPadding, 0, 200, d.BoxPadding);
        BoxRadius = Clamp(BoxRadius, 0, 100, d.BoxRadius);
        OutlineWidth = Clamp(OutlineWidth, 1, 40, d.OutlineWidth);
        ShadowStrength = Clamp(ShadowStrength, 0, 100, d.ShadowStrength);
    }

    /// <summary>The text for one photo. {date} is the formatted date, {day} counts days from the first photo.</summary>
    public string TextFor(DateTime date, DateTime first, CultureInfo culture)
    {
        var format = DateFormatIndex < DateFormats.Patterns.Length ? DateFormats.Patterns[DateFormatIndex] : CustomDateFormat;
        var text = Template
            .Replace("{date}", DateFormats.Format(date, format, culture), StringComparison.OrdinalIgnoreCase)
            .Replace("{day}", ((date.Date - first.Date).Days + 1).ToString(culture), StringComparison.OrdinalIgnoreCase);
        return Uppercase ? text.ToUpper(culture) : text;
    }
}

/// <summary>Stores colors as #AARRGGBB.</summary>
internal sealed class ColorJsonConverter : JsonConverter<Color>
{
    public override Color Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var text = reader.GetString() ?? "";
        if (text.Length != 9 || !uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
            throw new JsonException($"Not a color: {text}");
        return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public override void Write(Utf8JsonWriter writer, Color c, JsonSerializerOptions options) =>
        writer.WriteStringValue($"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
}
