using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using TimelapseMaker.Core;

namespace TimelapseMaker;

public enum MessageKind { Info, Success, Error }

/// <param name="Video">An exported video the message is about.</param>
public sealed record AppMessage(MessageKind Kind, string Text, string? Video = null);

/// <summary>State that outlives the pages: app settings, the open project, its sequence and the export.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ProjectStore _store;
    private readonly DispatcherQueueTimer _saveTimer;
    private CancellationTokenSource _add = new(), _compare = new(), _export = new();
    private bool _dirty, _newFingerprints;

    public MainViewModel(AppSettings app, ProjectStore store)
    {
        (App, _store) = (app, store);
        _saveTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _saveTimer.Interval = TimeSpan.FromSeconds(1);
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick += (_, _) => Save();
    }

    public AppSettings App { get; }
    public ProjectStore Store => _store;
    public Strings L => Strings.For(App.Language);

    public Project? Project { get; private set; }
    public IReadOnlyList<ImageItem> Sequence { get; private set; } = [];
    public IReadOnlyList<ImageItem> LeftOut { get; private set; } = [];
    public ObservableCollection<FrameItem> References { get; } = [];
    public int ManualCount => Project?.Images.Count(i => i.Manual != ManualChoice.None) ?? 0;
    public Task ExportTask { get; private set; } = Task.CompletedTask;

    /// <summary>The image to show when the page of the project opens again.</summary>
    public int CurrentIndex { get; set; }

    /// <summary>Photos are being added; adding more has to wait.</summary>
    public bool IsAdding { get; private set; }

    /// <summary>Text for work in progress, or null when idle.</summary>
    [ObservableProperty] public partial string? BusyText { get; private set; }
    [ObservableProperty] public partial double BusyProgress { get; private set; }
    [ObservableProperty] public partial AppMessage? Message { get; set; }

    /// <summary>The images or their order changed.</summary>
    public event Action? SequenceChanged;

    /// <summary>Another project was opened, or the open one was renamed or closed.</summary>
    public event Action? ProjectChanged;

    // ---- Projects ----

    /// <summary>Starts a project with the given photos. It is saved once it contains any.</summary>
    public Task CreateProjectAsync(IReadOnlyList<PhotoSource> sources)
    {
        var first = sources[0];
        var name = Path.GetFileName(first.IsFolder ? Path.TrimEndingDirectorySeparator(first.Path) : Path.GetDirectoryName(first.Path));
        Attach(new Project
        {
            Name = UniqueName(string.IsNullOrWhiteSpace(name) ? L.DefaultFileName : name),
            Settings = App.Defaults.Clone(),
        });
        return AddAsync(sources);
    }

    private string UniqueName(string name)
    {
        var used = _store.List().Projects.Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var result = name;
        for (int n = 2; used.Contains(result); n++) result = $"{name} ({n})";
        return result;
    }

    /// <summary>Opens a saved project; returns false when it is damaged or gone.</summary>
    public async Task<bool> OpenProjectAsync(Guid id)
    {
        if (Project?.Id == id) return true;
        Save();
        Project project;
        try { project = await Task.Run(() => _store.Load(id)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
        await project.RefreshMissingAsync();
        Attach(project);
        _ = FinishOpeningAsync(project);
        return true;
    }

    private async Task FinishOpeningAsync(Project project)
    {
        if (App.CheckForNewOnOpen && project.Sources.Any(s => s.IsFolder)) await CheckForNewAsync(quiet: true);
        else await CompareAsync();
        int missing = project.Images.Count(i => i.Missing);
        if (missing > 0 && project == Project && Message is null) Message = new(MessageKind.Info, L.Format(L.MissingPhotos, missing));
    }

    public void Rename(string name)
    {
        if (Project is null || string.IsNullOrWhiteSpace(name)) return;
        Project.Name = name.Trim();
        MarkDirty();
        ProjectChanged?.Invoke();
    }

    /// <summary>Closes the open project without saving it, because it is being deleted.</summary>
    public void Discard()
    {
        _dirty = false;
        Attach(null);
    }

    private void Attach(Project? project)
    {
        Save();
        _add.Cancel();
        _compare.Cancel();
        IsAdding = false;
        BusyText = null;
        Message = null;
        if (Project is not null) Project.Settings.PropertyChanged -= OnSettingChanged;
        Project = project;
        if (project is not null) project.Settings.PropertyChanged += OnSettingChanged;
        CurrentIndex = 0;
        _newFingerprints = false;
        RefreshReferenceItems();
        Rebuild();
        ProjectChanged?.Invoke();
    }

    private void MarkDirty()
    {
        _dirty = true;
        _saveTimer.Start();
    }

    /// <summary>Saves outstanding changes to the open project.</summary>
    public void Save()
    {
        _saveTimer.Stop();
        if (!_dirty || Project is null || Project.Images.Count == 0) return;
        try
        {
            _store.Save(Project, _newFingerprints);
            _dirty = _newFingerprints = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = new(MessageKind.Error, $"{L.SaveFailed} {e.Message}");
        }
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TimelapseSettings.MatchMode) or nameof(TimelapseSettings.UseLocation):
                Project!.ScoreOpen();
                Rebuild();
                break;
            case nameof(TimelapseSettings.Order) or nameof(TimelapseSettings.DateSource)
                or nameof(TimelapseSettings.Thinning) or nameof(TimelapseSettings.SimilarityThreshold)
                or nameof(TimelapseSettings.FromDate) or nameof(TimelapseSettings.ToDate):
                Rebuild();
                break;
        }
        MarkDirty();
    }

    // ---- Photos ----

    /// <summary>Turns files and folders the user chose into sources; other files are ignored.</summary>
    public List<PhotoSource> SourcesFrom(IEnumerable<string> paths) => paths
        .Where(p => Directory.Exists(p) || ImageScanner.IsImage(p))
        .Select(p => new PhotoSource(p, Directory.Exists(p), App.IncludeSubfolders)).ToList();

    public Task AddAsync(IReadOnlyList<PhotoSource> sources) =>
        AddAsync((project, progress, ct) => project.AddAsync(sources, progress, ct), quiet: false);

    /// <param name="quiet">Only report when there is something new.</param>
    public Task CheckForNewAsync(bool quiet = false) =>
        AddAsync((project, progress, ct) => project.CheckForNewAsync(progress, ct), quiet);

    private async Task AddAsync(Func<Project, IProgress<(int, int)>, CancellationToken, Task<AddResult>> add, bool quiet)
    {
        if (Project is not { } project || IsAdding) return;
        IsAdding = true;
        Message = null;
        _compare.Cancel(); // Started again below, with the new photos included.
        var ct = Restart(ref _add);
        SetBusy(L.Scanning, 0, 0);
        AddResult result;
        try { result = await add(project, ProgressFor(L.Scanning, ct), ct); }
        catch (OperationCanceledException) { return; } // Another project was opened.
        if (ct.IsCancellationRequested) return;
        IsAdding = false;
        BusyText = null;
        MarkDirty();
        Rebuild();
        await CompareAsync();
        if (project != Project) return;

        var parts = new List<string>();
        if (project.Images.Count == 0) parts.Add(L.NoPhotos);
        else if (result.Added.Count == 0) { if (!quiet) parts.Add(L.NoNewPhotos); }
        else if (project.Batch > 1) parts.Add(L.Format(L.AddedPhotos, result.Added.Count, result.Added.Intersect(Sequence).Count()));
        if (result.Unreadable > 0 && (!quiet || result.Added.Count > 0)) parts.Add(L.Format(L.Unreadable, result.Unreadable));
        if (result.UnavailableFolders.Count > 0) parts.Add(L.Format(L.FolderUnavailable, string.Join(", ", result.UnavailableFolders)));
        if (parts.Count > 0)
            Message = new(result.UnavailableFolders.Count > 0 ? MessageKind.Error : MessageKind.Info, string.Join(" ", parts));
    }

    public async Task AddReferencesAsync(IEnumerable<string> paths)
    {
        if (Project is not { } project) return;
        bool failed = false;
        foreach (var path in paths)
        {
            bool Same(ImageItem i) => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase);
            if (project.References.Any(Same)) continue;
            var item = project.Images.Find(Same) ?? await ImageScanner.ReadAsync(path);
            if (item is null) failed = true;
            else project.References.Add(item);
        }
        if (project != Project) return;
        if (failed) Message = new(MessageKind.Error, L.ReferenceFailed);
        RefreshReferenceItems();
        await CompareAsync();
    }

    public Task RemoveReferenceAsync(ImageItem? item)
    {
        if (item is null) Project!.References.Clear();
        else Project!.References.Remove(item);
        RefreshReferenceItems();
        return CompareAsync();
    }

    public void RefreshReferenceItems()
    {
        References.Clear();
        foreach (var r in Project?.References ?? []) References.Add(new FrameItem(r, L, Project!.Settings.DateSource));
    }

    /// <summary>Judges all photos again, including the ones that were locked in.</summary>
    public async Task ReanalyzeAsync()
    {
        if (Project is not { } project || IsAdding) return;
        _compare.Cancel();
        SetBusy(L.Comparing, 0, 0);
        await project.UnlockAsync();
        if (project != Project) return;
        _newFingerprints = true;
        await CompareAsync();
    }

    private async Task CompareAsync()
    {
        if (Project is not { } project) return;
        var ct = Restart(ref _compare);
        try
        {
            if (await project.CompareAsync(ProgressFor(L.Comparing, ct), ct) > 0) _newFingerprints = true;
        }
        catch (OperationCanceledException) { return; } // A newer comparison or another project took over.
        if (ct.IsCancellationRequested) return;
        BusyText = null;
        Rebuild();
        MarkDirty();
    }

    public void SetManual(IEnumerable<ImageItem> items, ManualChoice choice)
    {
        foreach (var i in items) i.Manual = choice;
        Rebuild();
        MarkDirty();
    }

    public void ClearManual() => SetManual(Project!.Images, ManualChoice.None);

    private void Rebuild()
    {
        Sequence = Project?.Sequence() ?? [];
        LeftOut = Project?.Rejected() ?? [];
        SequenceChanged?.Invoke();
    }

    // ---- Export ----

    public void CancelExport() => _export.Cancel();

    /// <summary>Exports a snapshot of the current timelapse; returns the number of skipped images.</summary>
    public Task<int> ExportAsync(string path, IProgress<double> progress)
    {
        var ct = Restart(ref _export);
        var task = VideoExporter.ExportAsync(Sequence, Project!.Settings.Clone(), L.Culture, path, progress, ct);
        ExportTask = task.ContinueWith(_ => { }, TaskScheduler.Default); // Never faults; for waiting only.
        return task;
    }

    private Progress<(int Done, int Total)> ProgressFor(string template, CancellationToken ct)
    {
        // Reports arrive later than the work itself, so ignore those of work that is over.
        return new(p => { if (!ct.IsCancellationRequested && p.Done < p.Total) SetBusy(template, p.Done, p.Total); });
    }

    private void SetBusy(string template, int done, int total)
    {
        BusyText = L.Format(template, done, total);
        BusyProgress = total == 0 ? 0 : 100.0 * done / total;
    }

    private static CancellationToken Restart(ref CancellationTokenSource source)
    {
        source.Cancel();
        source = new CancellationTokenSource();
        return source.Token;
    }
}
