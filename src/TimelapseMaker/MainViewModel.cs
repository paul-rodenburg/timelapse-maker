using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using TimelapseMaker.Core;

namespace TimelapseMaker;

public enum MessageKind { Info, Success, Error }

/// <param name="Video">An exported video the message is about.</param>
/// <param name="OffersRelink">Shows a button to look for the missing photos.</param>
public sealed record AppMessage(MessageKind Kind, string Text, string? Video = null, bool OffersRelink = false);

/// <summary>State that outlives the pages: app settings, the open project, its sequence and the export.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ProjectStore _store;
    private readonly DispatcherQueueTimer _saveTimer;
    private readonly DispatcherQueueTimer _alignTimer;
    private readonly FolderWatcher _watcher;
    private CancellationTokenSource _add = new(), _compare = new(), _align = new(), _export = new();
    private bool _dirty, _newFingerprints;
    private readonly History<ProjectState> _history;
    private ProjectState _state; // The latest one that was captured.
    private bool _restoring, _together; // Settings change through undo, or several at once.
    private bool _working; // Photos are being unlocked or looked up; undo has to wait.
    private bool _comparing;
    private bool _opened; // The photos of the open project have been compared once.

    public MainViewModel(AppSettings app, ProjectStore store)
    {
        (App, _store) = (app, store);
        _history = new(_state = ProjectState.Capture(new()));
        _saveTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick += (_, _) => Save();
        // The sequence changes many times while a slider moves; aligning waits until that is over.
        _alignTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _alignTimer.Interval = TimeSpan.FromMilliseconds(600);
        _alignTimer.IsRepeating = false;
        _alignTimer.Tick += (_, _) => _ = AlignAsync();
        _watcher = new(OnPhotosAppeared);
        app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppSettings.WatchFolders)) UpdateWatcher(); };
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

    /// <summary>Photos of the timelapse still have to be aligned, or that is happening now.</summary>
    public bool IsAlignPending { get; private set; }

    /// <summary>Text for work in progress, or null when idle.</summary>
    [ObservableProperty] public partial string? BusyText { get; private set; }
    [ObservableProperty] public partial double BusyProgress { get; private set; }
    [ObservableProperty] public partial AppMessage? Message { get; set; }

    /// <summary>Whether the open project is on disk with all its changes.</summary>
    [ObservableProperty] public partial SaveState SaveState { get; private set; }

    public bool CanUndo => _history.CanUndo && !IsAdding && !_working;
    public bool CanRedo => _history.CanRedo && !IsAdding && !_working;

    /// <summary>Undo or redo changed the settings of the project.</summary>
    public event Action? Restored;

    /// <summary>The images or their order changed.</summary>
    public event Action? SequenceChanged;

    /// <summary>Aligning started, or finished with other positions for the photos.</summary>
    public event Action? AlignChanged;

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

    public string UniqueName(string name)
    {
        var used = _store.List().Projects.Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var result = name;
        for (int n = 2; used.Contains(result); n++) result = $"{name} ({n})";
        return result;
    }

    /// <summary>Makes a copy of a project and returns its identity. Throws when that is not possible.</summary>
    public Task<Guid> DuplicateAsync(Guid id, string name)
    {
        if (Project?.Id == id) Save();
        return Task.Run(() => _store.Duplicate(id, ProjectStore.DuplicateName(name, _store.List().Projects.Select(p => p.Name))));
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
        if (missing > 0 && project == Project && Message is null)
            Message = new(MessageKind.Info, L.Format(L.MissingPhotos, missing), OffersRelink: true);
    }

    public void Rename(string name)
    {
        if (Project is null || string.IsNullOrWhiteSpace(name)) return;
        Project.Name = name.Trim();
        MarkDirty();
        Record("name");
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
        _align.Cancel();
        IsAdding = _working = _dirty = false;
        _saveTimer.Stop();
        BusyText = null;
        Message = null;
        if (Project is not null) Project.Settings.PropertyChanged -= OnSettingChanged;
        Project = project;
        if (project is not null) project.Settings.PropertyChanged += OnSettingChanged;
        CurrentIndex = 0;
        _newFingerprints = _opened = _comparing = false;
        RefreshReferenceItems();
        Rebuild();
        UpdateWatcher();
        SaveState = project is { Images.Count: > 0 } ? SaveState.Saved : SaveState.None;
        if (project is not null) _history.Reset(Capture());
        HistoryChanged();
        ProjectChanged?.Invoke();
    }

    // ---- Undo ----

    private ProjectState Capture() => _state = ProjectState.Capture(Project!, _state);

    private void HistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    /// <summary>Makes what the user just changed a step to undo.</summary>
    /// <param name="kind">Quick changes of the same kind become one step.</param>
    private void Record(string? kind = null)
    {
        if (_restoring || _together || Project is null) return;
        _history.Record(Capture(), kind);
        HistoryChanged();
    }

    /// <summary>Makes several changes that count as one step.</summary>
    public void ChangeTogether(Action change)
    {
        _together = true;
        try { change(); }
        finally { _together = false; }
        Record();
    }

    public void Undo() => Restore(CanUndo ? _history.Undo(Capture()) : null);
    public void Redo() => Restore(CanRedo ? _history.Redo(Capture()) : null);

    private void Restore(ProjectState? state)
    {
        if (state is null || Project is not { } project) return;
        var name = project.Name;
        int count = project.Images.Count;
        bool compare;
        _restoring = true;
        try
        {
            compare = state.Restore(project);
            Restored?.Invoke();
        }
        finally { _restoring = false; }
        if (project.Images.Count != count) Message = null; // It is about the photos that came or went.
        if (compare) _newFingerprints = true; // The file may lack those of photos that came back.
        RefreshReferenceItems();
        UpdateWatcher();
        Rebuild();
        MarkDirty();
        HistoryChanged();
        if (project.Name != name) ProjectChanged?.Invoke();
        if (compare) _ = CompareAsync();
    }

    // ---- Watching folders ----

    private void UpdateWatcher() => _watcher.Watch(App.WatchFolders ? Project?.Sources ?? [] : []);

    private void OnPhotosAppeared()
    {
        if (IsAdding) _watcher.Restart(); // Look again when the current import is done.
        else _ = CheckForNewAsync(quiet: true);
    }

    private void MarkDirty()
    {
        _dirty = true;
        SaveState = Project is { Images.Count: > 0 } ? SaveState.Saving : SaveState.None;
        _saveTimer.Interval = TimeSpan.FromSeconds(1);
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
            if (SaveState == SaveState.Failed && Message?.Text.StartsWith(L.SaveFailed) == true) Message = null; // Solved.
            SaveState = SaveState.Saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (SaveState != SaveState.Failed) Message = new(MessageKind.Error, $"{L.SaveFailed} {e.Message}");
            SaveState = SaveState.Failed;
            _saveTimer.Interval = TimeSpan.FromSeconds(10); // Perhaps the drive comes back.
            _saveTimer.Start();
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
            case nameof(TimelapseSettings.AutoAlign):
                ScheduleAlign();
                break;
        }
        MarkDirty();
        Record(e.PropertyName);
    }

    // ---- Photos ----

    /// <summary>Turns files and folders the user chose into sources; other files are ignored.</summary>
    public List<PhotoSource> SourcesFrom(IEnumerable<string> paths) => paths
        .Where(p => Directory.Exists(p) || ImageScanner.IsImage(p))
        .Select(p => new PhotoSource(p, Directory.Exists(p), App.IncludeSubfolders)).ToList();

    public Task AddAsync(IReadOnlyList<PhotoSource> sources) =>
        AddAsync((project, progress, ct) => project.AddAsync(sources, progress, ct), quiet: false, isStep: true);

    /// <param name="quiet">Only report when there is something new.</param>
    public Task CheckForNewAsync(bool quiet = false) =>
        AddAsync((project, progress, ct) => project.CheckForNewAsync(progress, ct), quiet);

    /// <param name="isStep">The user chose what to add, so undo can take it out again.</param>
    private async Task AddAsync(Func<Project, IProgress<(int, int)>, CancellationToken, Task<AddResult>> add, bool quiet, bool isStep = false)
    {
        if (Project is not { } project || IsAdding || _working) return;
        bool isFirst = !_opened, wasEmpty = project.Images.Count == 0;
        _opened = true;
        IsAdding = true;
        if (!quiet) Message = null;
        _align.Cancel();
        bool comparing = _comparing;
        _compare.Cancel(); // Started again below, with the new photos included.
        var ct = Restart(ref _add);
        SetBusy(L.Scanning, 0, 0);
        AddResult result;
        try { result = await add(project, ProgressFor(L.Scanning, ct), ct); }
        catch (OperationCanceledException) { return; } // Another project was opened.
        if (ct.IsCancellationRequested) return;
        IsAdding = false;
        BusyText = null;
        UpdateWatcher();
        if (quiet && result.Added.Count == 0 && result.Replaced == 0 && result.UnavailableFolders.Count == 0 && !comparing && !isFirst)
        {
            ScheduleAlign(); // Nothing changed.
            return;
        }
        if (result.UnavailableFolders.Count > 0)
        {
            await project.RefreshMissingAsync(); // The folder may have moved.
            if (project != Project) return;
        }
        MarkDirty();
        if (wasEmpty) _history.Reset(Capture()); // A project starts with its first photos.
        else if (isStep) Record();
        else if (result.Replaced > 0) _history.Reset(Capture()); // The earlier steps are about photos that made way.
        else
        {
            if (result.Added.Count > 0) _history.Rewrite(s => s.With(result.Added, project.Batch));
            _history.Refresh(Capture());
        }
        HistoryChanged();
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
            Message = new(result.UnavailableFolders.Count > 0 ? MessageKind.Error : MessageKind.Info, string.Join(" ", parts),
                OffersRelink: project.Images.Exists(i => i.Missing));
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
        Record();
        RefreshReferenceItems();
        await CompareAsync();
    }

    public Task RemoveReferenceAsync(ImageItem? item)
    {
        if (item is null) Project!.References.Clear();
        else Project!.References.Remove(item);
        Record();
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
        if (Project is not { } project || IsAdding || _working) return;
        _compare.Cancel();
        _working = true;
        SetBusy(L.Comparing, 0, 0);
        await project.UnlockAsync();
        if (project != Project) return;
        _working = false;
        Record();
        _newFingerprints = true;
        await CompareAsync();
    }

    private async Task CompareAsync()
    {
        if (Project is not { } project) return;
        _align.Cancel(); // Started again by the rebuild below.
        var ct = Restart(ref _compare);
        _comparing = true;
        try
        {
            if (await project.CompareAsync(ProgressFor(L.Comparing, ct), ct) > 0) _newFingerprints = true;
        }
        catch (OperationCanceledException) { return; } // A newer comparison or another project took over.
        if (ct.IsCancellationRequested) return;
        _comparing = false;
        BusyText = null;
        _history.Refresh(Capture());
        Rebuild();
        MarkDirty();
    }

    public void SetManual(IEnumerable<ImageItem> items, ManualChoice choice)
    {
        foreach (var i in items) i.Manual = choice;
        Rebuild();
        MarkDirty();
        Record();
    }

    public void ClearManual() => SetManual(Project!.Images, ManualChoice.None);

    private void Rebuild()
    {
        Sequence = Project?.Sequence() ?? [];
        LeftOut = Project?.Rejected() ?? [];
        SequenceChanged?.Invoke();
        ScheduleAlign();
    }

    // ---- Auto-align ----

    private void ScheduleAlign()
    {
        _align.Cancel();
        _alignTimer.Stop();
        bool pending = Project?.Settings.AutoAlign == true && Aligner.NeedsWork(Sequence);
        if (pending) _alignTimer.Start();
        if (pending == IsAlignPending) return;
        IsAlignPending = pending;
        AlignChanged?.Invoke();
    }

    private async Task AlignAsync()
    {
        if (Project is not { } project || IsAdding || BusyText is not null) return; // Scheduled again when that is done.
        var ct = Restart(ref _align);
        var settings = project.Settings;
        var images = Sequence.OrderBy(i => i.GetDate(settings.DateSource).Date).ToList();
        SetBusy(L.Aligning, 0, 0);
        string? problem = null;
        try { await Aligner.AlignAsync(images, ProgressFor(L.Aligning, ct), ct); }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            problem = $"{L.AlignFailed} {e.Message}";
            foreach (var image in images) image.AlignChecked = true; // Do not try the same thing forever.
        }
        if (ct.IsCancellationRequested)
        {
            // Whatever took over shows its own progress, except when aligning was simply turned off.
            if (project == Project && !IsAdding && BusyText == L.Aligning) BusyText = null;
            return;
        }
        // The positions are relative to these photos only, so others have to be aligned when they join in.
        foreach (var image in project.Images.Except(images)) (image.AlignChecked, image.Pose) = (false, null);
        IsAlignPending = false;
        BusyText = null;
        MarkDirty();
        if (problem is not null) Message = new(MessageKind.Error, problem);
        AlignChanged?.Invoke();
    }

    /// <summary>Looks for missing photos in the folder they were moved to.</summary>
    public async Task RelinkAsync(string folder)
    {
        if (Project is not { } project || IsAdding || _working) return;
        Message = null;
        int found;
        _working = true;
        HistoryChanged();
        try { found = await project.RelinkAsync(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (project == Project) Message = new(MessageKind.Error, e.Message);
            return;
        }
        finally
        {
            if (project == Project)
            {
                _working = false;
                HistoryChanged();
            }
        }
        if (project != Project) return;
        if (found > 0)
        {
            _history.Reset(Capture()); // Earlier steps would bring back the old folders.
            HistoryChanged();
            _newFingerprints = true; // They are stored by path.
            MarkDirty();
            RefreshReferenceItems();
            UpdateWatcher();
            await CompareAsync();
        }
        int missing = project.Images.Count(i => i.Missing);
        var text = found == 0 ? L.RelinkNone : L.Format(L.RelinkDone, found);
        if (missing > 0) text += " " + L.Format(L.MissingPhotos, missing);
        Message = new(found == 0 ? MessageKind.Error : MessageKind.Success, text, OffersRelink: missing > 0);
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
