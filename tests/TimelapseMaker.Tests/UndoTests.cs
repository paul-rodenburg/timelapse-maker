using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class UndoTests
{
    [Fact]
    public void StepsGoBackAndForward()
    {
        var h = new History<string>("a");
        h.Record("b");
        h.Record("b"); // No change, no step.
        h.Record("c");
        Assert.Equal("b", h.Undo("c"));
        Assert.Equal("a", h.Undo("b"));
        Assert.Null(h.Undo("a"));
        Assert.Equal("b", h.Redo("a"));
        h.Record("d"); // Another way forward, so "c" is gone.
        Assert.False(h.CanRedo);
        Assert.Equal("b", h.Undo("d"));
    }

    [Fact]
    public void QuickChangesOfOneKindAreOneStep()
    {
        var h = new History<string>("0");
        h.Record("1", "size", 0);
        h.Record("2", "size", 900);
        h.Record("3", "size", 1800);
        h.Record("4", "color", 1900);
        h.Record("5", "color", 5000);
        Assert.Equal("4", h.Undo("5"));
        Assert.Equal("3", h.Undo("4"));
        Assert.Equal("0", h.Undo("3"));
        h.Record("1", "size", 6000);
        h.Record("0", "size", 6100); // Back where it started.
        Assert.False(h.CanUndo);
    }

    [Fact]
    public void ManyStepsStayLimited()
    {
        var h = new History<string>("0");
        for (int i = 1; i <= 500; i++) h.Record(i.ToString());
        int steps = 0;
        for (var now = "500"; h.Undo(now) is { } earlier; now = earlier) steps++;
        Assert.Equal(100, steps);
    }

    private static Task<string> Photo(TestFolder dir, string name, int day) =>
        dir.SaveAsync(name, 60, 40, (x, y) => (x * 4, y * 5, day * 20), new DateTime(2024, 1, day));

    private static string Names(Project p) => string.Join(" ", p.Sequence().Select(i => Path.GetFileNameWithoutExtension(i.Name)));

    [Fact]
    public async Task ProjectReturnsToEveryEarlierState()
    {
        using var one = new TestFolder();
        using var two = new TestFolder();
        await Photo(one, "a.png", 1);
        await Photo(one, "b.png", 2);
        await Photo(two, "c.png", 3);
        var p = new Project { Name = "First" };
        await p.AddAsync([new(one.Path, true, false)]);
        var h = new History<ProjectState>(ProjectState.Capture(p));
        void Step() => h.Record(ProjectState.Capture(p));

        p.Images.Single(i => i.Name == "a.png").Manual = ManualChoice.Exclude; Step();
        p.Name = "Second"; Step();
        (p.Settings.SecondsPerImage, p.Settings.Stamp) = (2, new StampStyle { Size = 9 }); Step();
        p.References.Add(p.Images.Single(i => i.Name == "b.png")); await p.CompareAsync(); Step();
        await p.AddAsync([new(two.Path, true, false)]); await p.CompareAsync(); Step();
        Assert.Equal(3, p.Images.Count);
        Assert.Equal(2, p.LockedCount);
        var final = ProjectState.Capture(p);

        bool Undo() => h.Undo(ProjectState.Capture(p))!.Restore(p);
        Assert.True(Undo()); // The added folder.
        Assert.Equal((2, 1, 0, 1), (p.Images.Count, p.Sources.Count, p.LockedCount, p.Batch));
        Assert.True(Undo()); // The reference image.
        Assert.Empty(p.References);
        var stamp = p.Settings.Stamp;
        Assert.False(Undo()); // Settings.
        Assert.Equal((0.5, 5), (p.Settings.SecondsPerImage, p.Settings.Stamp.Size));
        Assert.NotSame(stamp, p.Settings.Stamp);
        Undo();
        Assert.Equal("First", p.Name);
        Assert.Equal("b", Names(p));
        Undo();
        Assert.Equal("a b", Names(p));
        Assert.False(h.CanUndo);

        while (h.CanRedo) h.Redo(ProjectState.Capture(p))!.Restore(p);
        Assert.Equal(final, ProjectState.Capture(p));
    }

    [Fact]
    public async Task PhotosTheAppFoundStayOnlyWhereTheyBelong()
    {
        using var one = new TestFolder();
        using var two = new TestFolder();
        await Photo(one, "a.png", 1);
        await Photo(two, "b.png", 2);
        var p = new Project();
        await p.AddAsync([new(one.Path, true, false)]);
        var h = new History<ProjectState>(ProjectState.Capture(p));
        p.Settings.Loop = false;
        h.Record(ProjectState.Capture(p));
        await p.AddAsync([new(two.Path, true, true)]);
        h.Record(ProjectState.Capture(p));

        await Photo(one, "c.png", 3);
        await Photo(two, "d.png", 4);
        var found = await p.CheckForNewAsync();
        h.Rewrite(s => s.With(found.Added, p.Batch));
        h.Refresh(ProjectState.Capture(p));
        Assert.Equal("a b c d", Names(p));

        h.Undo(ProjectState.Capture(p))!.Restore(p);
        Assert.Equal("a c", Names(p)); // The second folder left with everything in it.
        h.Undo(ProjectState.Capture(p))!.Restore(p);
        Assert.Equal("a c", Names(p));
        Assert.True(p.Settings.Loop);
        while (h.CanRedo) h.Redo(ProjectState.Capture(p))!.Restore(p);
        Assert.Equal("a b c d", Names(p));
    }

    [Fact]
    public void TakingOverSettingsNotifiesOnlyAboutChanges()
    {
        TimelapseSettings a = new(), b = new() { Order = SortOrder.NewestFirst, FromDate = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero) };
        var changed = new List<string?>();
        a.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        a.CopyFrom(TimelapseSettings.FromJson(b.ToJson()));
        Assert.Equal(["FromDate", "Order"], changed.Order());
        Assert.Equal(b.ToJson(), a.ToJson());
    }
}
