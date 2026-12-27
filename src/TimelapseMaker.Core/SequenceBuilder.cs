using System.Globalization;

namespace TimelapseMaker.Core;

/// <summary>Turns everything found in the folder into the ordered list of images to show.</summary>
public static class SequenceBuilder
{
    public static List<ImageItem> Build(
        IEnumerable<ImageItem> images, TimelapseSettings s, bool filterBySimilarity, IReadOnlySet<string>? excluded = null)
    {
        var dated = images
            .Where(i => excluded is null || !excluded.Contains(i.Path))
            .Select(i => (Item: i, i.GetDate(s.DateSource).Date));

        if (s.FromDate is { } from) dated = dated.Where(x => x.Date.Date >= from.Date);
        if (s.ToDate is { } to) dated = dated.Where(x => x.Date.Date <= to.Date);
        if (filterBySimilarity)
            dated = dated.Where(x => x.Item.Similarity * 100 >= s.SimilarityThreshold);

        var sorted = dated
            .OrderBy(x => x.Date)
            .ThenBy(x => x.Item.Path, NaturalComparer)
            .ToList();

        // Thin out oldest-first, so reversing the order never changes which images are used.
        if (s.Thinning != Thinning.All)
            sorted = sorted.DistinctBy(x => Period(x.Date, s.Thinning)).ToList();
        if (s.Order == SortOrder.NewestFirst) sorted.Reverse();
        return sorted.ConvertAll(x => x.Item);
    }

    private static readonly StringComparer NaturalComparer =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

    private static DateTime Period(DateTime d, Thinning t) => t switch
    {
        Thinning.OnePerHour => d.Date.AddHours(d.Hour),
        Thinning.OnePerWeek => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)), // weeks start on Monday
        Thinning.OnePerMonth => new DateTime(d.Year, d.Month, 1),
        _ => d.Date,
    };
}
