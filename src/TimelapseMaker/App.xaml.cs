using Microsoft.UI.Xaml;
using Microsoft.Windows.Globalization;
using TimelapseMaker.Core;

namespace TimelapseMaker;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        UnhandledException += (_, e) => AppData.LogError(e.Exception);
        var settings = AppData.LoadSettings();
        // Texts inside standard controls, such as the color picker, follow this; it only works before the first window.
        ApplicationLanguages.PrimaryLanguageOverride = Strings.For(settings.Language).Culture.Name;
        Settings = settings;
        InitializeComponent();
    }

    private AppSettings Settings { get; }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // An optional folder argument starts a new timelapse with that folder.
        var folder = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(Directory.Exists);
        _window = new MainWindow(Settings, folder);
        _window.Activate();
    }
}
