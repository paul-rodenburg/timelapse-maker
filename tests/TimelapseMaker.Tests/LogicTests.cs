using System.Globalization;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class LogicTests
{
    private static ImageItem At(string name, string date) => TestFolder.Item(name, DateTime.Parse(date, CultureInfo.InvariantCulture));
    private static string Names(IEnumerable<ImageItem> items) => string.Join(" ", items.Select(i => i.Path));

    [Fact]
    public void Orders_by_date_in_both_directions()
    {
        ImageItem[] images = [At("b", "2024-02-01"), At("c", "2024-03-01"), At("a", "2024-01-01")];
        Assert.Equal("a b c", Names(SequenceBuilder.Build(images, new(), false)));
        Assert.Equal("c b a", Names(SequenceBuilder.Build(images, new() { Order = SortOrder.NewestFirst }, false)));
    }

    [Fact]
    public void Burst_images_with_equal_dates_use_natural_name_order()
    {
        ImageItem[] images = [At("img10", "2024-01-01"), At("img9", "2024-01-01")];
        Assert.Equal("img9 img10", Names(SequenceBuilder.Build(images, new(), false)));
    }

    [Fact]
    public void Thinning_keeps_the_same_images_in_either_order()
    {
        ImageItem[] images = [At("a", "2024-01-01 08:00"), At("b", "2024-01-01 18:00"), At("c", "2024-01-02 08:00")];
        var s = new TimelapseSettings { Thinning = Thinning.OnePerDay };
        Assert.Equal("a c", Names(SequenceBuilder.Build(images, s, false)));
        s.Order = SortOrder.NewestFirst;
        Assert.Equal("c a", Names(SequenceBuilder.Build(images, s, false)));
    }

    [Fact]
    public void Filters_on_range_threshold_and_exclusion()
    {
        ImageItem[] images = [At("a", "2024-01-01"), At("b", "2024-01-02 23:59"), At("c", "2024-01-03"), At("d", "2024-01-02")];
        images[0].Similarity = images[1].Similarity = images[2].Similarity = 0.7;
        images[3].Similarity = 0.5;
        var s = new TimelapseSettings { SimilarityThreshold = 60, ToDate = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero) };
        Assert.Equal("a b", Names(SequenceBuilder.Build(images, s, true)));
        Assert.Equal("a d b", Names(SequenceBuilder.Build(images, s, false)));
        images.Single(i => i.Name == "a").Manual = ManualChoice.Exclude;
        Assert.Equal("b", Names(SequenceBuilder.Build(images, s, true)));
    }

    [Theory]
    [InlineData("IMG_20240131_142530.jpg", "2024-01-31 14:25:30")]
    [InlineData("PXL_20240131_142530123.jpg", "2024-01-31 14:25:30")]
    [InlineData("IMG-20240131-WA0007.jpg", "2024-01-31")]
    [InlineData("WhatsApp Image 2024-01-31 at 14.25.30.jpeg", "2024-01-31 14:25:30")]
    [InlineData("Screenshot 2024-01-31 142530.png", "2024-01-31 14:25:30")]
    [InlineData("2024-01-31.png", "2024-01-31")]
    [InlineData("IMG_20240131_0012.jpg", "2024-01-31")]
    [InlineData("20240231.jpg", null)]
    [InlineData("DSC_120240131.jpg", null)]
    [InlineData("holiday.jpg", null)]
    public void Reads_dates_from_file_names(string name, string? expected) =>
        Assert.Equal(expected is null ? null : DateTime.Parse(expected, CultureInfo.InvariantCulture), ImageScanner.DateFromFileName(name));

    [Fact]
    public void Timeline_shows_every_image_for_its_duration()
    {
        var t = new Timeline(3, new() { SecondsPerImage = 0.1, EndHoldSeconds = 0.5 });
        Assert.Equal(0.8, t.Duration, 6);
        var shown = Enumerable.Range(0, t.FrameCount(30)).Select(f => t.At(f / 30.0).Index).ToList();
        Assert.Equal(24, shown.Count);
        Assert.Equal([3, 3, 18], shown.GroupBy(i => i).Select(g => g.Count()));
    }

    [Fact]
    public void Timeline_crossfades_at_the_end_of_each_image_but_not_the_last()
    {
        var t = new Timeline(2, new() { SecondsPerImage = 1, Transition = Transition.Crossfade, TransitionSeconds = 0.5, EndHoldSeconds = 0 });
        Assert.Equal(new(0, 0), t.At(0.5));
        Assert.Equal(0.5f, t.At(0.75).Blend, 3);
        Assert.Equal(new(1, 0), t.At(1));
        Assert.Equal(new(1, 0), t.At(1.9));
        Assert.Equal(new(1, 0), t.At(99));
        Assert.Equal(0, new Timeline(0, new()).Duration);
    }

    [Fact]
    public void Dates_are_localized_and_bad_patterns_are_safe()
    {
        var d = new DateTime(2024, 3, 5, 14, 7, 0);
        Assert.Equal("5 maart 2024", DateFormats.Format(d, DateFormats.Patterns[0], new("nl-NL")));
        Assert.Equal("5 March 2024", DateFormats.Format(d, DateFormats.Patterns[0], new("en-GB")));
        Assert.Contains("05/03/2024", DateFormats.Patterns.Select(p => DateFormats.Format(d, p, new("nl-NL"))));
        foreach (var bad in new[] { "", "Q", "'open", "%" })
            Assert.Equal("5 March 2024", DateFormats.Format(d, bad, new("en-GB")));
    }

    [Fact]
    public void Settings_survive_saving_and_repair_bad_values()
    {
        var s = new TimelapseSettings { SecondsPerImage = 2.5, Order = SortOrder.NewestFirst, FromDate = DateTimeOffset.Now };
        Assert.Equal(2.5, TimelapseSettings.FromJson(s.ToJson()).SecondsPerImage);
        Assert.Equal(s.FromDate, TimelapseSettings.FromJson(s.ToJson()).FromDate);
        Assert.Equal(s.FromDate, s.Clone().FromDate);

        var repaired = TimelapseSettings.FromJson("""{"SecondsPerImage":-1,"Resolution":99,"Stamp":{"DateFormatIndex":500,"CustomDateFormat":null,"X":7,"Size":-3,"Template":""}}""");
        Assert.Equal(TimelapseSettings.MinSecondsPerImage, repaired.SecondsPerImage);
        Assert.Equal(Resolution.P1080, repaired.Resolution);
        Assert.Equal(DateFormats.CustomIndex, repaired.Stamp.DateFormatIndex);
        Assert.NotNull(repaired.Stamp.CustomDateFormat);
        Assert.Equal((1, StampStyle.MinSize, "{date}"), (repaired.Stamp.X, repaired.Stamp.Size, repaired.Stamp.Template));
        Assert.Equal(0.5, TimelapseSettings.FromJson("not json").SecondsPerImage);
    }

    [Fact]
    public void Every_frame_size_is_even()
    {
        foreach (var a in Enum.GetValues<AspectRatio>())
            foreach (var r in Enum.GetValues<Resolution>())
            {
                var (w, h) = new TimelapseSettings { AspectRatio = a, Resolution = r }.FrameSize;
                Assert.True(w % 2 == 0 && h % 2 == 0, $"{a} {r}: {w}x{h}");
            }
    }
}

