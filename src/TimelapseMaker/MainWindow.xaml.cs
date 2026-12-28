using System.ComponentModel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TimelapseMaker.Core;
using Windows.Graphics;

namespace TimelapseMaker;

/// <summary>A screen of the app. Pages are created when shown and detached when another one replaces them.</summary>
public interface IPage
{
    void Detach();
}

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private bool _closing;

    public MainWindow(AppSettings settings, string? folder)
    {
        _vm = new(settings, AppData.Projects);
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleStrip);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        double dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        int w = Math.Min((int)(1440 * dpi), area.Width), h = Math.Min((int)(900 * dpi), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)(960 * dpi);
            p.PreferredMinimumHeight = (int)(620 * dpi);
        }

        Updater = new(_vm, this);
        Updater.Changed += UpdateSidebar;
        Closed += (_, _) => IsClosed = true;
        ApplyTheme();
        UpdateSidebar();
        _vm.App.PropertyChanged += OnAppSettingChanged;
        _vm.ProjectChanged += UpdateSidebar;
        AppWindow.Closing += OnClosing;
        Sidebar.Loaded += OnLoaded;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            Sidebar.Loaded -= OnLoaded;
            Sidebar.SelectedItem = NewTab;
            if (folder is not null) StartProject([folder]);
            Rollback.Healthy(); // The window is on screen, so this version works.
            if (_vm.App.AutomaticUpdates && Updater.IsInstalled) _ = Updater.CheckAsync(manual: false);
        }
    }

    public Updater Updater { get; }
    public bool IsClosed { get; private set; }

    public bool IsFullScreen
    {
        get => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        set
        {
            AppWindow.SetPresenter(value ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Default);
            TitleStrip.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            Sidebar.IsPaneVisible = !value;
            if (FindContentGrid() is not { } frame) return;
            // The line and rounded corner around pages would show along the edge of the screen.
            _frameBorder ??= (frame.BorderThickness, frame.CornerRadius, frame.Margin);
            (frame.BorderThickness, frame.CornerRadius, frame.Margin) = value ? default : _frameBorder.Value;
        }
    }

    private (Thickness, CornerRadius, Thickness)? _frameBorder;

    /// <summary>The part of the sidebar control that surrounds the page.</summary>
    private Grid? FindContentGrid()
    {
        DependencyObject? element = PageHost;
        while (element is not null and not Grid { Name: "ContentGrid" }) element = VisualTreeHelper.GetParent(element);
        return element as Grid;
    }

    // ---- Navigation ----

    private void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args) => ShowSelectedPage();

    // Creating the page again is also what applies another language everywhere, including combo boxes and dates.
    private void ShowSelectedPage()
    {
        if (IsSelected(NewTab)) Show(new NewPage(_vm, this));
        else if (IsSelected(ProjectsTab)) Show(new ProjectsPage(_vm, this));
        else if (IsSelected(SettingsTab)) Show(new SettingsPage(_vm, this));
        else if (IsSelected(ProjectTab) && _vm.Project is not null) Show(new ProjectPage(_vm, this));
    }

    private bool IsSelected(NavigationViewItem tab) => ReferenceEquals(Sidebar.SelectedItem, tab);

    private void Show(UserControl page)
    {
        (PageHost.Content as IPage)?.Detach();
        PageHost.Content = page;
    }

    /// <summary>Shows the open project, also when the page of another project is showing now.</summary>
    public void ShowProject()
    {
        if (IsSelected(ProjectTab)) ShowSelectedPage();
        else Sidebar.SelectedItem = ProjectTab;
    }

    /// <summary>Shows the settings, also when one of their own pages is showing now.</summary>
    public void ShowSettings()
    {
        if (!IsSelected(SettingsTab)) Sidebar.SelectedItem = SettingsTab;
        else if (PageHost.Content is not SettingsPage) ShowSelectedPage();
    }

    public void ShowReleases(bool earlierVersions) => Show(new ReleasePage(_vm, this, earlierVersions));

    private void OnInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (ReferenceEquals(args.InvokedItemContainer, UpdateTab)) _ = Updater.RestartClickedAsync();
        else if (ReferenceEquals(args.InvokedItemContainer, SettingsTab)) ShowSettings(); // Back from the release notes.
    }

    public void ShowNew() => Sidebar.SelectedItem = NewTab;

    public void ShowDesigner() => Show(new DesignerPage(_vm, this));

    /// <summary>Starts a project with the chosen files and folders and shows it.</summary>
    public void StartProject(IEnumerable<string> paths)
    {
        var sources = _vm.SourcesFrom(paths);
        if (sources.Count == 0) return;
        _ = _vm.CreateProjectAsync(sources);
        ShowProject();
    }

    public async Task<bool> OpenProjectAsync(Guid id)
    {
        if (!await _vm.OpenProjectAsync(id)) return false;
        ShowProject();
        return true;
    }

    private void UpdateSidebar()
    {
        var L = _vm.L;
        SetTab(NewTab, L.NavNew);
        SetTab(ProjectsTab, L.NavProjects);
        SetTab(SettingsTab, L.NavSettings);
        SetTab(ProjectTab, _vm.Project?.Name ?? "");
        SetTab(UpdateTab, L.UpdateReady);
        ToolTipService.SetToolTip(UpdateTab, L.RestartNow);
        UpdateTab.Visibility = Updater.Ready is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateBadge.Visibility = Updater.HasUndownloaded ? Visibility.Visible : Visibility.Collapsed;
        ProjectTab.Visibility = ProjectSeparator.Visibility = _vm.Project is null ? Visibility.Collapsed : Visibility.Visible;

        static void SetTab(NavigationViewItem tab, string text)
        {
            tab.Content = text;
            AutomationProperties.SetName(tab, text);
            ToolTipService.SetToolTip(tab, text);
        }
    }

    // ---- App settings ----

    private void ApplyTheme()
    {
        Root.RequestedTheme = _vm.App.Theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        AppWindow.TitleBar.PreferredTheme = _vm.App.Theme switch
        {
            AppTheme.Light => TitleBarTheme.Light,
            AppTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    private void OnAppSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        AppData.SaveSettings(_vm.App);
        if (e.PropertyName == nameof(AppSettings.Theme)) ApplyTheme();
        if (e.PropertyName == nameof(AppSettings.Language))
            DispatcherQueue.TryEnqueue(() =>
            {
                _vm.Message = null; // It is in the previous language.
                UpdateSidebar();
                ShowSelectedPage();
            });
    }

    public void SaveAll()
    {
        _vm.Save();
        AppData.SaveSettings(_vm.App);
    }

    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        SaveAll();
        if (_closing || _vm.ExportTask.IsCompleted) return;
        // Stop a running export first, so that it can clean up its unfinished file.
        args.Cancel = true;
        _closing = true;
        _vm.CancelExport();
        await _vm.ExportTask;
        Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
