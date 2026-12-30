using Windows.UI;

namespace TimelapseMaker.Core;

/// <summary>Read-only values, including options that are currently switched off.</summary>
public static class SettingsPreview
{
    public static IEnumerable<(string Title, (string Label, string Value)[] Rows)> Sections(TimelapseSettings s, Strings L)
    {
        string Flag(bool value) => L.WatchOptions[value ? 1 : 2];
        string Number(double value) => value.ToString("0.####", L.Culture);
        static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        static string Label(string template) => template.Split(':')[0];

        yield return (L.SectionImages, [
            (L.Order, L.Orders[(int)s.Order]),
            (L.DateSource, L.DateSources[(int)s.DateSource]),
            (L.Thinning, L.Thinnings[(int)s.Thinning]),
            (L.FromDate, s.FromDate?.ToString("d MMM yyyy", L.Culture) ?? L.PickDate),
            (L.ToDate, s.ToDate?.ToString("d MMM yyyy", L.Culture) ?? L.PickDate)
        ]);
        yield return (L.SectionSimilar, [
            (Label(L.Threshold), Number(s.SimilarityThreshold) + "%"),
            (L.MatchMode, L.MatchModes[(int)s.MatchMode]),
            (L.UseLocation, Flag(s.UseLocation))
        ]);
        yield return (L.MergeAlignment, [
            (L.MergeAlignment, Flag(s.AutoAlign)),
            (Label(L.AlignZoom), Number(s.AlignZoom) + "%"),
            (L.AlignEdges, L.AlignEdgeChoices[(int)s.AlignEdges])
        ]);
        yield return (L.MergePlayback, [
            (L.SecondsPerImage, Number(s.SecondsPerImage)),
            (L.Transition, L.Transitions[(int)s.Transition]),
            (L.TransitionSeconds, Number(s.TransitionSeconds)),
            (L.EndHold, Number(s.EndHoldSeconds)),
            (L.Loop, Flag(s.Loop)),
            (L.DateTiming, Flag(s.DateTiming)),
            (L.LongestGap, Number(s.LongestGap)),
            (L.Fit, L.Fits[(int)s.FitMode]),
            (L.Background, L.Backgrounds[(int)s.Background])
        ]);
        yield return (L.SectionDate, [
            (L.ShowDate, Flag(s.ShowDate)),
            (L.Text, s.Stamp.Template),
            (L.DateFormat, s.Stamp.DateFormatIndex < DateFormats.Patterns.Length ? DateFormats.Patterns[s.Stamp.DateFormatIndex] : L.CustomFormat),
            (L.CustomFormat, s.Stamp.CustomDateFormat),
            (L.Uppercase, Flag(s.Stamp.Uppercase)),
            ("X", Number(s.Stamp.X * 100) + "%"),
            ("Y", Number(s.Stamp.Y * 100) + "%"),
            (Label(L.Rotation), Number(s.Stamp.Rotation) + "°"),
            (L.Font, s.Stamp.FontFamily),
            (Label(L.Size), Number(s.Stamp.Size) + "%"),
            (L.Bold, Flag(s.Stamp.Bold)),
            (L.Italic, Flag(s.Stamp.Italic)),
            (Label(L.LetterSpacing), Number(s.Stamp.LetterSpacing) + "%"),
            (L.TextColor, Hex(s.Stamp.Color)),
            (L.Box, Flag(s.Stamp.Box)),
            (L.BoxColor, Hex(s.Stamp.BoxColor)),
            (Label(L.BoxPadding), Number(s.Stamp.BoxPadding) + "%"),
            (Label(L.BoxRadius), Number(s.Stamp.BoxRadius) + "%"),
            (L.Outline, Flag(s.Stamp.Outline)),
            (L.OutlineColor, Hex(s.Stamp.OutlineColor)),
            (Label(L.OutlineWidth), Number(s.Stamp.OutlineWidth) + "%"),
            (L.Shadow, Flag(s.Stamp.Shadow)),
            (Label(L.ShadowStrength), Number(s.Stamp.ShadowStrength) + "%")
        ]);
        yield return (L.SectionProgress, [
            (L.ShowProgress, Flag(s.ShowProgress)),
            (L.ProgressLook, L.ProgressLooks[(int)s.ProgressLook]),
            (L.ProgressPlace, L.ProgressPlaces[(int)s.ProgressPlace]),
            (L.ProgressFollows, L.ProgressFollowChoices[(int)s.ProgressFollows]),
            (L.ProgressDates, Flag(s.ProgressDates)),
            (Label(L.ProgressThickness), Number(s.ProgressThickness) + "%"),
            (Label(L.ProgressWidth), Number(s.ProgressWidth) + "%"),
            (Label(L.ProgressMargin), Number(s.ProgressMargin) + "%"),
            (L.ProgressColor, Hex(s.ProgressColor)),
            (L.ProgressTrackColor, Hex(s.ProgressTrackColor))
        ]);
        yield return (L.SectionVideo, [
            (L.AspectRatio, L.AspectRatios[(int)s.AspectRatio]),
            (L.Resolution, s.Resolution.ToString()[1..] + "p"),
            (L.FrameRate, L.Format(L.FramesPerSecond, s.Fps)),
            (L.Quality, L.Qualities[(int)s.Quality]),
            ("Codec", L.Codecs[(int)s.Codec])
        ]);
    }
}
