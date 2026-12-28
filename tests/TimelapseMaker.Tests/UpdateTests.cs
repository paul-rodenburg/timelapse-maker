using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TimelapseMaker.Core;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace TimelapseMaker.Tests;

public class UpdateTests
{
    /// <summary>GitHub's answers for one release, without any network.</summary>
    private sealed class FakeGitHub(string version, bool prerelease, string packageId = ReleaseSource.PackageId) : IFileDownloader
    {
        private const string Download = ReleaseSource.Repository + "/releases/download/v-test/";
        private readonly byte[] _package = Encoding.UTF8.GetBytes("package");
        private string PackageName => $"{packageId}-{version}-full.nupkg";
        public bool Empty { get; init; }

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers, double timeout)
        {
            if (url.StartsWith($"https://api.github.com/repos/{ReleaseSource.Owner}/releases"))
                return Task.FromResult(Empty ? "[]" : JsonSerializer.Serialize(new[] { new
                {
                    name = "Test", prerelease, published_at = "2026-01-01T00:00:00Z",
                    assets = new[] { "releases.win.json", PackageName }.Select(n => new { name = n, browser_download_url = Download + n }),
                } }));
            Assert.StartsWith(Download + "releases.win.json", url);
            return Task.FromResult(JsonSerializer.Serialize(new { Assets = new[] { new
            {
                PackageId = packageId, Version = version, Type = "Full", FileName = PackageName, Size = _package.Length,
                SHA1 = Convert.ToHexString(SHA1.HashData(_package)), SHA256 = Convert.ToHexString(SHA256.HashData(_package)),
                NotesMarkdown = "- New", NotesHTML = "",
            } } }));
        }

        public async Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers, double timeout) =>
            Encoding.UTF8.GetBytes(await DownloadString(url, headers, timeout));

        public Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers, double timeout, CancellationToken cancelToken) =>
            File.WriteAllBytesAsync(targetFile, _package, cancelToken);
    }

    private static async Task<UpdateInfo?> CheckAsync(FakeGitHub github, string installed, bool prereleases = false)
    {
        using var dir = new TestFolder();
        var locator = new TestVelopackLocator(ReleaseSource.PackageId, installed, dir.Path, dir.Path, dir.Path, dir.File("Update.exe"), "win");
        return await new UpdateManager(new ReleaseSource(prereleases, github), locator: locator).CheckForUpdatesAsync();
    }

    [Fact]
    public async Task FindsANewerRelease()
    {
        var update = await CheckAsync(new("1.3.0", false), "1.2.0");
        Assert.Equal(("1.3.0", "- New"), (update!.TargetFullRelease.Version.ToString(), update.TargetFullRelease.NotesMarkdown));
        Assert.Null(await CheckAsync(new("1.2.0", false), "1.2.0"));
    }

    [Fact]
    public async Task PrereleasesOnlyWhenAsked()
    {
        await Assert.ThrowsAsync<NoReleasesException>(() => CheckAsync(new("1.3.0-beta.1", true), "1.2.0"));
        Assert.NotNull(await CheckAsync(new("1.3.0-beta.1", true), "1.2.0", prereleases: true));
    }

    [Fact]
    public async Task ReportsWhenNothingWasPublished()
    {
        await Assert.ThrowsAsync<NoReleasesException>(() => CheckAsync(new("1.3.0", false) { Empty = true }, "1.2.0"));
        await Assert.ThrowsAsync<NoReleasesException>(() => CheckAsync(new("1.3.0", false, "SomethingElse"), "1.2.0"));
    }

    [Fact]
    public async Task GoesBackToAnEarlierVersion()
    {
        using var dir = new TestFolder();
        var locator = new TestVelopackLocator(ReleaseSource.PackageId, "1.3.0", dir.Path, dir.Path, dir.Path, dir.File("Update.exe"), "win");
        static PublishedVersion Published(string version) => new(SemanticVersion.Parse(version), "v-test", false, default, "", "", true);
        var github = new FakeGitHub("1.2.0", false);
        var (manager, update) = (await ReleaseCatalog.FindAsync(Published("1.2.0"), default, github, locator))!.Value;
        Assert.Equal("1.2.0", update.TargetFullRelease.Version.ToString());
        await manager.DownloadUpdatesAsync(update);
        Assert.Single(Directory.GetFiles(dir.Path, "*-1.2.0-full.nupkg"));
        Assert.Null(await ReleaseCatalog.FindAsync(Published("1.1.0"), default, github, locator)); // The release has another version.
    }

    [Fact]
    public async Task ListsVersions()
    {
        static string Release(string tag, bool draft, params string[] files) => JsonSerializer.Serialize(new
        {
            tag_name = tag, draft, prerelease = tag.Contains('-'), published_at = "2026-01-01T00:00:00Z", body = (string?)null,
            assets = files.Select(name => new { name }),
        });
        var json = $"[{Release("v1.1", false, "setup.exe")},{Release("1.2", false, "releases.win.json", ReleaseSource.PackageId + "-1.2.0-full.nupkg")},{Release("1.3-beta", false)},{Release("2.0", true)},{Release("nightly", false)}]";
        var versions = await ReleaseCatalog.ListAsync(_ => Task.FromResult(json));
        Assert.Equal(["1.3.0-beta", "1.2.0", "1.1.0"], versions.Select(v => v.Version.ToString()));
        Assert.Equal([false, true, false], versions.Select(v => v.Installable));
        Assert.Equal([true, false, false], versions.Select(v => v.Prerelease));
    }

    [Fact]
    public void ReadsNotesUpToTheInstalledVersion()
    {
        var notes = ReleaseNotes.ReadHistory("# Title\r\n\r\n## 1.3\r\n- c\r\n\r\n## 1.2.1\r\n### New\r\n- b\r\n\r\n## 1.2\r\n- a\r\n", "1.2.1").ToList();
        Assert.Equal([new("1.2.1", "### New\r\n- b"), new("1.2", "- a")], notes);
        Assert.Equal(("1.2", "1.2.3", "1.2.0-beta"), (ReleaseNotes.DisplayVersion("1.2.0"), ReleaseNotes.DisplayVersion("1.2.3"), ReleaseNotes.DisplayVersion("1.2.0-beta")));
    }

    [Fact]
    public void OffersThePreviousVersionAfterTwoFailedStarts()
    {
        using var dir = new TestFolder();
        var file = dir.File("launch.json");
        LaunchRecord.Begin(file, "1.1.0").Healthy(file);
        Assert.False(LaunchRecord.Begin(file, "1.2.0").OfferRollback);
        Assert.False(LaunchRecord.Begin(file, "1.2.0").OfferRollback);
        var third = LaunchRecord.Begin(file, "1.2.0");
        Assert.True(third.OfferRollback);
        third.Healthy(file);
        Assert.False(LaunchRecord.Begin(file, "1.2.0").OfferRollback);
        File.WriteAllText(file, "garbage");
        Assert.Equal(1, LaunchRecord.Begin(file, "1.2.0").Failures);
    }
}
