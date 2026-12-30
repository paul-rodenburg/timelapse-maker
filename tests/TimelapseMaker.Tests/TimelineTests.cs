using System.Text.Json.Nodes;
using System.Xml.Linq;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class TimelineTests
{
    private static readonly Strings L = SingleTimeline.L;

    /// <summary>Three scenes that have nothing in common; the shift makes every photo of a scene a little different.</summary>
    private static Task<string> Scene(TestFolder dir, string name, int scene, int shift, int day) => dir.SaveAsync(name, 160, 120, (x, y) => scene switch
    {
        0 => x + shift < 50 ? (220, 30, 30) : y < 40 ? (240, 200, 60) : (90, 20, 20),
        1 => (x - 110 + shift) * (x - 110 + shift) + (y - 60) * (y - 60) < 1600 ? (20, 220, 60) : (10, 40, 200),
        _ => x + y + shift < 90 ? (250, 250, 250) : x - y + shift > 60 ? (0, 0, 0) : (120, 120, 160),
    }, new DateTime(2024, 1, day));

    private static async Task<TestFolder> ScenesAsync()
    {
        var dir = new TestFolder();
        for (int i = 0; i < 5; i++) await Scene(dir, $"a{i}.png", 0, i, i + 1);
        for (int i = 0; i < 4; i++) await Scene(dir, $"b{i}.png", 1, i, i + 10);
        await Scene(dir, "c0.png", 2, 0, 20);
        return dir;
    }

    /// <summary>A project with one timeline of five photos, one of four, and one photo that is in neither.</summary>
    private static async Task<(Project Project, TestFolder Photos)> FindAsync()
    {
        var dir = await ScenesAsync();
        var project = new Project { Name = "Test" };
        var result = await project.FindAsync([new(dir.Path, true, false)], 3, new TimelapseSettings(), L);
        Assert.Equal(2, result.Timelines.Count);
        return (project, dir);
    }

    private static string Names(ProjectTimeline t) => string.Join(" ", t.Sequence().Select(i => Path.GetFileNameWithoutExtension(i.Name)));
    private static string Names(IEnumerable<ImageItem> images) => string.Join(" ", images.Select(i => Path.GetFileNameWithoutExtension(i.Name)).Order());

    [Theory]
    [InlineData(AppLanguage.English, "0.05")]
    [InlineData(AppLanguage.Dutch, "0,05")]
    public void MergePreviewShowsSettingsIncludingDisabledOptions(AppLanguage language, string seconds)
    {
        var l = Strings.For(language);
        var settings = new TimelapseSettings
        {
            Order = SortOrder.NewestFirst, SecondsPerImage = 0.05, AlignZoom = 125,
            Stamp = new StampStyle { Template = "Garden {day}" },
        };
        var rows = SettingsPreview.Sections(settings, l).SelectMany(section => section.Rows).ToList();
        int expected = typeof(TimelapseSettings).GetProperties().Count(p => p.CanWrite)
            + typeof(StampStyle).GetProperties().Count(p => p.CanWrite) - 1;
        Assert.Equal(expected, rows.Count);
        Assert.Contains((l.Order, l.Orders[1]), rows);
        Assert.Contains((l.SecondsPerImage, seconds), rows);
        Assert.Contains(rows, row => row.Value == "125%");
        Assert.Contains((l.Text, "Garden {day}"), rows);
        Assert.All(rows, row => Assert.True(row.Label.Length > 0 && row.Value.Length > 0 && !row.Label.Contains("{0}")));
    }

    [Fact]
    public void MergeRequiresTwoDistinctMembersAndResetsRemovedSettingsSources()
    {
        var p = new Project();
        var first = p.Current;
        var second = new ProjectTimeline();
        p.Timelines.Add(second);
        var plan = new TimelineMerge(p, L, first, [first]);
        plan.Select(first, false);
        Assert.False(plan.Apply(p));
        plan.Select(second, true);
        plan.CopySettingsFrom(second);
        plan.Select(second, false);
        Assert.Same(first, plan.SettingsSource);
        plan.Select(new ProjectTimeline(), true);
        Assert.False(plan.Apply(p));
        Assert.False(new TimelineMerge(p, L, first, [second]) { Name = " " }.Apply(p));
        Assert.Equal([first, second], p.Timelines);
    }

    [Fact]
    public void MergeCombinesThreeTimelinesAndCanBeUndoneInOneStep()
    {
        static ImageItem Photo(string path, int day = 1) => TestFolder.Item(path, new(2024, 1, day));
        var p = new Project();
        var a = p.Current;
        var other = new ProjectTimeline { Name = "Other" };
        var b = new ProjectTimeline { Name = "Spring" };
        var c = new ProjectTimeline { Name = "Summer" };
        p.Timelines.AddRange([other, b, c]);
        a.Images = [Photo(@"C:\a.jpg"), Photo(@"C:\Same.jpg"), Photo(@"C:\b.dng")];
        a.Images[1].Manual = ManualChoice.Include;
        a.Images[0].AlignChecked = true;
        a.Images[0].Pose = new(1, 0, 1, 1);
        b.Images = [Photo(@"C:\b.jpg"), Photo(@"C:\same.jpg")];
        b.Images[1].Manual = ManualChoice.Exclude;
        c.Images = [Photo(@"C:\c.jpg", 2)];
        a.Sources = [new(@"C:\photos", true, true)];
        b.Sources = [new(@"C:\Photos", true, false)];
        a.Settings.Order = SortOrder.NewestFirst;
        a.Settings.SecondsPerImage = 2;
        a.Settings.Stamp.Template = "Garden";
        b.Settings.ShowProgress = true;
        c.Settings.AutoAlign = true;
        c.Settings.AlignZoom = 124;
        c.Settings.FitMode = FitMode.Fill;
        c.Settings.Codec = VideoCodec.Hevc;
        c.Settings.MatchMode = MatchMode.Colors;

        var history = new History<ProjectState>(ProjectState.Capture(p));
        var plan = new TimelineMerge(p, L, b, [a, c]) { Name = "  Seasons " };
        plan.CopySettingsFrom(a);
        plan.CopySettingsFrom(other); // Not selected.
        Assert.True(plan.Apply(p));
        history.Record(ProjectState.Capture(p));
        var merged = p.Current;
        Assert.Equal([other, merged], p.Timelines);
        Assert.Equal("Seasons", merged.Name);
        Assert.Equal(a.Sources, merged.Sources);
        Assert.Equal(4, merged.Images.Count);
        Assert.Equal("c b a", Names(merged));
        Assert.All(merged.Images, i => Assert.True(!i.AlignChecked && i.Pose is null && !merged.IsNew(i)));
        Assert.Equal(a.Settings.ToJson(), merged.Settings.ToJson());
        Assert.NotSame(a.Settings.Stamp, merged.Settings.Stamp);
        Assert.False(plan.Apply(p)); // The original timelines are gone.
        history.Undo(ProjectState.Capture(p))!.Restore(p);
        Assert.Equal([a, other, b, c], p.Timelines);
        Assert.NotNull(a.Images[0].Pose);
        Assert.Equal(ManualChoice.Include, a.Images[1].Manual);
        history.Redo(ProjectState.Capture(p))!.Restore(p);
        Assert.Equal([other, merged], p.Timelines);
        Assert.Same(merged, p.Current);
    }

    [Fact]
    public async Task MergedAutomaticTimelinesStillRecognizeBothScenesAfterReopening()
    {
        var (p, photos) = await FindAsync();
        using var _ = photos;
        using var data = new TestFolder();
        var inputs = p.Timelines.ToList();
        var manual = new ProjectTimeline { Name = "Manual", Images = [TestFolder.Item(@"C:\unfiltered.jpg", new(2024, 1, 1))] };
        p.AddTimeline(manual, L);
        var before = ProjectState.Capture(p);
        p.WatchFolders = false;
        var changed = ProjectState.Capture(p);
        before.Restore(p);
        Assert.Null(p.WatchFolders);
        changed.Restore(p);
        Assert.True(new TimelineMerge(p, L, manual, inputs).Apply(p));
        Assert.Equal(inputs.Sum(t => t.References.Count), p.Current.References.Count);
        Assert.True(p.Current.Found);
        Assert.Equal(10, p.Sequence().Count);
        Assert.Single(p.Automatic!.Images);
        var store = new ProjectStore(data.Path);
        store.Save(p);
        var loaded = store.Load(p.Id);
        Assert.False(loaded.WatchFolders);
        Assert.Single(loaded.Timelines);
        Assert.Equal(10, loaded.Sequence().Count);
        await Scene(photos, "a9.png", 0, 2, 25);
        await Scene(photos, "b9.png", 1, 2, 26);
        Assert.Equal(2, (await loaded.CheckForNewAsync()).Added.Count);
        Assert.Equal(12, loaded.Sequence().Count);
        Assert.Single(loaded.Timelines);
    }

    [Fact]
    public async Task FindsATimelineForEachScene()
    {
        var (project, dir) = await FindAsync();
        using var _ = dir;
        Assert.Equal(["Timeline 1", "Timeline 2"], project.Timelines.Select(t => project.Title(t, L)));
        Assert.Equal(["a0 a1 a2 a3 a4", "b0 b1 b2 b3"], project.Timelines.Select(Names));
        Assert.Equal("c0", Names(project.Automatic!.Images));
        Assert.Same(project.Timelines[0], project.Current);
        Assert.Empty((await project.CheckForNewAsync()).Added);
    }

    [Fact]
    public async Task NoTimelineWhenTooFewPhotosLookAlike()
    {
        using var dir = await ScenesAsync();
        var project = new Project();
        Assert.Empty((await project.FindAsync([new(dir.Path, true, false)], 6, new TimelapseSettings(), L)).Timelines);
        project.StopSearching();
        Assert.Null(project.Automatic);
        Assert.Equal(10, Assert.Single(project.Timelines).Images.Count);
        Assert.False(project.Current.Found);
    }

    [Fact]
    public async Task NewPhotosJoinTheirTimelineOrMakeOne()
    {
        var (project, dir) = await FindAsync();
        using var _ = dir;
        await Scene(dir, "b9.png", 1, 2, 25);
        await Scene(dir, "c1.png", 2, 1, 21);
        await Scene(dir, "c2.png", 2, 2, 22);
        var result = await project.CheckForNewAsync();
        Assert.Equal(3, result.Added.Count);
        Assert.Equal(["a0 a1 a2 a3 a4", "b0 b1 b2 b3 b9", "c0 c1 c2"], project.Timelines.Select(Names));
        Assert.Empty(project.Automatic!.Images);
    }

    [Fact]
    public async Task DeletedTimelineIsNotMadeAgain()
    {
        var (project, dir) = await FindAsync();
        using var _ = dir;
        project.RemoveTimeline(project.Timelines[0]);
        Assert.Equal("b0 b1 b2 b3", Names(project.Current));
        await Scene(dir, "a9.png", 0, 2, 26);
        Assert.Empty((await project.CheckForNewAsync()).Timelines);
        Assert.Single(project.Timelines);
        project.RemoveTimeline(project.Current); // The last one stays.
        Assert.Single(project.Timelines);
    }

    [Fact]
    public async Task SavesAllTimelines()
    {
        var (project, dir) = await FindAsync();
        using var _ = dir;
        using var data = new TestFolder();
        var store = new ProjectStore(data.Path);
        project.Timelines[1].Name = "Harbour";
        project.Timelines[1].Settings.SecondsPerImage = 2;
        project.Current = project.Timelines[1];
        store.Save(project);

        var summary = Assert.Single(store.List().Projects);
        Assert.Equal((2, 9, 10), (summary.Timelines, summary.Selected, summary.Total));
        foreach (var id in new[] { project.Id, store.Duplicate(project.Id, "Copy") })
        {
            var loaded = store.Load(id);
            Assert.Equal(["a0 a1 a2 a3 a4", "b0 b1 b2 b3"], loaded.Timelines.Select(Names));
            Assert.Equal(("Harbour", 2.0, true), (loaded.Current.Name, loaded.Current.Settings.SecondsPerImage, loaded.Current.Found));
            Assert.Equal((3, "c0"), (loaded.Automatic!.Minimum, Names(loaded.Automatic.Images)));
            Assert.All(loaded.Items, i => Assert.NotNull(i.Features));
        }
    }

    [Fact]
    public void OneTimelineIsStoredAsBefore()
    {
        using var data = new TestFolder();
        var store = new ProjectStore(data.Path);
        var project = new Project { Name = "Old", Images = { TestFolder.Item(@"C:\a.jpg", new(2024, 1, 1)) } };
        store.Save(project);
        var file = Path.Combine(data.Path, project.Id.ToString("N"), "project.json");
        var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.Equal(["Batch", "Created", "Id", "Images", "Modified", "Name", "References", "Settings", "Sources"], json.Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.Equal(@"C:\a.jpg", Assert.Single(store.Load(project.Id).Timelines).Images.Single().Path);

        // A list of projects from an older version does not say how many timelines there are.
        var summary = Path.Combine(data.Path, project.Id.ToString("N"), "summary.json");
        var old = JsonNode.Parse(File.ReadAllText(summary))!.AsObject();
        old.Remove("Timelines");
        File.WriteAllText(summary, old.ToJsonString());
        Assert.Equal(1, Assert.Single(store.List().Projects).Timelines);

        json["OtherTimelines"] = JsonNode.Parse("[null]");
        File.WriteAllText(file, json.ToJsonString());
        Assert.Throws<System.Text.Json.JsonException>(() => store.Load(project.Id));
    }

    [Fact]
    public async Task UndoCoversAllTimelines()
    {
        var (project, dir) = await FindAsync();
        using var _ = dir;
        ProjectTimeline first = project.Timelines[0], second = project.Timelines[1];
        var history = new History<ProjectState>(ProjectState.Capture(project));
        void Step() => history.Record(ProjectState.Capture(project));
        second.Settings.SecondsPerImage = 3; Step();
        project.Current = second;
        Step(); // Showing another timeline is no step.
        project.RemoveTimeline(second); Step();
        Assert.Single(project.Timelines);

        history.Undo(ProjectState.Capture(project))!.Restore(project);
        Assert.Equal<ProjectTimeline>([first, second], project.Timelines);
        Assert.Same(second, project.Current); // It came back, so it shows.
        Assert.Equal("b0 b1 b2 b3", Names(second));
        Assert.Equal("c0", Names(project.Automatic!.Images));
        project.Current = first;
        history.Undo(ProjectState.Capture(project))!.Restore(project);
        Assert.Same(second, project.Current); // Its settings changed.
        Assert.Equal(0.5, second.Settings.SecondsPerImage);
        Assert.False(history.CanUndo);
        while (history.CanRedo) history.Redo(ProjectState.Capture(project))!.Restore(project);
        Assert.Same(first, Assert.Single(project.Timelines));
    }

    [Fact]
    public async Task BackupRestoresAllTimelines()
    {
        var (project, dir) = await FindAsync();
        using var _ = dir;
        using var other = new TestFolder();
        await Scene(other, "x.png", 2, 3, 28);
        var added = new ProjectTimeline { Name = "By hand: 1" };
        await added.AddAsync([new(other.Path, true, false)]);
        project.AddTimeline(added, L);

        var target = Directory.CreateDirectory(other.File("restored")).FullName;
        await ProjectBackup.SaveAsync(project, other.File("x.timelapse"));
        var restored = await ProjectBackup.RestoreAsync(other.File("x.timelapse"), target, strings: L);
        Assert.Equal(["a0 a1 a2 a3 a4", "b0 b1 b2 b3", "x"], restored.Timelines.Select(Names));
        Assert.Equal("By hand: 1", restored.Current.Name);
        Assert.Equal(Path.Combine(target, "Test", "By hand_ 1", "x.png"), restored.Current.Images.Single().Path);
        Assert.Equal(Path.Combine(target, "Test"), Assert.Single(restored.Automatic!.Sources).Path);
        Assert.Empty((await restored.CheckForNewAsync()).Added);

        await ProjectBackup.SaveAsync(project, other.File("small.timelapse"), onlySelected: true);
        var small = await ProjectBackup.RestoreAsync(other.File("small.timelapse"), target, strings: L);
        Assert.Empty(small.Automatic!.Images);
        Assert.Equal(3, small.Timelines.Count);
    }

    [Fact]
    public void EditorProjectsFollowTheTiming()
    {
        var s = new TimelapseSettings { SecondsPerImage = 1, EndHoldSeconds = 1, Transition = Transition.Crossfade, TransitionSeconds = 0.2 };
        var timeline = new Timeline(4, s);
        EditorProject.Photo?[] photos = [new(@"C:\a & b\één#1.jpg", 4000, 3000), null, new(@"C:\c.jpg", 3000, 4000), new(@"\\server\share\d.jpg", 1920, 1080)];
        Assert.Equal<EditorProject.Clip>([new(0, 0, 57, 6), new(2, 57, 87, 6), new(3, 87, 150, 0)], EditorProject.Clips(photos, timeline, s));

        static IEnumerable<string> Texts(XContainer x, string name) => x.Descendants(name).Select(e => e.Value);
        var premiere = EditorProject.Document(ExportFormat.Premiere, "A < B", photos, timeline, s);
        Assert.Equal("A < B", premiere.Root!.Element("sequence")!.Element("name")!.Value);
        var items = premiere.Descendants("clipitem").ToList();
        Assert.Equal(["0", "-1", "-1"], items.Select(i => i.Element("start")!.Value));
        Assert.Equal(["-1", "-1", "150"], items.Select(i => i.Element("end")!.Value));
        Assert.Equal(["60", "36", "66"], items.Select(i => i.Element("out")!.Value));
        Assert.Equal(["36.0000", "27.0000", "100.0000"], Texts(premiere, "value"));
        Assert.Equal(["file://localhost/C%3a/a%20&%20b/%C3%A9%C3%A9n%231.jpg", "file://localhost/C%3a/c.jpg", "file://server/share/d.jpg"], Texts(premiere, "pathurl"));

        var final = EditorProject.Document(ExportFormat.FinalCut, "A", photos, timeline, s);
        Assert.Equal(["0/30s", "57/30s", "87/30s"], final.Descendants("video").Select(v => v.Attribute("offset")!.Value));
        Assert.Equal(["57/30s", "30/30s", "63/30s"], final.Descendants("video").Select(v => v.Attribute("duration")!.Value));
        Assert.Equal(["54/30s", "84/30s"], final.Descendants("transition").Select(t => t.Attribute("offset")!.Value));
    }

    [Fact]
    public async Task EditorProjectLeavesOutUnreadablePhotos()
    {
        using var dir = new TestFolder();
        var path = await dir.SaveAsync("turned.jpg", 64, 48, (_, _) => (200, 0, 0), new(2024, 1, 1), orientation: 6);
        ImageItem[] images = [TestFolder.Item(path, new(2024, 1, 1)), TestFolder.Item(dir.File("gone.jpg"), new(2024, 1, 2))];
        Assert.Equal(1, await EditorProject.ExportAsync(images, new(), ExportFormat.Premiere, dir.File("x.xml")));
        var file = Assert.Single(XDocument.Load(dir.File("x.xml")).Descendants("file"));
        Assert.Equal(("48", "64"), (file.Descendants("width").Single().Value, file.Descendants("height").Single().Value));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.partial"));
    }
}
