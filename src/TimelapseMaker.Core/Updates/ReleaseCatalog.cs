using System.Text.Json;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace TimelapseMaker.Core;

/// <param name="Installable">The release carries a package for updating. Others only have separate downloads.</param>
public sealed record PublishedVersion(SemanticVersion Version, string Tag, bool Prerelease, DateTimeOffset Date,
    string Notes, string Page, bool Installable);

/// <summary>All versions on GitHub, for going back to an earlier one.</summary>
public static class ReleaseCatalog
{
    private const string Api = $"https://api.github.com/repos/{ReleaseSource.Owner}/releases?per_page=100";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static Task<PublishedVersion[]> ListAsync(CancellationToken ct) => ListAsync(async page =>
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Api}&page={page}");
        request.Headers.UserAgent.ParseAdd("TimelapseMaker");
        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    });

    public static async Task<PublishedVersion[]> ListAsync(Func<int, Task<string>> load)
    {
        var all = new List<PublishedVersion>();
        for (int page = 1; ; page++)
        {
            var (versions, count) = Parse(await load(page));
            all.AddRange(versions);
            if (count < 100) return all.OrderByDescending(v => v.Version).ToArray();
        }
    }

    private static (List<PublishedVersion> Versions, int Count) Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<PublishedVersion>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            var tag = release.GetProperty("tag_name").GetString()!;
            var files = release.GetProperty("assets").EnumerateArray().Select(a => a.GetProperty("name").GetString()!).ToArray();
            // Tags can be shorter than the packaged version, so 1.2 contains 1.2.0.
            const string start = ReleaseSource.PackageId + "-", end = "-full.nupkg";
            var package = files.FirstOrDefault(f => f.StartsWith(start, StringComparison.Ordinal) && f.EndsWith(end, StringComparison.Ordinal));
            if (!SemanticVersion.TryParse(package?[start.Length..^end.Length] ?? Normalize(tag), out var version)) continue;
            result.Add(new(version, tag, release.GetProperty("prerelease").GetBoolean() || version.IsPrerelease,
                release.GetProperty("published_at").GetDateTimeOffset(), release.GetProperty("body").GetString() ?? "",
                $"{ReleaseSource.Repository}/releases/tag/{Uri.EscapeDataString(tag)}",
                package is not null && files.Contains("releases.win.json")));
        }
        return (result, document.RootElement.GetArrayLength());
    }

    private static string Normalize(string tag)
    {
        var parts = tag.TrimStart('v', 'V').Split('-', 2);
        var numbers = parts[0].Split('.').ToList();
        while (numbers.Count < 3) numbers.Add("0");
        return string.Join('.', numbers) + (parts.Length > 1 ? "-" + parts[1] : "");
    }

    /// <summary>Each release has its own list of packages, so point Velopack at just that one and let it verify the package.</summary>
    public static async Task<(UpdateManager Manager, UpdateInfo Update)?> FindAsync(PublishedVersion release, CancellationToken ct,
        IFileDownloader? downloader = null, IVelopackLocator? locator = null)
    {
        var source = new SimpleWebSource($"{ReleaseSource.Repository}/releases/download/{Uri.EscapeDataString(release.Tag)}/", downloader);
        var manager = new UpdateManager(source, new UpdateOptions { AllowVersionDowngrade = true, ExplicitChannel = "win" }, locator);
        var update = await manager.CheckForUpdatesAsync().WaitAsync(ct);
        return update is not null && update.TargetFullRelease.PackageId == ReleaseSource.PackageId
            && update.TargetFullRelease.Version == release.Version ? (manager, update) : null;
    }
}
