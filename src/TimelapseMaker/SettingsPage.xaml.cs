using System.Diagnostics;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>Settings of the app as a whole.</summary>
public sealed partial class SettingsPage : UserControl, IPage
{
    private readonly MainViewModel _vm;
    private readonly MainWindow _window;

    public SettingsPage(MainViewModel vm, MainWindow window)
    {
        (_vm, _window, L) = (vm, window, vm.L);
        Language = L.Culture.Name;
        InitializeComponent();
        foreach (var name in new[] { L.SystemLanguage, "English", "Nederlands" }) LanguageBox.Items.Add(name);
        LanguageBox.SelectedIndex = (int)App.Language;
        LanguageBox.SelectionChanged += (_, _) => App.Language = (AppLanguage)LanguageBox.SelectedIndex;
        foreach (var name in L.Themes) ThemeBox.Items.Add(name);
        ThemeBox.SelectedIndex = (int)App.Theme;
        ThemeBox.SelectionChanged += (_, _) => App.Theme = (AppTheme)ThemeBox.SelectedIndex;
        StorageText.Text = vm.Store.Root;
        VersionText.Text = L.Format(L.Version, Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));
        Refresh();
    }

    public Strings L { get; }
    public AppSettings App => _vm.App;

    public void Detach() => Bindings.StopTracking();

    private void Refresh()
    {
        ExportFolderText.Text = App.ExportFolder ?? L.ExportFolderDefault;
        ResetExportButton.Visibility = App.ExportFolder is null ? Visibility.Collapsed : Visibility.Visible;
        ResetDefaultsButton.IsEnabled = App.Defaults.ToJson() != new TimelapseSettings().ToJson();
    }

    private void OnResetDefaults(object sender, RoutedEventArgs e)
    {
        App.Defaults = new();
        AppData.SaveSettings(App);
        Refresh();
    }

    private async void OnChangeExportFolder(object sender, RoutedEventArgs e)
    {
        if (await Pickers.FolderAsync(_window.AppWindow.Id, PickerLocationId.VideosLibrary) is { } folder) App.ExportFolder = folder;
        Refresh();
    }

    private void OnResetExportFolder(object sender, RoutedEventArgs e)
    {
        App.ExportFolder = null;
        Refresh();
    }

    private void OnOpenStorage(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_vm.Store.Root);
        Process.Start(new ProcessStartInfo(_vm.Store.Root) { UseShellExecute = true });
    }
}
