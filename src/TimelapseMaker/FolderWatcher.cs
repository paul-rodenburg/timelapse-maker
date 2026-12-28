using Microsoft.UI.Dispatching;
using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>Reports new photos in the folders of a project, once they have been copied completely.</summary>
public sealed partial class FolderWatcher : IDisposable
{
    private readonly DispatcherQueue _queue = DispatcherQueue.GetForCurrentThread();
    private readonly DispatcherQueueTimer _quiet;
    private readonly List<FileSystemWatcher> _watchers = [];
    private string _watched = "";

    public FolderWatcher(Action found)
    {
        // Copying raises events all the time, so a pause means that it is done.
        _quiet = _queue.CreateTimer();
        _quiet.Interval = TimeSpan.FromSeconds(3);
        _quiet.IsRepeating = false;
        _quiet.Tick += (_, _) => found();
    }

    /// <summary>Watches exactly these folders from now on.</summary>
    public void Watch(IEnumerable<PhotoSource> sources)
    {
        var folders = sources.Where(s => s.IsFolder).ToList();
        var key = string.Join('|', folders);
        if (key == _watched) return;
        Dispose();
        _watched = key;
        foreach (var folder in folders)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new(folder.Path)
                {
                    IncludeSubdirectories = folder.IncludeSubfolders,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    InternalBufferSize = 65536,
                };
                watcher.Created += OnChange;
                watcher.Changed += OnChange;
                watcher.Renamed += OnChange;
                watcher.Error += (_, _) => Restart(); // Too much happened at once, or the drive is gone.
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                watcher?.Dispose(); // The folder is not available right now.
            }
        }
    }

    private void OnChange(object sender, FileSystemEventArgs e)
    {
        // A folder that is moved in as a whole raises a single event, for the folder itself.
        if (ImageScanner.IsImage(e.FullPath) || (e.ChangeType != WatcherChangeTypes.Changed && !Path.HasExtension(e.FullPath))) Restart();
    }

    /// <summary>Waits for a quiet moment again.</summary>
    public void Restart() => _queue.TryEnqueue(() => { if (_watched != "") _quiet.Start(); });

    public void Dispose()
    {
        _watched = "";
        _quiet.Stop();
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
    }
}