public class TranslationTests
{
    [Fact]
    public void Both_languages_have_a_label_for_every_choice()
    {
        foreach (var l in new[] { Strings.English, Strings.Dutch })
        {
            void Check<T>(string[] labels) where T : struct, Enum => Assert.Equal(Enum.GetValues<T>().Length, labels.Distinct().Count());
            Check<SortOrder>(l.Orders); Check<DateSource>(l.DateSources); Check<Thinning>(l.Thinnings);
            Check<MatchMode>(l.MatchModes); Check<Transition>(l.Transitions); Check<FitMode>(l.Fits);
            Check<BackgroundColor>(l.Backgrounds); Check<AppTheme>(l.Themes);
            Check<AspectRatio>(l.AspectRatios); Check<VideoQuality>(l.Qualities); Check<VideoCodec>(l.Codecs);
        }
    }

    [Fact]
    public void Translations_use_the_same_placeholders()
    {
        foreach (var p in typeof(Strings).GetProperties().Where(p => p.PropertyType == typeof(string)))
        {
            string[] Holes(Strings l) => [.. System.Text.RegularExpressions.Regex.Matches((string)p.GetValue(l)!, @"\{\d\}").Select(m => m.Value).Order()];
            Assert.Equal(Holes(Strings.English), Holes(Strings.Dutch));
        }
    }
}
