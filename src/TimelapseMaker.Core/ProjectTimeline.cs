using System.Text.Json.Serialization;

namespace TimelapseMaker.Core;

/// <summary>What an import brought in.</summary>
public sealed class AddResult
{
    public List<ImageItem> Added { get; init; } = [];
    public int Unreadable { get; set; }
    public List<string> UnavailableFolders { get; init; } = [];

    /// <summary>DNG photos in the project that made way for the JPEG of the same photo.</summary>
    public int Replaced { get; set; }

    /// <summary>Where the photos went.</summary>
    public List<(ProjectTimeline Timeline, IReadOnlyList<ImageItem> Images)> Placed { get; } = [];

    /// <summary>The timelines that were made for them.</summary>
    public List<ProjectTimeline> Timelines { get; } = [];

    public void Include(AddResult other)
    {
        Added.AddRange(other.Added);
        Unreadable += other.Unreadable;
        UnavailableFolders.AddRange(other.UnavailableFolders.Except(UnavailableFolders, StringComparer.OrdinalIgnoreCase).ToList());
        Replaced += other.Replaced;
        Placed.AddRange(other.Placed);
        Timelines.AddRange(other.Timelines);
    }
}

/// <summary>
/// One timelapse of a project: its photos, reference images and settings. Photos that have been compared get locked as
/// soon as newer ones arrive, so that adding photos never changes what was selected before.
/// </summary>
public sealed class ProjectTimeline
{
    /// <summary>Empty for the timeline that a project starts with.</summary>
    public string Name { get; set; } = "";

    /// <summary>Whether the app made it from photos that look alike. Such photos are added to it when more appear.</summary>
    public bool Found { get; set; }

    public int Batch { get; set; }
    public List<PhotoSource> Sources { get; set; } = [];
    public List<ImageItem> Images { get; set; } = [];
    public List<ImageItem> References { get; set; } = [];
    public TimelapseSettings Settings { get; set; } = new();

    [JsonIgnore] public bool HasReferences => References.Count > 0;
    [JsonIgnore] public int LockedCount => Images.Count(i => i.Locked);

    /// <summary>The photo that stands for this timeline in lists.</summary>
    [JsonIgnore] public string? Cover => (Sequence().LastOrDefault() ?? Images.LastOrDefault())?.Path;

    public List<ImageItem> Sequence() => SequenceBuilder.Build(Images, Settings, HasReferences);

    /// <summary>Photos that are left out because of their score or because the user removed them, best score first.</summary>
    public List<ImageItem> Rejected() => Images
        .Where(i => !i.Missing && !SequenceBuilder.IsAccepted(i, Settings, HasReferences))
        .OrderByDescending(i => i.Similarity ?? 0).ToList();

    /// <summary>A photo is new when it came with the latest of several imports.</summary>
    public bool IsNew(ImageItem image) => Batch > 1 && image.Batch == Batch;

    /// <summary>Adds photos and folders. Photos that are already here, or in the other list, are not read again.</summary>
    public async Task<AddResult> AddAsync(IEnumerable<PhotoSource> sources, IReadOnlyCollection<ImageItem>? others = null,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var added = sources.ToList();
        var unavailable = new List<string>();
        var here = Images.Concat(others ?? []).ToList();
        var known = here.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var normal = here.Where(i => !i.Missing && !RawImage.IsRaw(i.Path)).Select(i => WithoutExtension(i.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = await Task.Run(() =>
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in added)
                if (!source.IsFolder) found.Add(source.Path);
                else
                {
                    try { found.UnionWith(ImageScanner.ListImages(source.Path, source.IncludeSubfolders)); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unavailable.Add(source.Path); }
                }
            found.ExceptWith(known);
            found.RemoveWhere(f => RawImage.IsRaw(f) && normal.Contains(WithoutExtension(f))); // No need to read these.
            return found;
        }, ct);

        var result = await ImageScanner.ReadAllAsync(files, progress, ct);
        ct.ThrowIfCancellationRequested();
        // Nothing in the project changes before this point, so cancelling leaves it as it was.
        foreach (var source in added.Where(s => !unavailable.Contains(s.Path)))
        {
            Sources.RemoveAll(s => string.Equals(s.Path, source.Path, StringComparison.OrdinalIgnoreCase));
            Sources.Add(source);
        }
        // Photos that took the place of a DNG are new to the project too, but keep what was decided about the DNG.
        var (fresh, replaced) = Insert(result.Images);
        return new() { Added = fresh, Unreadable = result.Unreadable, UnavailableFolders = unavailable, Replaced = replaced, Placed = { (this, fresh) } };
    }

