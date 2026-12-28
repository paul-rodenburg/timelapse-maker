using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class ProjectTests
{
    // Two clearly different scenes; the shift gives each photo of a scene a slightly different picture.
    private static Task<string> Scene(TestFolder dir, string name, bool match, int shift, int day) => dir.SaveAsync(name, 160, 120,
        (x, y) => match ? ((x + shift) / 20 % 2 * 200, 40, 40) : (30, (x + y + shift) / 25 % 2 * 220, 60), new DateTime(2024, 1, day));

    private static async Task<(Project Project, TestFolder Photos)> StartAsync()
    {
        var dir = new TestFolder();
        await Scene(dir, "a.png", true, 0, 1);
        await Scene(dir, "b.png", true, 1, 2);
        await Scene(dir, "x.png", false, 0, 3);
        var project = new Project { Name = "Test" };
        await project.AddAsync([new(dir.Path, true, false)]);
        project.References.Add(project.Images.Single(i => i.Name == "a.png"));
        await project.CompareAsync();
        return (project, dir);
    }

    private static string Names(Project p) => string.Join(" ", p.Sequence().Select(i => i.Name[..1]).Order());

    [Fact]
    public async Task NewPhotosAreAnalyzedWithoutTouchingEarlierOnes()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        Assert.Equal("a b", Names(project));
        Assert.Equal(0, project.LockedCount);

        var old = project.Images.ToList();
        var features = old.ConvertAll(i => i.Features);
        await Scene(dir, "c.png", true, 1, 4);
        await Scene(dir, "y.png", false, 2, 5);
        var result = await project.CheckForNewAsync();
        Assert.Equal(2, result.Added.Count);
        Assert.Equal(2, await project.CompareAsync()); // Only the two new photos are computed.
        Assert.Equal("a b c", Names(project));
        Assert.Equal(3, project.LockedCount);
        Assert.True(old.Select((i, n) => ReferenceEquals(i.Features, features[n])).All(x => x));
        Assert.Equal(["c.png", "y.png"], project.Images.Where(project.IsNew).Select(i => i.Name).Order());
    }

    [Fact]
    public async Task LockedPhotosIgnoreNewOptionsUntilReanalyzed()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        project.Lock();
        project.Settings.SimilarityThreshold = 100;
        project.References.Clear();
        project.References.Add(project.Images.Single(i => i.Name == "x.png"));
        Assert.Equal(0, await project.CompareAsync());
        Assert.Equal("a b", Names(project));

        project.Settings.SimilarityThreshold = 90;
        await project.UnlockAsync();
        Assert.Equal(0, await project.CompareAsync()); // Unchanged files keep their fingerprint.
        Assert.Equal("x", Names(project));
    }

    [Fact]
    public async Task ReanalyzingNoticesChangedFiles()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        project.Images.Single(i => i.Name == "x.png").Manual = ManualChoice.Exclude;
        await Task.Delay(20);
        await Scene(dir, "b.png", false, 0, 2);
        await project.UnlockAsync();
        Assert.Equal(1, await project.CompareAsync());
        Assert.Equal("a", Names(project));
    }

    [Fact]
    public async Task ChoicesByHandWin()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        project.Images.Single(i => i.Name == "x.png").Manual = ManualChoice.Include;
        project.Images.Single(i => i.Name == "a.png").Manual = ManualChoice.Exclude;
        Assert.Equal("b x", Names(project));
        project.Lock();
        await project.UnlockAsync();
        await project.CompareAsync();
        Assert.Equal("b x", Names(project));
        Assert.Equal("a.png", Assert.Single(project.Rejected()).Name);
    }

    [Fact]
    public async Task SavesAndLoads()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        using var data = new TestFolder();
        var store = new ProjectStore(data.File("Projects"));
        project.Settings.Stamp = new() { FontFamily = "Consolas", X = 0.25, Color = Windows.UI.Color.FromArgb(200, 1, 2, 3) };
        store.Save(project);

        var summary = Assert.Single(store.List().Projects);
        Assert.Equal(("Test", 2, 3), (summary.Name, summary.Selected, summary.Total));
        var loaded = store.Load(project.Id);
        Assert.Equal("a b", Names(loaded));
        Assert.Equal(3, loaded.LockedCount);
        Assert.Equal(project.Settings.Stamp.Color, loaded.Settings.Stamp.Color);
        Assert.Equal(("Consolas", 0.25), (loaded.Settings.Stamp.FontFamily, loaded.Settings.Stamp.X));

        // Fingerprints were saved too: only the new photo needs computing, and it matches as before.
        await Scene(dir, "c.png", true, 1, 6);
        await loaded.CheckForNewAsync();
        Assert.Equal(1, await loaded.CompareAsync());
        Assert.Equal("a b c", Names(loaded));
        store.Save(loaded, fingerprints: true);

        File.WriteAllText(Path.Combine(store.Root, project.Id.ToString("N"), "summary.json"), "{");
        Assert.Equal(1, store.List().Damaged);
        store.Delete(project.Id);
        Assert.Empty(store.List().Projects);
        Assert.Empty(Directory.GetDirectories(store.Root));
        Assert.True(File.Exists(dir.File("a.png")));
    }

    [Fact]
    public async Task UnavailablePhotosAreNotRejected()
    {
        var (project, dir) = await StartAsync();
        project.Lock();
        dir.Dispose();
        await project.RefreshMissingAsync();
        Assert.All(project.Images, i => Assert.True(i.Missing));
        Assert.Empty(project.Sequence());
        Assert.Equal(2, project.Images.Count(i => i.Accepted));
        Assert.Single((await project.CheckForNewAsync()).UnavailableFolders);
    }

    [Fact]
    public async Task CancellingLeavesProjectUnchanged()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        await Scene(dir, "c.png", true, 1, 4);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => project.CheckForNewAsync(ct: new(true)));
        Assert.Equal((3, 1, 0), (project.Images.Count, project.Batch, project.LockedCount));
    }

    [Fact]
    public async Task DuplicateIsIndependentOfTheOriginal()
    {
        var (project, dir) = await StartAsync();
        using var _ = dir;
        using var data = new TestFolder();
        project.Images.Single(i => i.Name == "b.png").Manual = ManualChoice.Exclude;
        project.Settings.SecondsPerImage = 3;
        var store = new ProjectStore(data.Path);
        store.Save(project);

        var copy = store.Load(store.Duplicate(project.Id, "Test (2)"));
        Assert.NotEqual(project.Id, copy.Id);
        Assert.Equal(("Test (2)", 3.0, "a"), (copy.Name, copy.Settings.SecondsPerImage, Names(copy)));
        Assert.Equal(project.Images.Select(i => i.Path), copy.Images.Select(i => i.Path));
        Assert.All(copy.Images, i => Assert.NotNull(i.Features)); // Nothing has to be analyzed again.

        copy.Settings.SecondsPerImage = 1;
        store.Save(copy);
        Assert.Equal(3, store.Load(project.Id).Settings.SecondsPerImage);
        store.Delete(copy.Id);
        Assert.Equal("Test", Assert.Single(store.List().Projects).Name);
    }

    [Theory]
    [InlineData("Garden", "Garden (2)")]
    [InlineData("Garden (2)", "Garden (3)", "Garden (2)")]
    [InlineData("Garden", "Garden (4)", "garden (2)", "Garden (3)")]
    [InlineData("Garden (2024)", "Garden (2024) (2)")]
    [InlineData("(2)", "(2) (2)")]
    public void DuplicateGetsTheNextFreeNumber(string name, string expected, params string[] others) =>
        Assert.Equal(expected, ProjectStore.DuplicateName(name, [name, .. others]));
}

