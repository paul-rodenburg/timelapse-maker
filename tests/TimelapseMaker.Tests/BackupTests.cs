using System.IO.Compression;
using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

public class BackupTests
{
    private static async Task<Project> ProjectAsync(TestFolder dir)
    {
        Directory.CreateDirectory(dir.File("one"));
        Directory.CreateDirectory(dir.File("two"));
        await dir.SaveAsync(@"one\a.png", 40, 30, (x, _) => (x * 6, 0, 0), new(2024, 1, 1));
        await dir.SaveAsync(@"two\a.png", 40, 30, (x, _) => (0, x * 6, 0), new(2024, 1, 2));
        await dir.SaveAsync(@"two\b.png", 44, 30, (x, _) => (0, 0, x * 5), new(2024, 1, 3));
        File.SetLastWriteTime(dir.File(@"one\a.png"), new(2020, 2, 3, 4, 5, 6));
        var project = new Project { Name = "House: north" };
        await project.AddAsync([new(dir.File("one"), true, false), new(dir.File("two"), true, false)]);
        project.References.Add(project.Images.Single(i => i.Name == "b.png"));
        project.Images.Single(i => i.Name == "b.png").Manual = ManualChoice.Include;
        project.Settings.SecondsPerImage = 0.7;
        return project;
    }

    [Fact]
    public async Task BackupRestoresEverythingElsewhere()
    {
        using var dir = new TestFolder();
        var project = await ProjectAsync(dir);
        var before = project.Images.Select(i => i.Path).ToList();
        var bytes = before.ToDictionary(p => p, File.ReadAllBytes);
        var file = dir.File("x.timelapse");
        Assert.Equal(new(3, 0), await ProjectBackup.SaveAsync(project, file));
        Assert.Equal(before, project.Images.Select(i => i.Path)); // The project itself does not change.
        Directory.Delete(dir.File("one"), true);
        Directory.Delete(dir.File("two"), true);

        var target = Directory.CreateDirectory(dir.File("restored")).FullName;
        var restored = await ProjectBackup.RestoreAsync(file, target);
        Assert.NotEqual(project.Id, restored.Id);
        Assert.Equal(("House: north", 0.7), (restored.Name, restored.Settings.SecondsPerImage));
        Assert.Equal(3, restored.Images.Select(i => i.Path).Distinct().Count());
        for (int i = 0; i < 3; i++)
        {
            Assert.StartsWith(Path.Combine(target, "House_ north"), restored.Images[i].Path);
            Assert.Equal(bytes[before[i]], File.ReadAllBytes(restored.Images[i].Path));
        }
        Assert.Equal(ManualChoice.Include, restored.Images.Single(i => i.Name == "b.png").Manual);
        Assert.Equal(restored.Images.Single(i => i.Name == "b.png").Path, restored.References.Single().Path);
        Assert.Contains(restored.Images, i => File.GetLastWriteTime(i.Path) == new DateTime(2020, 2, 3, 4, 5, 6));
        Assert.Empty((await restored.CheckForNewAsync()).Added);

        // A second restore must not touch the first one.
        var again = await ProjectBackup.RestoreAsync(file, target);
        Assert.StartsWith(Path.Combine(target, "House_ north (2)"), again.Images[0].Path);
    }

    [Fact]
    public async Task BackupLeavesOutMissingPhotos()
    {
        using var dir = new TestFolder();
        var project = await ProjectAsync(dir);
        File.Delete(dir.File(@"two\b.png"));
        Assert.Equal(new(2, 1), await ProjectBackup.SaveAsync(project, dir.File("x.timelapse")));
        var restored = await ProjectBackup.RestoreAsync(dir.File("x.timelapse"), dir.Path);
        Assert.Equal((2, 0), (restored.Images.Count, restored.References.Count));
        Assert.Equal(3, project.Images.Count);
    }

    [Fact]
    public async Task SmallBackupHoldsTheTimelapseAndItsReferences()
    {
        using var dir = new TestFolder();
        var project = await ProjectAsync(dir);
        project.References.Clear();
        await dir.SaveAsync("ref.png", 50, 30, (x, _) => (x * 5, 9, 0), new(2023, 1, 1)); // Not one of the photos.
        project.References.Add((await ImageScanner.ReadAsync(dir.File("ref.png")))!);
        project.References.Add(project.Images.Single(i => i.Name == "b.png"));
        foreach (var i in project.Images)
        {
            (i.Similarity, i.Accepted, i.Locked) = (0.5, i.Path == dir.File(@"one\a.png"), true);
            i.Manual = i.Name == "b.png" ? ManualChoice.Exclude : ManualChoice.None;
        }
        var kept = Assert.Single(project.Sequence());

        long Size(params string[] files) => files.Sum(f => new FileInfo(dir.File(f)).Length);
        var (all, selected) = await ProjectBackup.MeasureAsync(project);
        Assert.Equal(new(4, Size(@"one\a.png", @"two\a.png", @"two\b.png", "ref.png")), all);
        Assert.Equal(new(3, Size(@"one\a.png", @"two\b.png", "ref.png")), selected);

        var file = dir.File("x.timelapse");
        Assert.Equal(new(3, 0), await ProjectBackup.SaveAsync(project, file, onlySelected: true));
        Assert.InRange(new FileInfo(file).Length, selected.Bytes, selected.Bytes + 5000);
        Assert.Equal(3, project.Images.Count);

        var restored = await ProjectBackup.RestoreAsync(file, Directory.CreateDirectory(dir.File("restored")).FullName);
        Assert.Equal(File.ReadAllBytes(kept.Path), File.ReadAllBytes(Assert.Single(restored.Sequence()).Path));
        Assert.Single(restored.Images);
        Assert.Equal(2, restored.References.Count);
        Assert.All(restored.References, r => Assert.True(File.Exists(r.Path)));
        Assert.Empty((await restored.CheckForNewAsync()).Added); // Reference images do not join the timelapse.

        File.Delete(kept.Path);
        await project.RefreshMissingAsync();
        Assert.Equal(new(2, 1), await ProjectBackup.SaveAsync(project, file, onlySelected: true));
        Assert.Equal(2, (await ProjectBackup.MeasureAsync(project)).Selected.Photos);
    }