    /// <summary>Adds photos that have been read.</summary>
    /// <returns>The photos that are new, and the number of DNG photos that made way.</returns>
    public (List<ImageItem> Added, int Replaced) Insert(IEnumerable<ImageItem> images)
    {
        var fresh = images.ToList();
        int replaced = PreferNormalPhotos(fresh);
        if (fresh.Count > 0)
        {
            Lock();
            Batch++;
            foreach (var image in fresh) image.Batch = Batch;
            Images.AddRange(fresh);
        }
        return (fresh, replaced);
    }

    private static string WithoutExtension(string path) => Path.ChangeExtension(path, null);

    /// <summary>
    /// Cameras often save a photo both as DNG and as JPEG. The JPEG already has the colors the camera intended, so it
    /// always wins, also when the DNG came first. A JPEG that cannot be read is not in the lists, so its DNG stays.
    /// </summary>
    /// <param name="added">New photos, which are not in the project yet.</param>
    /// <returns>The number of DNG photos that were in the project and made way.</returns>
    private int PreferNormalPhotos(List<ImageItem> added)
    {
        var byPath = new Dictionary<string, ImageItem>(StringComparer.OrdinalIgnoreCase);
        var byShot = new Dictionary<(string Name, DateTime Taken), ImageItem>();
        static (string, DateTime) Shot(ImageItem i) => (Path.GetFileNameWithoutExtension(i.Path).ToUpperInvariant(), i.DateTaken!.Value);
        foreach (var image in Images.Where(i => !i.Missing).Concat(added).Where(i => !RawImage.IsRaw(i.Path)))
        {
            byPath.TryAdd(WithoutExtension(image.Path), image);
            if (image.DateTaken is not null) byShot.TryAdd(Shot(image), image);
        }
        // Next to each other the name is enough. In separate folders the time must be the same too, as cameras reuse names.
        ImageItem? Normal(ImageItem i) => !RawImage.IsRaw(i.Path) ? null
            : byPath.GetValueOrDefault(WithoutExtension(i.Path)) ?? (i.DateTaken is null ? null : byShot.GetValueOrDefault(Shot(i)));

        added.RemoveAll(i => Normal(i) is not null);
        int replaced = 0;
        for (int n = Images.Count - 1; n >= 0; n--)
        {
            var raw = Images[n];
            if (Normal(raw) is not { } image) continue;
            replaced++;
            if (image.Manual == ManualChoice.None) image.Manual = raw.Manual;
            if (added.Remove(image))
            {
                // It is the same photo, so what was decided about it stays.
                (image.Batch, image.Similarity, image.Accepted, image.Locked) = (raw.Batch, raw.Similarity, raw.Accepted, raw.Locked);
                Images[n] = image;
            }
            else Images.RemoveAt(n);
        }
        return replaced;
    }

