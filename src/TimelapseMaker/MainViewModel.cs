using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TimelapseMaker.Core;

namespace TimelapseMaker;

public enum MessageKind { Info, Success, Error }

/// <summary>State that outlives the page: opened folder, references, the resulting sequence and the export.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly HashSet<string> _excluded = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ImageItem> _references = [];
    private List<ImageItem> _images = [];
    private bool _scored;
    private CancellationTokenSource _scan = new(), _compare = new(), _export = new();

    public MainViewModel(TimelapseSettings settings)
    {
        Settings = settings;
        settings.PropertyChanged += OnSettingChanged;
    }

    public TimelapseSettings Settings { get; }
    public Strings L => Strings.For(Settings.Language);

    public string? FolderPath { get; private set; }
    public IReadOnlyList<ImageItem> Images => _images;
    public IReadOnlyList<ImageItem> Sequence { get; private set; } = [];
    public ObservableCollection<FrameItem> References { get; } = [];
    public int ExcludedCount => _excluded.Count;
    public Task ExportTask { get; private set; } = Task.CompletedTask;

    /// <summary>Text for work in progress, or null when idle.</summary>
    [ObservableProperty] public partial string? BusyText { get; private set; }
    [ObservableProperty] public partial double BusyProgress { get; private set; }

    /// <summary>The images or their order changed.</summary>
    public event Action? SequenceChanged;
    public event Action<MessageKind, string>? Message;

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TimelapseSettings.IncludeSubfolders):
                if (FolderPath is { } folder) _ = OpenFolderAsync(folder);
                break;
            case nameof(TimelapseSettings.MatchMode):
                if (_scored) Score();
                Rebuild();
                break;
            case nameof(TimelapseSettings.Order) or nameof(TimelapseSettings.DateSource)
                or nameof(TimelapseSettings.Thinning) or nameof(TimelapseSettings.SimilarityThreshold)
                or nameof(TimelapseSettings.FromDate) or nameof(TimelapseSettings.ToDate):
                Rebuild();
                break;
        }
    }

    public async Task OpenFolderAsync(string folder)
    {
        var ct = Restart(ref _scan);
        _compare.Cancel();
        SetBusy(L.Scanning, 0, 0);
        try
        {
            var progress = new Progress<(int Done, int Total)>(p => { if (!ct.IsCancellationRequested && BusyText is not null) SetBusy(L.Scanning, p.Done, p.Total); });
            var result = await ImageScanner.ScanAsync(folder, Settings.IncludeSubfolders, progress, ct);
            if (ct.IsCancellationRequested) return;
            BusyText = null;
            if (!string.Equals(folder, FolderPath, StringComparison.OrdinalIgnoreCase))
            {
                _excluded.Clear();
                Settings.FromDate = Settings.ToDate = null;
            }
            FolderPath = folder;
            _images = result.Images;
            _scored = false;
            Rebuild();
            if (_images.Count == 0) Message?.Invoke(MessageKind.Info, L.NoImagesInFolder);
            else if (result.Unreadable > 0) Message?.Invoke(MessageKind.Info, L.Format(L.Unreadable, result.Unreadable));
            await CompareAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            BusyText = null;
            Message?.Invoke(MessageKind.Error, $"{L.FolderFailed} {e.Message}");
        }
    }

    public async Task AddReferencesAsync(IEnumerable<string> paths)
    {
        bool failed = false;
        foreach (var path in paths)
        {
            if (_references.Any(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
            var item = _images.Find(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))
                ?? await ImageScanner.ReadAsync(path);
            if (item is null) failed = true;
            else _references.Add(item);
        }
        if (failed) Message?.Invoke(MessageKind.Error, L.ReferenceFailed);
        RefreshReferenceItems();
        await CompareAsync();
    }

    public Task RemoveReferenceAsync(ImageItem? item)
    {
        if (item is null) _references.Clear();
        else _references.Remove(item);
        RefreshReferenceItems();
        return CompareAsync();
    }

    public void RefreshReferenceItems()
    {
        References.Clear();
        foreach (var r in _references) References.Add(new FrameItem(r, L, Settings.DateSource));
    }

    private async Task CompareAsync()
    {
        var ct = Restart(ref _compare);
        if (_references.Count > 0 && _images.Count > 0)
        {
            SetBusy(L.Comparing, 0, 0);
            var progress = new Progress<(int Done, int Total)>(p => { if (!ct.IsCancellationRequested && BusyText is not null) SetBusy(L.Comparing, p.Done, p.Total); });
            try { await SimilarityScorer.EnsureFeaturesAsync([.. _references, .. _images], progress, ct); }
            catch (OperationCanceledException) { return; } // A newer scan or comparison took over.
            if (ct.IsCancellationRequested) return;
        }
        BusyText = null;
        Score();
        Rebuild();
    }

    private void Score()
    {
        SimilarityScorer.Score(_images, _references, Settings.MatchMode);
        _scored = _references.Count > 0;
    }

    public void Exclude(IEnumerable<ImageItem> items)
    {
        foreach (var i in items) _excluded.Add(i.Path);
        Rebuild();
    }

    public void RestoreExcluded()
    {
        _excluded.Clear();
        Rebuild();
    }

    private void Rebuild()
    {
        Sequence = SequenceBuilder.Build(_images, Settings, _scored, _excluded);
        SequenceChanged?.Invoke();
    }

    public void CancelExport() => _export.Cancel();

    /// <summary>Exports a snapshot of the current timelapse; returns the number of skipped images.</summary>
    public Task<int> ExportAsync(string path, IProgress<double> progress)
    {
        var ct = Restart(ref _export);
        var task = VideoExporter.ExportAsync(Sequence, Settings.Clone(), L.Culture, path, progress, ct);
        ExportTask = task.ContinueWith(_ => { }, TaskScheduler.Default); // Never faults; for waiting only.
        return task;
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