    [Fact]
    public async Task CancelledBackupKeepsTheOldOne()
    {
        using var dir = new TestFolder();
        var project = await ProjectAsync(dir);
        File.WriteAllText(dir.File("x.timelapse"), "old");
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ProjectBackup.SaveAsync(project, dir.File("x.timelapse"), progress: new Stop(cancel), ct: cancel.Token));
        Assert.Equal("old", File.ReadAllText(dir.File("x.timelapse")));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.partial"));
    }

    private sealed class Stop(CancellationTokenSource cancel) : IProgress<(int, int)>
    {
        public void Report((int, int) value) => cancel.Cancel();
    }

    [Theory]
    [InlineData("..\\\\evil.png")]
    [InlineData("../evil.png")]
    [InlineData("C:\\\\evil.png")]
    [InlineData("evil.exe")]
    [InlineData("a.png:stream.png")]
    public async Task HostileBackupsAreRefusedAndCleanedUp(string name)
    {
        using var dir = new TestFolder();
        using (var zip = ZipFile.Open(dir.File("x.timelapse"), ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("project.json").Open()))
                w.Write("{\"Name\":\"..\",\"Images\":[{\"Path\":\"" + name + "\"}],\"References\":[],\"Sources\":[],\"Settings\":{}}");
            using (var w = new StreamWriter(zip.CreateEntry("photos/" + name.Replace("\\\\", "\\")).Open())) w.Write("x");
        }
        var target = Directory.CreateDirectory(dir.File("target")).FullName;
        await Assert.ThrowsAsync<InvalidDataException>(() => ProjectBackup.RestoreAsync(dir.File("x.timelapse"), target));
        Assert.Empty(Directory.GetFileSystemEntries(target));
        Assert.Equal(2, Directory.GetFileSystemEntries(dir.Path).Length);
    }

    [Fact]
    public async Task OtherFilesAreNotBackups()
    {
        using var dir = new TestFolder();
        File.WriteAllText(dir.File("text.timelapse"), "hello");
        await Assert.ThrowsAsync<InvalidDataException>(() => ProjectBackup.RestoreAsync(dir.File("text.timelapse"), dir.Path));
        using (var zip = ZipFile.Open(dir.File("zip.timelapse"), ZipArchiveMode.Create)) zip.CreateEntry("readme.txt");
        await Assert.ThrowsAsync<InvalidDataException>(() => ProjectBackup.RestoreAsync(dir.File("zip.timelapse"), dir.Path));
    }

    [Fact]
    public async Task RelinkFindsAMovedFolder()
    {
        using var dir = new TestFolder();
        var project = await ProjectAsync(dir);
        Directory.CreateDirectory(dir.File(@"new\deeper"));
        Directory.Move(dir.File("one"), dir.File(@"new\deeper\one"));
        Directory.Move(dir.File("two"), dir.File(@"new\deeper\two"));
        await dir.SaveAsync(@"new\b.png", 10, 10, (_, _) => (9, 9, 9)); // Same name, another photo.
        await project.RefreshMissingAsync();
        Assert.Equal(3, project.Images.Count(i => i.Missing));

        await project.RelinkAsync(dir.File("new"));
        Assert.DoesNotContain(project.Images.Concat(project.References), i => i.Missing);
        Assert.Equal([@"one\a.png", @"two\a.png", @"two\b.png"],
            project.Images.Select(i => Path.GetRelativePath(dir.File(@"new\deeper"), i.Path)).Order());
        Assert.Equal([dir.File(@"new\deeper\one"), dir.File(@"new\deeper\two")], project.Sources.Select(s => s.Path).Order());
        Assert.Empty((await project.CheckForNewAsync()).Added);
    }

    [Fact]
    public async Task RelinkLeavesPhotosThatAreNotFound()
    {
        using var dir = new TestFolder();
        var project = await ProjectAsync(dir);
        Directory.CreateDirectory(dir.File("empty"));
        File.Delete(dir.File(@"two\b.png"));
        Assert.Equal(0, await project.RelinkAsync(dir.File("empty")));
        Assert.Equal(2, project.Sources.Count);
        Assert.Equal(2, project.Images.Count(i => !i.Missing));
    }
}
