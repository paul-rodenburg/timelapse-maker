using System.Text.Json.Serialization;

namespace TimelapseMaker.Core;

// The numeric values are persisted and double as ComboBox indices: append only.
public enum SortOrder { OldestFirst, NewestFirst }
public enum DateSource { Auto, DateTaken, FileCreated, FileModified }
public enum DateOrigin { DateTaken, FileName, FileCreated, FileModified }
public enum Thinning { All, OnePerHour, OnePerDay, OnePerWeek, OnePerMonth }
public enum MatchMode { Balanced, Composition, Colors }
public enum FitMode { Fit, Fill, BlurredBackground }
public enum BackgroundColor { Black, White, Gray }
public enum Transition { None, Crossfade }
public enum AspectRatio { Landscape16x9, Portrait9x16, Landscape4x3, Portrait3x4, Square, Ultrawide21x9 }
public enum Resolution { P720, P1080, P1440, P2160 }
public enum FrameRate { Fps24, Fps25, Fps30, Fps60 }
public enum VideoQuality { Small, Normal, High }
public enum VideoCodec { H264, Hevc }
public enum AlignEdges { Blur, Background }
public enum ProgressLook { Bar, Marker, Timeline }
public enum ProgressPlace { Bottom, Top }
public enum ProgressFollows { Time, Dates }
public enum AppLanguage { System, English, Dutch }
public enum AppTheme { System, Light, Dark }

/// <summary>A choice the user made for one photo, which always wins over the similarity score.</summary>
public enum ManualChoice { None, Include, Exclude }

/// <summary>Where a photo was taken. Altitude is in meters and may be missing.</summary>
public sealed record GeoPoint(double Latitude, double Longitude, double? Altitude)
{
    /// <summary>Distance in meters, accurate for the short distances that matter here.</summary>
    public double DistanceTo(GeoPoint other)
    {
        const double metersPerDegree = 111_320;
        double y = (Latitude - other.Latitude) * metersPerDegree;
        double x = (Longitude - other.Longitude) * metersPerDegree * Math.Cos(Latitude * Math.PI / 180);
        // Height is measured less reliably than position, so it counts for half.
        double z = Altitude is { } a && other.Altitude is { } b ? (a - b) * 0.5 : 0;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>Returns null for impossible values, and for the zeros that cameras without a fix may write.</summary>
    public static GeoPoint? Create(double latitude, double longitude, double? altitude) =>
        double.IsNaN(latitude) || double.IsNaN(longitude) || (latitude == 0 && longitude == 0)
        || Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180
            ? null : new(latitude, longitude, altitude is { } m && double.IsFinite(m) ? m : null);
}

/// <summary>A photo in a project, with its dates, location and the outcome of the similarity check.</summary>
public sealed class ImageItem
{
    /// <summary>Changes only when a moved photo is found again.</summary>
    public required string Path { get; set; }
    public DateTime? DateTaken { get; init; }
    public DateTime? FileNameDate { get; init; }
    public DateTime FileCreated { get; init; }
    public DateTime FileModified { get; init; }
    public long FileSize { get; init; }
    public GeoPoint? Location { get; init; }

    /// <summary>Best similarity with any reference image (0..1), or null when not compared.</summary>
    public double? Similarity { get; set; }

    /// <summary>When true, <see cref="Accepted"/> is final until the user asks for a new analysis.</summary>
    public bool Locked { get; set; }
    public bool Accepted { get; set; }
    public ManualChoice Manual { get; set; }

    /// <summary>Number of the import that brought this photo in; the highest one marks the new photos.</summary>
    public int Batch { get; set; }

    /// <summary>Whether auto-align has looked at this photo; <see cref="Pose"/> stays empty when it found no match.</summary>
    public bool AlignChecked { get; set; }
    public AlignPose? Pose { get; set; }

    /// <summary>Visual fingerprint; computed only when reference images are used, and stored separately.</summary>
    [JsonIgnore] public ImageFeatures? Features { get; set; }

    /// <summary>The file cannot be found right now, for example because a drive is not connected.</summary>
    [JsonIgnore] public bool Missing { get; set; }

    [JsonIgnore] public string Name => System.IO.Path.GetFileName(Path);

    internal ImageItem ForMerge()
    {
        var copy = (ImageItem)MemberwiseClone();
        (copy.AlignChecked, copy.Pose) = (false, null);
        return copy;
    }

    public (DateTime Date, DateOrigin Origin) GetDate(DateSource source)
    {
        // Copying a file resets its creation time but keeps the modified time, so the older one is
        // the better guess when the image itself carries no date.
        var oldest = FileCreated <= FileModified
            ? (FileCreated, DateOrigin.FileCreated)
            : (FileModified, DateOrigin.FileModified);
        return source switch
        {
            DateSource.FileCreated => (FileCreated, DateOrigin.FileCreated),
            DateSource.FileModified => (FileModified, DateOrigin.FileModified),
            DateSource.DateTaken => DateTaken is { } t ? (t, DateOrigin.DateTaken) : oldest,
            _ => DateTaken is { } t ? (t, DateOrigin.DateTaken)
                : FileNameDate is { } n ? (n, DateOrigin.FileName)
                : oldest,
        };
    }
}
