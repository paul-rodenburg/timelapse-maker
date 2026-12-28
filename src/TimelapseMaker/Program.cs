using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace TimelapseMaker;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var settings = AppData.LoadSettings();
        // Handles the installer's own calls, such as creating shortcuts, and installs a downloaded update.
        VelopackApp.Build().SetAutoApplyOnStartup(settings.AutomaticUpdates).Run();
        Rollback.CheckLaunch(settings);
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(settings);
        });
    }
}