public class LocationTests
{
    [Fact]
    public async Task SameSpotRaisesScoreAndFarAwayLowersIt()
    {
        using var dir = new TestFolder();
        async Task<ImageItem> At(string name, int shift, GeoPoint? place)
        {
            var path = await dir.SaveAsync(name, 160, 120, (x, y) => ((x + shift) / 20 % 2 * 200, y, 40));
            return new() { Path = path, Location = place, Features = await ImageFeatures.ComputeAsync(path) };
        }
        var here = new GeoPoint(51.7, 5.37, 15);
        var reference = await At("r.png", 0, here);
        double Score(ImageItem i, bool use) => SimilarityScorer.Compare(reference, i, MatchMode.Balanced, use);
        var near = await At("n.png", 9, here with { Altitude = 16 });
        var far = await At("f.png", 9, here with { Latitude = 51.71 });
        var unknown = await At("u.png", 9, null);
        double plain = Score(unknown, true);
        Assert.Equal(plain, Score(near, false), 6);
        Assert.True(Score(near, true) > plain && plain > Score(far, true));
        Assert.InRange(here.DistanceTo(here with { Latitude = 51.7001 }), 11, 11.3);
    }

    [Fact]
    public async Task ReadsLocationFromPhoto()
    {
        using var dir = new TestFolder();
        var path = await dir.SaveAsync("gps.jpg", 64, 48, (x, y) => (x, y, 0), location: (51.5, -5.25, 12));
        var place = (await ImageScanner.ReadAsync(path))!.Location!;
        Assert.Equal((51.5, -5.25, 12.0), (Math.Round(place.Latitude, 5), Math.Round(place.Longitude, 5), Math.Round(place.Altitude!.Value, 3)));
        Assert.Null((await ImageScanner.ReadAsync(await dir.SaveAsync("none.jpg", 64, 48, (x, y) => (x, y, 0))))!.Location);
    }
}
