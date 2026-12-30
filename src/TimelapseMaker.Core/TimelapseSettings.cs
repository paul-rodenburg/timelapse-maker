using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>The settings of one project. Observable so the UI can bind to it, serializable so it can be saved.</summary>
public sealed partial class TimelapseSettings : ObservableObject
{
    public const double MinSecondsPerImage = 0.05;
    public const double MaxSecondsPerImage = 60;

    // Selection
    [ObservableProperty] public partial SortOrder Order { get; set; }
    [ObservableProperty] public partial DateSource DateSource { get; set; }
    [ObservableProperty] public partial Thinning Thinning { get; set; }
    [ObservableProperty] public partial double SimilarityThreshold { get; set; } = 60;
    [ObservableProperty] public partial MatchMode MatchMode { get; set; }
    [ObservableProperty] public partial bool UseLocation { get; set; } = true;
    [ObservableProperty] public partial DateTimeOffset? FromDate { get; set; }
    [ObservableProperty] public partial DateTimeOffset? ToDate { get; set; }

    // Playback
    [ObservableProperty] public partial double SecondsPerImage { get; set; } = 0.5;
    [ObservableProperty] public partial Transition Transition { get; set; }
    [ObservableProperty] public partial double TransitionSeconds { get; set; } = 0.2;
    [ObservableProperty] public partial double EndHoldSeconds { get; set; } = 1;
    [ObservableProperty] public partial bool Loop { get; set; } = true;

    /// <summary>Longer breaks between photos last longer; the total duration stays the same.</summary>
    [ObservableProperty] public partial bool DateTiming { get; set; }
    /// <summary>Longest time for one photo with <see cref="DateTiming"/>, as a multiple of the normal one.</summary>
    [ObservableProperty] public partial double LongestGap { get; set; } = 4;
    [ObservableProperty] public partial FitMode FitMode { get; set; }
    [ObservableProperty] public partial BackgroundColor Background { get; set; }

    // Auto-align
    [ObservableProperty] public partial bool AutoAlign { get; set; }
    [ObservableProperty] public partial AlignEdges AlignEdges { get; set; }
    /// <summary>Percentage; zooming in hides the edges that aligned photos leave empty.</summary>
    [ObservableProperty] public partial double AlignZoom { get; set; } = 100;

    // Progress bar. Thickness and margin are percentages of the video's shortest side, the width one of its width.
    [ObservableProperty] public partial bool ShowProgress { get; set; }
    [ObservableProperty] public partial ProgressLook ProgressLook { get; set; }
    [ObservableProperty] public partial ProgressPlace ProgressPlace { get; set; }
    [ObservableProperty] public partial ProgressFollows ProgressFollows { get; set; }
    [ObservableProperty] public partial bool ProgressDates { get; set; }
    [ObservableProperty] public partial double ProgressThickness { get; set; } = 1;
    [ObservableProperty] public partial double ProgressWidth { get; set; } = 100;
    [ObservableProperty] public partial double ProgressMargin { get; set; }
    [ObservableProperty] public partial Color ProgressColor { get; set; } = Color.FromArgb(255, 255, 255, 255);
    [ObservableProperty] public partial Color ProgressTrackColor { get; set; } = Color.FromArgb(90, 255, 255, 255);

    // Date text. The designer replaces the style as a whole, so a change is one notification.
    [ObservableProperty] public partial bool ShowDate { get; set; } = true;
    [ObservableProperty] public partial StampStyle Stamp { get; set; } = new();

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

    partial void OnLongestGapChanged(double oldValue, double newValue) { if (double.IsNaN(newValue)) LongestGap = oldValue; }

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

    [JsonIgnore] public uint Bitrate => BitrateFor(Codec);

    public uint BitrateFor(VideoCodec codec)
    {
        var (w, h) = FrameSize;
        double bitsPerPixel = Quality switch
        {
            VideoQuality.Small => 0.06, VideoQuality.High => 0.25, _ => 0.13,
        };
        if (codec == VideoCodec.Hevc) bitsPerPixel *= 0.65;
        return (uint)Math.Clamp(w * (double)h * Fps * bitsPerPixel, 1_000_000, 120_000_000);
    }

    public TimelapseSettings Clone() => FromJson(ToJson());

    /// <summary>Takes over all values, and notifies only about the ones that differ.</summary>
    public void CopyFrom(TimelapseSettings other)
    {
        foreach (var p in typeof(TimelapseSettings).GetProperties())
        {
            if (!p.CanWrite) continue;
            var value = p.GetValue(other);
            if (p.Name == nameof(Stamp) && JsonSerializer.Serialize(Stamp, CoreJson.Options) == JsonSerializer.Serialize(other.Stamp, CoreJson.Options)) continue;
            p.SetValue(this, value);
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, CoreJson.Options);

    /// <summary>Reads settings; missing, damaged or out-of-range values fall back to something valid.</summary>
    public static TimelapseSettings FromJson(string json)
    {
        try
        {
            var s = JsonSerializer.Deserialize<TimelapseSettings>(json, CoreJson.Options) ?? new();
            s.Repair();
            return s;
        }
        catch (JsonException) { return new(); }
    }

    public void Repair()
    {
        CoreJson.RepairEnums(this, new TimelapseSettings());
        SimilarityThreshold = Math.Clamp(SimilarityThreshold, 0, 100);
        SecondsPerImage = Math.Clamp(SecondsPerImage, MinSecondsPerImage, MaxSecondsPerImage);
        TransitionSeconds = Math.Clamp(TransitionSeconds, 0, 10);
        EndHoldSeconds = Math.Clamp(EndHoldSeconds, 0, 30);
        LongestGap = Math.Clamp(LongestGap, 1.5, 50);
        AlignZoom = Math.Clamp(AlignZoom, 100, 200);
        ProgressThickness = Math.Clamp(ProgressThickness, 0.2, 5);
        ProgressWidth = Math.Clamp(ProgressWidth, 20, 100);
        ProgressMargin = Math.Clamp(ProgressMargin, 0, 20);
        Stamp ??= new();
        Stamp.Repair();
    }
}

internal static class CoreJson
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new ColorJsonConverter() } };

    /// <summary>Resets enum values that this version does not know, for example from a newer version.</summary>
    public static void RepairEnums<T>(T target, T defaults) where T : class
    {
        foreach (var p in typeof(T).GetProperties())
            if (p.PropertyType.IsEnum && p.CanWrite && !Enum.IsDefined(p.PropertyType, p.GetValue(target)!))
                p.SetValue(target, p.GetValue(defaults));
    }
}
