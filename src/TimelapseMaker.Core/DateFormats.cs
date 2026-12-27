using System.Globalization;

namespace TimelapseMaker.Core;

public static class DateFormats
{
    // Quoted separators: an unquoted '/' or ':' is replaced by the separator of the culture.
    public static readonly string[] Patterns =
    [
        "d MMMM yyyy",
        "dddd d MMMM yyyy",
        "d MMM yyyy HH':'mm",
        "dd-MM-yyyy",
        "dd-MM-yyyy HH':'mm",
        "dd'/'MM'/'yyyy",
        "MM'/'dd'/'yyyy",
        "MM'/'dd'/'yyyy h':'mm tt",
        "yyyy-MM-dd",
        "yyyy-MM-dd HH':'mm':'ss",
        "MMMM yyyy",
        "yyyy",
        "HH':'mm",
    ];

    /// <summary>Index that means "use the custom pattern".</summary>
    public static int CustomIndex => Patterns.Length;

    public static string Format(DateTime date, TimelapseSettings s, CultureInfo culture) =>
        Format(date, s.DateFormatIndex < Patterns.Length ? Patterns[s.DateFormatIndex] : s.CustomDateFormat, culture);

    public static string Format(DateTime date, string pattern, CultureInfo culture) =>
        IsValid(pattern) ? date.ToString(pattern, culture) : date.ToString(Patterns[0], culture);

    public static bool IsValid(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return false;
        try { _ = DateTime.UnixEpoch.ToString(pattern, CultureInfo.InvariantCulture); return true; }
        catch (FormatException) { return false; }
    }
}
