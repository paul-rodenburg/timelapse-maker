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
public enum StampPosition { TopLeft, TopCenter, TopRight, BottomLeft, BottomCenter, BottomRight }
public enum StampColor { White, Black, Yellow, Orange }
public enum AppLanguage { System, English, Dutch }

/// <summary>An image found in the source folder, with every date we could find for it.</summary>
public sealed class ImageItem
{
    public required string Path { get; init; }
    public DateTime? DateTaken { get; init; }
    public DateTime? FileNameDate { get; init; }
    public DateTime FileCreated { get; init; }
    public DateTime FileModified { get; init; }

    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Visual fingerprint; computed only when reference images are used.</summary>
    public ImageFeatures? Features { get; set; }

    /// <summary>Best similarity with any reference image (0..1), or null when not compared.</summary>
    public double? Similarity { get; set; }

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
