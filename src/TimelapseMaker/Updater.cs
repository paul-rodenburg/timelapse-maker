using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TimelapseMaker.Core;
using Velopack;
using Velopack.Sources;

namespace TimelapseMaker;

/// <summary>Checks GitHub for updates, downloads them and restarts. Works the same as in Google Drive Extractor.</summary>
public sealed partial class Updater : ObservableObject
{
    private readonly MainViewModel _vm;
    private readonly MainWindow _window;
    private readonly DispatcherQueue _queue = DispatcherQueue.GetForCurrentThread();
    private UpdateManager _manager;
    private Func<Strings, string>? _status; // A function, so that the status follows a change of language.
    private DateTime? _lastCheck;
    private bool _checking, _available;
    private CancellationTokenSource? _restoring;

    public Updater(MainViewModel vm, MainWindow window)
    {
        (_vm, _window) = (vm, window);
        _manager = CreateManager();
        if (_manager.IsInstalled) Ready = _manager.UpdatePendingRestart;
    }

    private UpdateManager CreateManager() => new(CreateSource(_vm.App.Prereleases));

    /// <summary>GitHub, or a local folder with a release while testing.</summary>
    public static IUpdateSource CreateSource(bool prereleases) =>
        AppData.TestReleases is { } folder ? new SimpleFileSource(new DirectoryInfo(folder)) : new ReleaseSource(prereleases);

    private Strings L => _vm.L;

    /// <summary>Raised when anything on the update card or in the sidebar changed.</summary>
    public event Action? Changed;

    public bool IsInstalled => _manager.IsInstalled;
    public SemanticVersion Current => _manager.CurrentVersion ?? SemanticVersion.Parse(AppData.Version);
    public string CurrentText => ReleaseNotes.DisplayVersion(Current.ToString());
    public string VersionText => L.Format(L.Version, CurrentText) + (_manager.IsInstalled && !_manager.IsPortable ? $" · {L.Installed}" : "");
    public string? Status => _status is null ? null : _status(L) + (_lastCheck is { } time ? " " + L.Format(L.Checked, time.ToString("g", L.Culture)) : "");

    /// <summary>A downloaded update that installs with the next start.</summary>
    public VelopackAsset? Ready { get; private set; }
    public bool HasUndownloaded => _available && Ready is null;
    public bool IsChecking => _checking;
    public bool IsRestoring => _restoring is not null;

    private bool CanRestart => !_vm.IsAdding && _vm.ExportTask.IsCompleted;
    private bool CanPrompt => CanRestart && !_window.IsClosed && !_window.IsFullScreen && _window.Content.XamlRoot is { } root
        && !VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(p => p.Child is ContentDialog);

    private void Show(Func<Strings, string>? status)
    {
        _status = status;
        Changed?.Invoke();
    }

    public void ChangePrereleases()
    {
        _manager = CreateManager();
        (Ready, _available) = (null, false);
        Show(null);
    }

    /// <param name="manual">The user asked for it, so ask before downloading and explain problems.</param>
    public async Task CheckAsync(bool manual)
    {
        if (_checking || IsRestoring || _window.IsClosed) return;
        if (!IsInstalled)
        {
            if (manual) Show(l => l.InstallHint);
            return;
        }
        _checking = true;
        Show(l => l.CheckingUpdates);
        bool downloading = false;
        try
        {
            var update = await _manager.CheckForUpdatesAsync();
            if (_window.IsClosed) return;
            _lastCheck = DateTime.Now;
            _available = update is not null;
            if (update is null)
            {
                Ready = null;
                Show(l => l.UpToDate);
                return;
            }
            var asset = update.TargetFullRelease;
            if (Ready?.Version != asset.Version) Ready = null;
            var version = ReleaseNotes.DisplayVersion(asset.Version.ToString());
            Show(l => l.Format(l.UpdateAvailable, version));
            if (manual && (!CanPrompt || !await AskAsync(L.Format(L.UpdateTo, version), NotesView(asset.NotesMarkdown), L.DownloadUpdate, L.Later))) return;

            downloading = true;
            await _manager.DownloadUpdatesAsync(update, percent => _queue.TryEnqueue(() =>
            {
                if (downloading && !_window.IsClosed) Show(l => l.Format(l.DownloadingUpdate, (percent / 100d).ToString("P0", l.Culture)));
            }));
            downloading = false;
            if (_window.IsClosed) return;
            Ready = asset;
            Show(l => l.UpdateDownloaded);
            // The sidebar keeps the update within reach. It also installs with the next start.
            await OfferRestartAsync();
        }
        catch (Exception e)
        {
            if (_window.IsClosed) return;
            System.Diagnostics.Debug.WriteLine(e);
            Show(l => l.UpdateFailed);
            if (manual && CanPrompt)
                await AskAsync(L.Updates, Text(e is NoReleasesException ? L.NoReleases : downloading ? L.DownloadFailed : L.CheckFailed), null, L.Close);
        }
        finally
        {
            downloading = _checking = false;
            Changed?.Invoke();
        }
    }

