using System.Text.Json;
using System.Text.Json.Serialization;

namespace TimelapseMaker.Core;

/// <summary>A folder or single photo that was added to a project.</summary>
public sealed record PhotoSource(string Path, bool IsFolder, bool IncludeSubfolders);

/// <param name="Replaced">DNG photos in the project that made way for the JPEG of the same photo.</param>
public sealed record AddResult(IReadOnlyList<ImageItem> Added, int Unreadable, IReadOnlyList<string> UnavailableFolders, int Replaced);

/// <summary>
/// A saved timelapse: its photos, reference images and settings. Photos that have been compared get locked as soon as
/// newer ones arrive, so that adding photos never changes what was selected before.
/// </summary>
public sealed class Project
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public DateTime Created { get; init; } = DateTime.Now;
    public DateTime Modified { get; set; } = DateTime.Now;
    public int Batch { get; set; }
    public List<PhotoSource> Sources { get; init; } = [];
    public List<ImageItem> Images { get; init; } = [];
    public List<ImageItem> References { get; init; } = [];
    public TimelapseSettings Settings { get; init; } = new();

    [JsonIgnore] public bool HasReferences => References.Count > 0;
    [JsonIgnore] public int LockedCount => Images.Count(i => i.Locked);

    public List<ImageItem> Sequence() => SequenceBuilder.Build(Images, Settings, HasReferences);

    /// <summary>Photos that are left out because of their score or because the user removed them, best score first.</summary>
    public List<ImageItem> Rejected() => Images
        .Where(i => !i.Missing && !SequenceBuilder.IsAccepted(i, Settings, HasReferences))
        .OrderByDescending(i => i.Similarity ?? 0).ToList();

    /// <summary>A photo is new when it came with the latest of several imports.</summary>
    public bool IsNew(ImageItem image) => Batch > 1 && image.Batch == Batch;

    /// <summary>Adds photos and folders. Photos that are already in the project are not read again.</summary>
    public async Task<AddResult> AddAsync(IEnumerable<PhotoSource> sources,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var added = sources.ToList();
        var unavailable = new List<string>();
        var known = Images.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var normal = Images.Where(i => !i.Missing && !RawImage.IsRaw(i.Path)).Select(i => WithoutExtension(i.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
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
        int replaced = PreferNormalPhotos(result.Images);
        if (result.Images.Count > 0)
        {
            Lock();
            Batch++;
            foreach (var image in result.Images) image.Batch = Batch;
            Images.AddRange(result.Images);
        }
        return new(result.Images, result.Unreadable, unavailable, replaced);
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

    /// <summary>Looks for photos that have appeared in the folders of this project since the last time.</summary>
    public Task<AddResult> CheckForNewAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default) =>
        AddAsync(Sources.Where(s => s.IsFolder).ToList(), progress, ct);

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

    /// <summary>Finds missing photos in another folder, by name and size, for example after they were moved.</summary>
    /// <returns>The number of photos and reference images that were found.</returns>
    public async Task<int> RelinkAsync(string folder)
    {
        await RefreshMissingAsync();
        var missing = Images.Concat(References).Distinct().Where(i => i.Missing).ToList();
        if (missing.Count == 0) return 0;
        var used = Images.Where(i => !i.Missing).Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = Sources.ToList();
        var (found, moved) = await Task.Run(() =>
        {
            var byName = ImageScanner.ListImages(folder, recursive: true).ToLookup(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);
            var found = new Dictionary<ImageItem, string>();
            // The same photo can be both in the timelapse and a reference.
            foreach (var same in missing.GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase))
            {
                var match = byName[Path.GetFileName(same.Key)].Where(p => !used.Contains(p) && new FileInfo(p).Length == same.First().FileSize)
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

    public async Task RefreshMissingAsync()
    {
        var images = Images.Concat(References).ToList();
        var missing = await Task.Run(() => images.ConvertAll(i => !File.Exists(i.Path)));
        for (int i = 0; i < images.Count; i++) images[i].Missing = missing[i];
    }
}

/// <summary>What the list of projects shows.</summary>
public sealed record ProjectSummary(Guid Id, string Name, DateTime Modified, int Selected, int Total, string? Cover, DateTime? From, DateTime? To);

/// <summary>Stores each project in its own folder: a readable project.json and the fingerprints next to it.</summary>
public sealed class ProjectStore(string root)
{
    private const string ProjectFile = "project.json", FingerprintFile = "fingerprints.bin", SummaryFile = "summary.json";
    private const int Magic = 0x504C5446; // "FTLP"

    public string Root => root;

    private string FolderOf(Guid id) => Path.Combine(root, id.ToString("N"));

    /// <summary>Lists all projects, most recently used first. Damaged ones are counted, not deleted.</summary>
    public (List<ProjectSummary> Projects, int Damaged) List()
    {
        var list = new List<ProjectSummary>();
        int damaged = 0;
        if (!Directory.Exists(root)) return (list, 0);
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out var id) || !File.Exists(Path.Combine(folder, ProjectFile))) continue;
            try
            {
                var file = Path.Combine(folder, SummaryFile);
                var summary = File.Exists(file) ? JsonSerializer.Deserialize<ProjectSummary>(File.ReadAllText(file), CoreJson.Options) : null;
                list.Add(summary ?? Summarize(ReadProject(id)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { damaged++; }
        }
        return (list.OrderByDescending(p => p.Modified).ToList(), damaged);
    }

    /// <summary>Opens a project. Its selection is locked from then on.</summary>
    public Project Load(Guid id)
    {
        var project = ReadProject(id);
        try { ReadFingerprints(project); }
        catch (Exception e) when (e is IOException or InvalidDataException) { } // They are computed again when needed.
        project.Lock();
        return project;
    }

    private Project ReadProject(Guid id)
    {
        var project = JsonSerializer.Deserialize<Project>(File.ReadAllText(Path.Combine(FolderOf(id), ProjectFile)), CoreJson.Options)
            ?? throw new JsonException("Empty project.");
        if (project.Id != id || project.Settings is null || project.Images is null || project.References is null || project.Sources is null)
            throw new JsonException("Incomplete project.");
        project.Settings.Repair();
        return project;
    }

    /// <param name="fingerprints">Pass false when no fingerprint was added, to skip the largest file.</param>
    public void Save(Project project, bool fingerprints = true)
    {
        var folder = FolderOf(project.Id);
        Directory.CreateDirectory(folder);
        project.Modified = DateTime.Now;
        // Fingerprints first: project.json must never promise more than there is.
        if (fingerprints) WriteAtomically(Path.Combine(folder, FingerprintFile), stream => WriteFingerprints(project, stream));
        WriteAtomically(Path.Combine(folder, ProjectFile), stream => JsonSerializer.Serialize(stream, project, CoreJson.Options));
        WriteAtomically(Path.Combine(folder, SummaryFile), stream => JsonSerializer.Serialize(stream, Summarize(project), CoreJson.Options));
    }

    /// <summary>Saves a copy that is independent of the original; both use the same photo files.</summary>
    /// <returns>The identity of the copy.</returns>
    public Guid Duplicate(Guid id, string name)
    {
        var original = ReadProject(id);
        try { ReadFingerprints(original); }
        catch (Exception e) when (e is IOException or InvalidDataException) { } // They are computed again when needed.
        var copy = new Project
        {
            Name = name, Batch = original.Batch, Sources = original.Sources, Images = original.Images,
            References = original.References, Settings = original.Settings,
        };
        Save(copy);
        return copy.Id;
    }

    /// <summary>The name with the next free number, so a copy of "Garden" or "Garden (2)" becomes "Garden (3)".</summary>
    public static string DuplicateName(string name, IEnumerable<string> used)
    {
        var taken = used.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        // Up to three digits, because "(2024)" is more likely a year than a copy.
        var match = System.Text.RegularExpressions.Regex.Match(name, @"^(.+) \(([1-9]\d{0,2})\)$");
        var (start, n) = match.Success ? (match.Groups[1].Value, int.Parse(match.Groups[2].Value) + 1) : (name, 2);
        while (taken.Contains($"{start} ({n})")) n++;
        return $"{start} ({n})";
    }

    public void Delete(Guid id)
    {
        // Only the project's own files: never anything a user may have put next to them.
        var folder = FolderOf(id);
        foreach (var name in new[] { ProjectFile, SummaryFile, FingerprintFile }) File.Delete(Path.Combine(folder, name));
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }

    private static ProjectSummary Summarize(Project p)
    {
        var sequence = p.Sequence();
        var dates = sequence.Select(i => i.GetDate(p.Settings.DateSource).Date).ToList();
        return new(p.Id, p.Name, p.Modified, sequence.Count, p.Images.Count, (sequence.LastOrDefault() ?? p.Images.LastOrDefault())?.Path,
            dates.Count == 0 ? null : dates.Min(), dates.Count == 0 ? null : dates.Max());
    }

    private static void WriteAtomically(string path, Action<Stream> write)
    {
        var temporary = path + ".tmp";
        using (var stream = File.Create(temporary)) write(stream);
        File.Move(temporary, path, overwrite: true);
    }

    private static void WriteFingerprints(Project project, Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        var items = project.Images.Concat(project.References).Where(i => i.Features is not null)
            .DistinctBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
        writer.Write(Magic);
        writer.Write(ImageFeatures.FormatVersion);
        writer.Write(items.Count);
        foreach (var item in items)
        {
            writer.Write(item.Path);
            item.Features!.Write(writer);
        }
    }

    private void ReadFingerprints(Project project)
    {
        var file = Path.Combine(FolderOf(project.Id), FingerprintFile);
        if (!File.Exists(file)) return;
        using var reader = new BinaryReader(new BufferedStream(File.OpenRead(file)));
        if (reader.ReadInt32() != Magic || reader.ReadInt32() != ImageFeatures.FormatVersion) return;
        var items = project.Images.Concat(project.References).ToLookup(i => i.Path, StringComparer.OrdinalIgnoreCase);
        for (int n = reader.ReadInt32(); n > 0; n--)
        {
            var path = reader.ReadString();
            var features = ImageFeatures.Read(reader);
            foreach (var item in items[path]) item.Features = features;
        }
    }
}
