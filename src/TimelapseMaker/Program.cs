using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace TimelapseMaker;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        VelopackApp.Build().Run(); // Handles the installer's own calls, such as creating shortcuts.
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }
}