    private async Task OfferRestartAsync()
    {
        if (Ready is not { } asset || !CanPrompt) return;
        if (!await AskAsync(L.Format(L.UpdateReadyTitle, ReleaseNotes.DisplayVersion(asset.Version.ToString())),
            NotesView(asset.NotesMarkdown), L.RestartNow, L.Later) || !CanRestart) return;
        Restart(_manager, asset);
    }

    /// <summary>The user chose the ready update in the sidebar.</summary>
    public async Task RestartClickedAsync()
    {
        if (!CanRestart || _checking || IsRestoring)
        {
            _window.ShowSettings();
            if (!CanRestart) Show(l => l.FinishFirst);
            return;
        }
        try { await OfferRestartAsync(); }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine(e);
            Show(l => l.UpdateFailed);
        }
    }

    private void Restart(UpdateManager manager, VelopackAsset asset)
    {
        _window.SaveAll();
        Rollback.Healthy();
        manager.ApplyUpdatesAndRestart(asset);
    }

    // ---- Earlier versions ----

    public bool CanInstall(PublishedVersion version) => IsInstalled && version.Installable;

    public async Task<PublishedVersion[]> ListEarlierAsync()
    {
        var all = AppData.TestReleases is { } folder
            ? await ReleaseCatalog.ListAsync(_ => File.ReadAllTextAsync(Path.Combine(folder, "github.json")))
            : await ReleaseCatalog.ListAsync(CancellationToken.None);
        return all.Where(v => v.Version < Current).ToArray();
    }

    public void CancelRestore() => _restoring?.Cancel();

    public async Task RestoreAsync(PublishedVersion version)
    {
        if (_checking || IsRestoring || _window.IsClosed) return;
        // The update card shows the progress and can cancel the download.
        _window.ShowSettings();
        using var source = new CancellationTokenSource();
        var ct = source.Token;
        _restoring = source;
        Show(l => l.CheckingUpdates);
        try
        {
            if (await ReleaseCatalog.FindAsync(version, ct) is not var (manager, update)) throw new InvalidDataException(version.Tag);
            await manager.DownloadUpdatesAsync(update, percent => _queue.TryEnqueue(() =>
            {
                if (_restoring == source && !ct.IsCancellationRequested)
                    Show(l => l.Format(l.DownloadingUpdate, (percent / 100d).ToString("P0", l.Culture)));
            }), ct);
            ct.ThrowIfCancellationRequested();
            var name = ReleaseNotes.DisplayVersion(version.Version.ToString());
            Show(l => l.Format(l.VersionReady, name));
            // Choosing the version again uses the package that is here now.
            if (!CanPrompt || !await AskAsync(L.Format(L.VersionReady, name), Text(L.RestoreHint), L.RestartNow, L.Cancel) || !CanRestart) return;
            // Otherwise the restored version would update itself straight away.
            _vm.App.AutomaticUpdates = false;
            Restart(manager, update.TargetFullRelease);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { Show(l => l.Stopped); }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine(e);
            if (!_window.IsClosed) Show(l => l.VersionFailed);
        }
        finally
        {
            _restoring = null;
            Changed?.Invoke();
        }
    }

    // ---- Dialogs ----

    private async Task<bool> AskAsync(string title, UIElement content, string? action, string close)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = _window.Content.XamlRoot,
            RequestedTheme = ((FrameworkElement)_window.Content).ActualTheme,
            Title = title,
            Content = content,
            PrimaryButtonText = action ?? "",
            CloseButtonText = close,
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private ScrollViewer NotesView(string? markdown) => new() { Content = Notes(markdown, L), MaxHeight = 440 };

    public static FrameworkElement Notes(string? markdown, Strings L)
    {
        if (string.IsNullOrWhiteSpace(markdown)) markdown = L.NoReleaseNotes;
        FrameworkElement content;
        try { content = MarkdownView.Render(markdown); }
        catch (Exception) { content = Text(markdown); } // Notes come from the internet; show them plainly instead.
        content.MaxWidth = 720;
        content.HorizontalAlignment = HorizontalAlignment.Left;
        return content;
    }
}
