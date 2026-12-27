using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TimelapseMaker.Core;

/// <summary>All user settings. Observable so the UI can bind to it, serializable so it can be remembered.</summary>
public sealed partial class TimelapseSettings : ObservableObject
{
    public const double MinSecondsPerImage = 0.05;
    public const double MaxSecondsPerImage = 60;

    [ObservableProperty] public partial AppLanguage Language { get; set; }

    // Selection
    [ObservableProperty] public partial bool IncludeSubfolders { get; set; }
    [ObservableProperty] public partial SortOrder Order { get; set; }
    [ObservableProperty] public partial DateSource DateSource { get; set; }
    [ObservableProperty] public partial Thinning Thinning { get; set; }
    [ObservableProperty] public partial double SimilarityThreshold { get; set; } = 60;
    [ObservableProperty] public partial MatchMode MatchMode { get; set; }

    // Date range is specific to the opened folder, so it is not remembered.
    [ObservableProperty, JsonIgnore] public partial DateTimeOffset? FromDate { get; set; }
    [ObservableProperty, JsonIgnore] public partial DateTimeOffset? ToDate { get; set; }

    // Playback
    [ObservableProperty] public partial double SecondsPerImage { get; set; } = 0.5;
    [ObservableProperty] public partial Transition Transition { get; set; }
    [ObservableProperty] public partial double TransitionSeconds { get; set; } = 0.2;
    [ObservableProperty] public partial double EndHoldSeconds { get; set; } = 1;
    [ObservableProperty] public partial bool Loop { get; set; } = true;
    [ObservableProperty] public partial FitMode FitMode { get; set; }
    [ObservableProperty] public partial BackgroundColor Background { get; set; }

    // Date stamp
    [ObservableProperty] public partial bool ShowDate { get; set; } = true;
    [ObservableProperty] public partial int DateFormatIndex { get; set; }
    [ObservableProperty] public partial string CustomDateFormat { get; set; } = "ddd d MMM yyyy, HH:mm";
    [ObservableProperty] public partial StampPosition StampPosition { get; set; } = StampPosition.BottomRight;
    [ObservableProperty] public partial StampColor StampColor { get; set; }
    [ObservableProperty] public partial double StampSize { get; set; } = 5;
    [ObservableProperty] public partial bool StampBox { get; set; } = true;

    // Video
    [ObservableProperty] public partial AspectRatio AspectRatio { get; set; }
    [ObservableProperty] public partial Resolution Resolution { get; set; } = Resolution.P1080;
    [ObservableProperty] public partial FrameRate FrameRate { get; set; } = FrameRate.Fps30;
    [ObservableProperty] public partial VideoQuality Quality { get; set; } = VideoQuality.Normal;
    [ObservableProperty] public partial VideoCodec Codec { get; set; }

    // A cleared number box reports NaN; keep the last real value instead.
    partial void OnSecondsPerImageChanged(double oldValue, double newValue) { if (double.IsNaN(newValue)) SecondsPerImage = oldValue; }
    partial void OnTransitionSecondsChanged(double oldValue, double newValue) { if (double.IsNaN(newValue)) TransitionSeconds = oldValue; }
    partial void OnEndHoldSecondsChanged(double oldValue, double newValue) { if (double.IsNaN(newValue)) EndHoldSeconds = oldValue; }

    [JsonIgnore] public int Fps => FrameRate switch
    {
        FrameRate.Fps24 => 24, FrameRate.Fps25 => 25, FrameRate.Fps60 => 60, _ => 30,
    };

    /// <summary>Output frame size in pixels; always even, as video encoders require.</summary>
    [JsonIgnore] public (int Width, int Height) FrameSize
    {
        get
        {
            int s = Resolution switch
            {
                Resolution.P720 => 720, Resolution.P1440 => 1440, Resolution.P2160 => 2160, _ => 1080,
            };
            static int Even(double v) => (int)Math.Round(v / 2) * 2;
            return AspectRatio switch
            {
                AspectRatio.Portrait9x16 => (s, Even(s * 16 / 9.0)),
                AspectRatio.Landscape4x3 => (Even(s * 4 / 3.0), s),
                AspectRatio.Portrait3x4 => (s, Even(s * 4 / 3.0)),
                AspectRatio.Square => (s, s),
                // Keep the 16:9 width so that 4K stays within what H.264 encoders accept.
                AspectRatio.Ultrawide21x9 => (Even(s * 16 / 9.0), Even(s * 16 / 21.0)),
                _ => (Even(s * 16 / 9.0), s),
            };
        }
    }

    [JsonIgnore] public uint Bitrate
    {
        get
        {
            var (w, h) = FrameSize;
            double bitsPerPixel = Quality switch
            {
                VideoQuality.Small => 0.06, VideoQuality.High => 0.25, _ => 0.13,
            };
            if (Codec == VideoCodec.Hevc) bitsPerPixel *= 0.65;
            return (uint)Math.Clamp(w * (double)h * Fps * bitsPerPixel, 1_000_000, 120_000_000);
        }
    }

    public TimelapseSettings Clone()
    {
        var copy = FromJson(ToJson());
        copy.FromDate = FromDate;
        copy.ToDate = ToDate;
        return copy;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Reads settings; missing, damaged or out-of-range values fall back to something valid.</summary>
    public static TimelapseSettings FromJson(string json)
    {
        TimelapseSettings s;
        try { s = JsonSerializer.Deserialize<TimelapseSettings>(json, JsonOptions) ?? new(); }
        catch (JsonException) { return new(); }

        var defaults = new TimelapseSettings();
        foreach (var p in typeof(TimelapseSettings).GetProperties())
            if (p.PropertyType.IsEnum && p.CanWrite && !Enum.IsDefined(p.PropertyType, p.GetValue(s)!))
                p.SetValue(s, p.GetValue(defaults));
        s.SimilarityThreshold = Math.Clamp(s.SimilarityThreshold, 0, 100);
        s.SecondsPerImage = Math.Clamp(s.SecondsPerImage, MinSecondsPerImage, MaxSecondsPerImage);
        s.TransitionSeconds = Math.Clamp(s.TransitionSeconds, 0, 10);
        s.EndHoldSeconds = Math.Clamp(s.EndHoldSeconds, 0, 30);
        s.StampSize = Math.Clamp(s.StampSize, 2, 15);
        s.DateFormatIndex = Math.Clamp(s.DateFormatIndex, 0, DateFormats.CustomIndex);
        s.CustomDateFormat ??= defaults.CustomDateFormat;
        return s;
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
