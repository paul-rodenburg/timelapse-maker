using Microsoft.Graphics.Canvas;

namespace TimelapseMaker.Core;

/// <summary>Decodes images ahead of time and keeps only the requested window in graphics memory.</summary>
public sealed class FrameCache(ICanvasResourceCreator device, int frameWidth, int frameHeight, TimelapseSettings settings) : IDisposable
{
    // Aligned photos are often drawn larger than the frame.
    private readonly double _detail = settings.AutoAlign ? 1.2 * settings.AlignZoom / 100 : 1;
    private readonly FitMode _fit = settings.FitMode;

    private sealed class Entry
    {
        public readonly CancellationTokenSource Cancel = new();
        public Task<CanvasBitmap?> Task = null!;
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _slots = new(Math.Clamp(Environment.ProcessorCount / 2, 2, 8));

    /// <summary>Starts loading the given images, most urgent first, and releases all others.</summary>
    public void SetWindow(IReadOnlyCollection<string> paths)
    {
        var wanted = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in _entries.Keys.Where(p => !wanted.Contains(p)).ToList())
        {
            Release(_entries[path]);
            _entries.Remove(path);
        }
        foreach (var path in paths)
            if (!_entries.ContainsKey(path))
            {
                var entry = new Entry();
                entry.Task = Task.Run(() => LoadAsync(path, entry.Cancel.Token));
                _entries.Add(path, entry);
            }
    }

    public Task<CanvasBitmap?> GetAsync(string path) => _entries[path].Task;

    public bool IsReady(string path) => _entries.TryGetValue(path, out var e) && e.Task.IsCompleted;

    /// <summary>The bitmap when it has been loaded successfully.</summary>
    public CanvasBitmap? TryGet(string path) =>
        _entries.TryGetValue(path, out var e) && e.Task.IsCompletedSuccessfully ? e.Task.Result : null;

    private async Task<CanvasBitmap?> LoadAsync(string path, CancellationToken ct)
    {
        await _slots.WaitAsync(ct);
        try { return await ImageLoader.LoadAsync(device, path, (int)(frameWidth * _detail), (int)(frameHeight * _detail), _fit); }
        finally { _slots.Release(); }
    }

    private static void Release(Entry entry)
    {
        entry.Cancel.Cancel();
        entry.Task.ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully) t.Result?.Dispose();
            else _ = t.Exception; // Observed: a cancelled or failed load of an image nobody needs anymore.
        }, TaskContinuationOptions.ExecuteSynchronously);
    }

    public void Dispose()
    {
        foreach (var entry in _entries.Values) Release(entry);
        _entries.Clear();
    }
}
