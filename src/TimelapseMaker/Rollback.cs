using System.Runtime.InteropServices;
using TimelapseMaker.Core;
using Velopack;

namespace TimelapseMaker;

/// <summary>Offers the previous version when an update repeatedly fails to start.</summary>
internal static class Rollback
{
    private static readonly string RecordFile = Path.Combine(AppData.Folder, "launch.json");
    private static LaunchRecord? _launch;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint window, string text, string caption, uint type);

    /// <summary>Runs before any window, because a broken update may never show one.</summary>
    public static void CheckLaunch(AppSettings settings)
    {
        const uint yesNo = 0x4, warning = 0x30, yes = 6;
        const string title = "Timelapse Maker";
        var L = Strings.For(settings.Language);
        try
        {
            var updates = new UpdateManager(new ReleaseSource(prereleases: false));
            if (!updates.IsInstalled || updates.CurrentVersion is not { } current) return;
            _launch = LaunchRecord.Begin(RecordFile, $"{current.Major}.{current.Minor}.{current.Patch}");
            if (!_launch.OfferRollback) return;
            if (MessageBox(0, L.Format(L.StartFailed, ReleaseNotes.DisplayVersion(_launch.Version)), title, yesNo | warning) != yes)
            {
                Healthy();
                return;
            }
            var previous = Task.Run(async () =>
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
                foreach (var release in await ReleaseCatalog.ListAsync(timeout.Token))
                {
                    if (!release.Installable || release.Prerelease || release.Version >= current) continue;
                    if (await ReleaseCatalog.FindAsync(release, timeout.Token) is not { } found) continue;
                    await found.Manager.DownloadUpdatesAsync(found.Update, null, timeout.Token);
                    return ((UpdateManager Manager, UpdateInfo Update)?)found;
                }
                return null;
            }).GetAwaiter().GetResult();
            if (previous is not { } result)
            {
                MessageBox(0, L.RollbackNone, title, warning);
                return;
            }
            settings.AutomaticUpdates = false;
            AppData.SaveSettings(settings);
            result.Manager.ApplyUpdatesAndRestart(result.Update.TargetFullRelease);
        }
        catch (Exception e)
        {
            if (_launch?.OfferRollback == true) MessageBox(0, $"{L.RollbackFailed}\n{e.Message}", title, warning);
        }
    }

    /// <summary>The app is running well.</summary>
    public static void Healthy() => _launch?.Healthy(RecordFile);
}
