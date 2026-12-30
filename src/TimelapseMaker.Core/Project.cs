using System.Text.Json;
using System.Text.Json.Serialization;

namespace TimelapseMaker.Core;

/// <summary>A folder or single photo that was added to a project.</summary>
public sealed record PhotoSource(string Path, bool IsFolder, bool IncludeSubfolders);

/// <summary>The photos in which the app looks for sets that look alike.</summary>
public sealed class AutomaticSearch
{
    /// <summary>How many photos make a timeline.</summary>
    public int Minimum { get; set; } = Grouping.SuggestedMinimum;
    public List<PhotoSource> Sources { get => Rest.Sources; set => Rest.Sources = value; }
    public List<ImageItem> Images { get => Rest.Images; set => Rest.Images = value; }

    /// <summary>Photos were added, but have not been looked at yet.</summary>
    public bool Pending { get; set; }

    /// <summary>
    /// The folders to look in, with the photos that are in no timeline. The user left out those of timelines they deleted.
    /// </summary>
    [JsonIgnore] public ProjectTimeline Rest { get; } = new() { Found = true };
}

/// <summary>
/// One or more timelapses that belong together. The first one is stored where projects had their only one before, so that
/// older files open here, and older versions of the app can still open that timeline of newer files.
/// </summary>
public sealed class Project : IJsonOnDeserialized
{
    private int _storedCurrent;

    public Project() => Current = First;

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? WatchFolders { get; set; } // null follows the app setting.
    public DateTime Created { get; init; } = DateTime.Now;
    public DateTime Modified { get; set; } = DateTime.Now;

    // The first timeline, as older versions know it. Use Current for the one that is showing.
    public int Batch { get => First.Batch; set => First.Batch = value; }
    public List<PhotoSource> Sources { get => First.Sources; init => First.Sources = value; }
    public List<ImageItem> Images { get => First.Images; init => First.Images = value; }
    public List<ImageItem> References { get => First.References; init => First.References = value; }
    public TimelapseSettings Settings { get => First.Settings; init => First.Settings = value; }

    // Only in the file when there is something to tell, so that a project with one timeline looks as it always did.
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal string? TimelineName { get => First.Name.Length == 0 ? null : First.Name; set => First.Name = value ?? ""; }

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal bool TimelineFound { get => First.Found; set => First.Found = value; }

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal List<ProjectTimeline>? OtherTimelines
    {
        get => Timelines.Count > 1 ? Timelines[1..] : null;
        set => Timelines = [First, .. value ?? []];
    }

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal int? CurrentTimeline
    {
        get => Timelines.Count > 1 ? Timelines.IndexOf(Current) : null;
        set => _storedCurrent = value ?? 0;
    }

