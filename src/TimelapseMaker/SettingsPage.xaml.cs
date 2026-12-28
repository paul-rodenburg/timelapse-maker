using System.Diagnostics;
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
        Refresh();
        _prereleases = App.Prereleases;
        Loaded += OnLoaded;
    }

    public Strings L { get; }
    public AppSettings App => _vm.App;

    public void Detach()
    {
        Updater.Changed -= RefreshUpdates;
        Bindings.StopTracking();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Updater.Changed += RefreshUpdates;
        RefreshUpdates();
        // Something on the update card needs attention, and it is at the bottom.
        if (Updater.IsChecking || Updater.IsRestoring || Updater.Ready is not null || Updater.HasUndownloaded) UpdatesTitle.StartBringIntoView();
    }

    // ---- Updates ----

    private Updater Updater => _window.Updater;
    private bool _prereleases;

    private void RefreshUpdates()
    {
        VersionText.Text = Updater.VersionText;
        UpdateStatus.Text = Updater.Status ?? "";
        UpdateStatus.Visibility = Updater.Status is null ? Visibility.Collapsed : Visibility.Visible;
        CheckButton.IsEnabled = PrereleaseSwitch.IsEnabled = !Updater.IsChecking && !Updater.IsRestoring;
        ChooseButton.IsEnabled = !Updater.IsChecking;
        ChooseButton.Content = Updater.IsRestoring ? L.Cancel : L.ChooseVersion;
    }

    private void OnUpdateHeaderSize(object sender, SizeChangedEventArgs e)
    {
        if (UpdateActions is null) return;
        bool stacked = e.NewSize.Width < 550;
        Grid.SetRow(UpdateActions, stacked ? 1 : 0);
        Grid.SetColumn(UpdateActions, stacked ? 0 : 1);
        UpdateActions.Margin = new(0, stacked ? 12 : 0, 0, 0);
    }

    private void OnReleaseNotes(object sender, RoutedEventArgs e) => _window.ShowReleases(earlierVersions: false);
    private async void OnCheckUpdates(object sender, RoutedEventArgs e) => await Updater.CheckAsync(manual: true);

    private void OnPrereleases(object sender, RoutedEventArgs e)
    {
        if (PrereleaseSwitch.IsOn == _prereleases || !IsLoaded) return;
        App.Prereleases = _prereleases = PrereleaseSwitch.IsOn;
        Updater.ChangePrereleases();
    }

    private void OnChooseVersion(object sender, RoutedEventArgs e)
    {
        if (Updater.IsRestoring) Updater.CancelRestore();
        else _window.ShowReleases(earlierVersions: true);
    }

    private void OnGitHub(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(ReleaseSource.Repository) { UseShellExecute = true });

    // ---- Folders and defaults ----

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