    /// <summary>Compares the photos that are not locked with the reference images.</summary>
    /// <returns>The number of photos whose fingerprint had to be computed.</returns>
    public async Task<int> CompareAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var open = Images.Where(i => !i.Locked).ToList();
        if (!HasReferences)
        {
            foreach (var image in open) image.Similarity = null;
            return 0;
        }
        // A reference is often one of the photos as well; share the work.
        var byPath = Images.Where(i => i.Features is not null).ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var reference in References)
            if (byPath.TryGetValue(reference.Path, out var same)) reference.Features ??= same.Features;

        List<ImageItem> needed = [.. References, .. open.Where(i => !i.Missing)];
        int missing = needed.Count(i => i.Features is null);
        await SimilarityScorer.EnsureFeaturesAsync(needed, progress, ct);
        ct.ThrowIfCancellationRequested();
        ScoreOpen();
        return missing;
    }

    /// <summary>Scores photos that are not locked again, for example after another match mode was chosen.</summary>
    public void ScoreOpen() => SimilarityScorer.Score(
        Images.Where(i => !i.Locked), References, Settings.MatchMode, Settings.UseLocation);

    /// <summary>Makes the current selection final for every photo that has been compared.</summary>
    public void Lock()
    {
        if (!HasReferences) return; // Without references nothing has been selected yet.
        foreach (var image in Images.Where(i => !i.Locked && i.Similarity is not null))
        {
            image.Accepted = image.Similarity * 100 >= Settings.SimilarityThreshold;
            image.Locked = true;
        }
    }

    /// <summary>
    /// Releases all photos so that they are judged again. Choices the user made by hand remain. Fingerprints are kept
    /// unless the file has changed.
    /// </summary>
    public async Task UnlockAsync()
    {
        var changed = await Task.Run(() => Images.Concat(References).Where(i =>
        {
            var info = new FileInfo(i.Path);
            return info.Exists && (info.Length != i.FileSize || info.LastWriteTime != i.FileModified);
        }).ToList());
        foreach (var image in changed)
        {
            if (await ImageScanner.ReadAsync(image.Path) is not { } fresh) continue;
            fresh.Manual = image.Manual;
            fresh.Batch = image.Batch;
            if (Images.IndexOf(image) is >= 0 and var i) Images[i] = fresh;
            if (References.IndexOf(image) is >= 0 and var r) References[r] = fresh;
        }
        foreach (var image in Images) image.Locked = false;
    }

    /// <summary>Finds missing photos among other files, by name and size, for example after they were moved.</summary>
    /// <returns>The number of photos and reference images that were found.</returns>
    internal async Task<int> RelinkAsync(ILookup<string, string> files)
    {
        var missing = Images.Concat(References).Distinct().Where(i => i.Missing).ToList();
        if (missing.Count == 0) return 0;
        var used = Images.Where(i => !i.Missing).Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = Sources.ToList();
        var (found, moved) = await Task.Run(() =>
        {
            var found = new Dictionary<ImageItem, string>();
            // The same photo can be both in the timelapse and a reference.
            foreach (var same in missing.GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase))
            {
                var match = files[Path.GetFileName(same.Key)].Where(p => !used.Contains(p) && new FileInfo(p).Length == same.First().FileSize)
                    // Cameras reuse names, so prefer the file whose folders are the same as before.
                    .OrderByDescending(p => SharedEnd(p, same.Key)).FirstOrDefault();
                if (match is null) continue;
                used.Add(match);
                foreach (var item in same) found[item] = match;
            }

            var moved = new Dictionary<PhotoSource, string>();
            foreach (var source in sources.Where(s => s.IsFolder && !Directory.Exists(s.Path)))
            {
                // Everything after the source folder is the same in both places, so the rest is its new location.
                var root = Path.TrimEndingDirectorySeparator(source.Path) + Path.DirectorySeparatorChar;
                var target = found.Where(f => f.Key.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    .Select(f => (Now: f.Value, Tail: Path.DirectorySeparatorChar + f.Key.Path[root.Length..]))
                    .Where(f => f.Now.EndsWith(f.Tail, StringComparison.OrdinalIgnoreCase)).Select(f => f.Now[..^f.Tail.Length])
                    .GroupBy(p => p, StringComparer.OrdinalIgnoreCase).MaxBy(g => g.Count());
                if (target is not null) moved[source] = target.Key;
            }
            return (found, moved);
        });
        foreach (var (item, path) in found) (item.Path, item.Missing) = (path, false);
        foreach (var (source, path) in moved)
        {
            Sources.Remove(source);
            if (!Sources.Any(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase))) Sources.Add(source with { Path = path });
        }
        // Photos that were added one by one.
        foreach (var source in Sources.Where(s => !s.IsFolder && !File.Exists(s.Path)).ToList()) Sources.Remove(source);
        return found.Count;
    }

    private static int SharedEnd(string a, string b)
    {
        int n = 0;
        while (n < a.Length && n < b.Length && char.ToUpperInvariant(a[^(n + 1)]) == char.ToUpperInvariant(b[^(n + 1)])) n++;
        return n;
    }
}