    [JsonPropertyName("AutomaticSearch"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AutomaticSearch? Automatic { get; set; }

    /// <summary>Never empty.</summary>
    [JsonIgnore] public List<ProjectTimeline> Timelines { get; internal set; } = [new()];

    /// <summary>The timeline that is showing.</summary>
    [JsonIgnore] public ProjectTimeline Current { get; set; }

    private ProjectTimeline First => Timelines[0];

    /// <summary>Everything that holds photos: the timelines, and the photos that are in none.</summary>
    [JsonIgnore] public IEnumerable<ProjectTimeline> Holders => Automatic is null ? Timelines : Timelines.Append(Automatic.Rest);

    /// <summary>All photos and reference images. The same photo can be there more than once.</summary>
    [JsonIgnore] public IEnumerable<ImageItem> Items => Holders.SelectMany(t => t.Images.Concat(t.References));

    [JsonIgnore] public IEnumerable<PhotoSource> AllSources => Holders.SelectMany(t => t.Sources);
    [JsonIgnore] public bool IsEmpty => Holders.All(t => t.Images.Count == 0);

    /// <summary>How many photo files cannot be found.</summary>
    [JsonIgnore] public int MissingCount => Holders.SelectMany(t => t.Images).Where(i => i.Missing).DistinctBy(i => i.Path, StringComparer.OrdinalIgnoreCase).Count();

    void IJsonOnDeserialized.OnDeserialized()
    {
        foreach (var t in Holders)
        {
            if (t?.Settings is null || t.Sources is null || t.Images is null || t.References is null || t.Sources.Contains(null!)
                || t.Images.Concat(t.References).Any(i => string.IsNullOrEmpty(i?.Path)))
                throw new JsonException("Incomplete project.");
            t.Name ??= "";
            t.Settings.Repair();
        }
        Name ??= "";
        Current = _storedCurrent >= 0 && _storedCurrent < Timelines.Count ? Timelines[_storedCurrent] : First;
        if (Automatic is not null) Automatic.Minimum = Math.Clamp(Automatic.Minimum, Grouping.LeastMinimum, Grouping.MostMinimum);
    }

    /// <summary>The contents of another project with a new identity: that one may still be on this computer.</summary>
    internal static Project CopyOf(Project p, string name, DateTime created) =>
        new() { Name = name, Created = created, Timelines = p.Timelines, Current = p.Current, Automatic = p.Automatic, WatchFolders = p.WatchFolders };

    // ---- Timelines ----

    public string Title(ProjectTimeline timeline, Strings l) =>
        timeline.Name.Length > 0 ? timeline.Name : l.Format(l.TimelineNumber, Math.Max(0, Timelines.IndexOf(timeline)) + 1);

    private static bool IsBlank(ProjectTimeline t) => t.Images.Count == 0 && t.Sources.Count == 0;

    /// <summary>The first free number, not counting the empty timeline that a project starts with.</summary>
    private string NewName(Strings l, IEnumerable<ProjectTimeline>? others = null)
    {
        var used = Timelines.Where(t => !IsBlank(t)).Concat(others ?? []).Select(t => Title(t, l)).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        int n = 1;
        while (used.Contains(l.Format(l.TimelineNumber, n))) n++;
        return l.Format(l.TimelineNumber, n);
    }

    /// <summary>Adds a timeline and shows it. It takes the place of the one that is showing when that is still empty.</summary>
    public void AddTimeline(ProjectTimeline timeline, Strings l)
    {
        if (timeline.Name.Length == 0) timeline.Name = NewName(l);
        if (IsBlank(Current)) Timelines.Remove(Current);
        Timelines.Add(timeline);
        Current = timeline;
    }

    /// <summary>
    /// Takes a timeline out of the project. Photos the app found stay known, so that it does not make the same timeline again.
    /// </summary>
    public void RemoveTimeline(ProjectTimeline timeline)
    {
        int i = Timelines.IndexOf(timeline);
        if (Timelines.Count < 2 || i < 0) return;
        Timelines.RemoveAt(i);
        if (Current == timeline) Current = Timelines[Math.Min(i, Timelines.Count - 1)];
        if (!timeline.Found || Automatic is null) return;
        foreach (var image in timeline.Images) (image.Manual, image.Locked, image.Similarity) = (ManualChoice.Exclude, false, null);
        Automatic.Rest.Images.AddRange(timeline.Images);
    }

    /// <summary>Looks for photos that have appeared in the folders of this project since the last time.</summary>
    /// <param name="settings">For new timelines.</param>
    public async Task<AddResult> CheckForNewAsync(TimelapseSettings settings, Strings l, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var result = new AddResult();
        foreach (var timeline in Timelines.Where(t => t.Sources.Exists(s => s.IsFolder)).ToList())
            result.Include(await timeline.AddAsync(timeline.Sources.Where(s => s.IsFolder), null, progress, ct));
        if (Automatic is { } automatic)
            result.Include(await FindAsync(automatic.Rest.Sources.Where(s => s.IsFolder), automatic.Minimum, settings, l, progress, ct: ct));
        return result;
    }

    /// <summary>
    /// Adds photos to the timelines the app made that they look like, and makes new timelines of the other photos that look alike.
    /// </summary>
    /// <param name="settings">For new timelines. The similarity threshold says how much photos have to look alike.</param>
    /// <param name="looking">Called when all photos have been read, before they are compared.</param>
    public async Task<AddResult> FindAsync(IEnumerable<PhotoSource> sources, int minimum, TimelapseSettings settings, Strings l,
        IProgress<(int Done, int Total)>? progress = null, Action? looking = null, IProgress<(int Done, int Total)>? comparing = null, CancellationToken ct = default)
    {
        var search = Automatic ?? new AutomaticSearch { Minimum = minimum };
        var rest = search.Rest;
        var result = await rest.AddAsync(sources, Timelines.Where(t => t.Found).SelectMany(t => t.Images).ToList(), progress, ct);
        if (result.Added.Count > 0 || search.Minimum != minimum) search.Pending = true;
        (search.Minimum, Automatic) = (minimum, search);
        if (!search.Pending) return result;

        looking?.Invoke();
        var open = rest.Images.Where(i => !i.Missing && i.Manual != ManualChoice.Exclude).ToList();
        var targets = Timelines.Where(t => t.Found).ToList();
        await SimilarityScorer.EnsureFeaturesAsync(open.Concat(targets.SelectMany(t => t.References)).Distinct().ToList(), comparing, ct);
        ct.ThrowIfCancellationRequested();

        settings = settings.Clone(); // The user may change them in the meantime.
        var (fits, groups) = await Task.Run(() =>
        {
            var fits = open.Select(i => (Image: i, Timeline: Grouping.Best(i, targets))).ToList();
            // In the order of time, so that the outcome does not depend on the order of the files.
            var left = fits.Where(f => f.Timeline is null).Select(f => f.Image)
                .OrderBy(i => i.GetDate(DateSource.Auto).Date).ThenBy(i => i.Path, StringComparer.Ordinal).ToList();
            return (fits, Grouping.Find(left, minimum, settings.SimilarityThreshold / 100, settings.MatchMode, settings.UseLocation, comparing, ct));
        }, ct);
        ct.ThrowIfCancellationRequested();

        // From here on nothing can fail or be cancelled.
        result.Placed.Clear();
        foreach (var timeline in targets)
        {
            var images = fits.Where(f => f.Timeline == timeline).Select(f => f.Image).ToList();
            if (images.Count == 0) continue;
            var (added, replaced) = timeline.Insert(images);
            timeline.ScoreOpen();
            result.Replaced += replaced;
            result.Placed.Add((timeline, added));
        }
        foreach (var group in groups)
        {
            var timeline = new ProjectTimeline { Name = NewName(l, result.Timelines), Found = true, References = group.References, Settings = settings.Clone() };
            timeline.Insert(group.Images);
            timeline.ScoreOpen();
            result.Timelines.Add(timeline);
            result.Placed.Add((timeline, timeline.Images.ToList()));
        }
        var gone = fits.Where(f => f.Timeline is not null).Select(f => f.Image).Concat(groups.SelectMany(g => g.Images)).ToHashSet();
        rest.Images.RemoveAll(gone.Contains);
        result.Placed.Add((rest, result.Added.Where(i => !gone.Contains(i)).ToList()));
        search.Pending = false;
        if (result.Timelines.Count == 0) return result;
        Timelines.RemoveAll(IsBlank); // The one a project starts with.
        Timelines.AddRange(result.Timelines);
        if (!Timelines.Contains(Current)) Current = First;
        return result;
    }

    /// <summary>Puts all photos in one timeline when none of them look alike.</summary>
    public void StopSearching()
    {
        if (Automatic is not { } automatic) return;
        Automatic = null;
        automatic.Rest.Found = false;
        if (Timelines.Exists(t => t.Images.Count > 0)) return;
        automatic.Rest.Settings = First.Settings;
        Timelines = [automatic.Rest];
        Current = First;
    }

    // ---- All timelines together ----

    /// <summary>Compares the photos of all timelines with their reference images, starting with the one that is showing.</summary>
    /// <returns>The number of photos whose fingerprint had to be computed.</returns>
    public async Task<int> CompareAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        int count = 0;
        foreach (var timeline in Timelines.OrderBy(t => t != Current).ToList()) count += await timeline.CompareAsync(progress, ct);
        return count;
    }

    /// <summary>Finds missing photos in another folder, by name and size, for example after they were moved.</summary>
    /// <returns>The number of photos and reference images that were found.</returns>
    public async Task<int> RelinkAsync(string folder)
    {
        await RefreshMissingAsync();
        if (!Items.Any(i => i.Missing)) return 0;
        var files = await Task.Run(() => ImageScanner.ListImages(folder, recursive: true).ToLookup(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase));
        int count = 0;
        foreach (var holder in Holders.ToList()) count += await holder.RelinkAsync(files);
        return count;
    }

    public async Task RefreshMissingAsync()
    {
        var images = Items.ToList();
        var missing = await Task.Run(() => images.ConvertAll(i => !File.Exists(i.Path)));
        for (int i = 0; i < images.Count; i++) images[i].Missing = missing[i];
    }
}

/// <summary>What the list of projects shows.</summary>
public sealed record ProjectSummary(Guid Id, string Name, DateTime Modified, int Selected, int Total, string? Cover, DateTime? From, DateTime? To,
    int Timelines = 1);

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
        foreach (var timeline in project.Timelines) timeline.Lock();
        return project;
    }

    private Project ReadProject(Guid id)
    {
        var project = JsonSerializer.Deserialize<Project>(File.ReadAllText(Path.Combine(FolderOf(id), ProjectFile)), CoreJson.Options)
            ?? throw new JsonException("Empty project.");
        if (project.Id != id) throw new JsonException("Another project.");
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
        var copy = Project.CopyOf(original, name, DateTime.Now);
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
        var dates = p.Timelines.SelectMany(t => t.Sequence().Select(i => i.GetDate(t.Settings.DateSource).Date)).ToList();
        return new(p.Id, p.Name, p.Modified, dates.Count, p.Holders.Sum(t => t.Images.Count), p.Current.Cover,
            dates.Count == 0 ? null : dates.Min(), dates.Count == 0 ? null : dates.Max(), p.Timelines.Count);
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
        var items = project.Items.Where(i => i.Features is not null)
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
        var items = project.Items.ToLookup(i => i.Path, StringComparer.OrdinalIgnoreCase);
        for (int n = reader.ReadInt32(); n > 0; n--)
        {
            var path = reader.ReadString();
            var features = ImageFeatures.Read(reader);
            foreach (var item in items[path]) item.Features = features;
        }
    }
}
