using Microsoft.UI.Xaml;

namespace TimelapseMaker;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => SettingsStore.LogError(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // An optional folder argument opens that folder right away.
        var folder = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(Directory.Exists);
        _window = new MainWindow(folder);
        _window.Activate();
    }
}
