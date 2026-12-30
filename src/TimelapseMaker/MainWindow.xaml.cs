using System.ComponentModel;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;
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
    private readonly Dictionary<ProjectTimeline, NavigationViewItem> _timelineRows = [];
    private readonly HashSet<ProjectTimeline> _selection = [];
    private ProjectTimeline? _dragging;
    private const string TimelineFormat = "TimelapseMaker.Timeline";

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
        _vm.TimelineChanged += OnTimelineChanged;
        AppWindow.Closing += OnClosing;
        Sidebar.Loaded += OnLoaded;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            Sidebar.Loaded -= OnLoaded;
            Sidebar.SelectedItem = NewTab;
            if (folder is not null) _ = StartProjectAsync([folder]);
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

    private void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is null) return;
        _selection.Clear();
        HighlightTimelines();
        ShowSelectedPage();
    }

    // Creating the page again is also what applies another language everywhere, including combo boxes and dates.
    private void ShowSelectedPage()
    {
        if (IsSelected(NewTab)) Show(new NewPage(_vm, this));
        else if (IsSelected(ProjectsTab)) Show(new ProjectsPage(_vm, this));
        else if (IsSelected(SettingsTab)) Show(new SettingsPage(_vm, this));
        else if (IsSelected(ProjectTab) && _vm.Project is not null) Show(new ProjectOverview(_vm, this));
        else if (Sidebar.SelectedItem is null && _vm.Project is not null) ShowProject();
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
        Sidebar.SelectedItem = null;
        _selection.Clear();
        if (_vm.Timeline is { } current) _selection.Add(current);
        HighlightTimelines();
        Show(new ProjectPage(_vm, this));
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
        if (args.InvokedItemContainer is NavigationViewItem { Tag: ProjectTimeline timeline })
        {
            if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
            {
                if (!_selection.Add(timeline)) _selection.Remove(timeline);
                HighlightTimelines();
            }
            else OpenTimeline(timeline);
        }
        else if (ReferenceEquals(args.InvokedItemContainer, UpdateTab)) _ = Updater.RestartClickedAsync();
        else if (ReferenceEquals(args.InvokedItemContainer, SettingsTab)) ShowSettings(); // Back from the release notes.
    }

    public void ShowNew() => Sidebar.SelectedItem = NewTab;

    public void ShowDesigner() => Show(new DesignerPage(_vm, this));

    /// <summary>Starts a project with the chosen files and folders and shows it. First the user says how to choose the photos.</summary>
    public async Task StartProjectAsync(IEnumerable<string> paths)
    {
        var sources = _vm.SourcesFrom(paths);
        if (sources.Count == 0 || await ModeDialog.AskAsync(Root.XamlRoot, _vm) is not { } mode) return;
        _ = _vm.CreateProjectAsync(sources, mode.Minimum);
        ShowProject();
    }

    /// <summary>Makes timelines of the chosen files and folders in the open project.</summary>
    public async Task AddTimelinesAsync(IEnumerable<string> paths)
    {
        var project = _vm.Project;
        var sources = _vm.SourcesFrom(paths);
        if (sources.Count == 0 || await ModeDialog.AskAsync(Root.XamlRoot, _vm) is not { } mode || _vm.Project != project) return;
        await _vm.AddTimelinesAsync(sources, mode.Minimum);
    }

    // The page belongs to one timeline, so another one gets a new page. The text designer finishes with the one it has.
    private void OnTimelineChanged()
    {
        if (PageHost.Content is not ProjectPage) return;
        if (IsFullScreen) IsFullScreen = false;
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

        UpdateTimelineRows();

        static void SetTab(NavigationViewItem tab, string text)
        {
            tab.Content = text;
            AutomationProperties.SetName(tab, text);
            ToolTipService.SetToolTip(tab, text);
        }
    }

    public void OpenTimeline(ProjectTimeline timeline)
    {
        if (_vm.Project is not { } project || !project.Timelines.Contains(timeline)) return;
        bool alreadyOpen = PageHost.Content is ProjectPage && project.Current != timeline;
        _vm.ShowTimeline(timeline); // OnTimelineChanged replaces an open editor.
        if (!alreadyOpen) ShowProject();
    }

    public async Task MergeAsync(ProjectTimeline destination, IEnumerable<ProjectTimeline> others)
    {
        if (PageHost.Content is DesignerPage) return;
        var plan = await MergeDialog.AskAsync(Root.XamlRoot, _vm, destination, others);
        if (plan is not null && _vm.Merge(plan) && PageHost.Content is not ProjectPage) ShowProject();
    }

    private void UpdateTimelineRows()
    {
        var project = _vm.Project;
        var timelines = project?.Timelines ?? [];
        // Keep the same rows during renames and Ctrl-clicks, including when a flyout is open.
        if (!_timelineRows.Keys.SequenceEqual(timelines))
        {
            foreach (var row in _timelineRows.Values) Sidebar.MenuItems.Remove(row);
            _timelineRows.Clear();
            _selection.IntersectWith(timelines);
            foreach (var timeline in timelines)
            {
                var row = TimelineRow(timeline);
                _timelineRows.Add(timeline, row);
                Sidebar.MenuItems.Add(row);
            }
        }
        foreach (var (timeline, row) in _timelineRows)
        {
            var title = project!.Title(timeline, _vm.L);
            row.Content = title;
            AutomationProperties.SetName(row, title);
            ToolTipService.SetToolTip(row, title);
        }
        HighlightTimelines();
    }

    private void HighlightTimelines()
    {
        foreach (var (timeline, row) in _timelineRows)
        {
            bool selected = _selection.Contains(timeline);
            row.Icon = new FontIcon { Glyph = selected ? "\\uE73E" : "\\uE8B2", FontSize = 14 };
            row.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        }
    }

    private NavigationViewItem TimelineRow(ProjectTimeline timeline)
    {
        // NavigationView itself is single-select. Handle timeline selection independently of the page tabs.
        var row = new NavigationViewItem
        {
            Tag = timeline, SelectsOnInvoked = false, CanDrag = true, AllowDrop = true,
            Margin = new(12, 0, 0, 0),
        };
        var menu = new MenuFlyout();
        var merge = new MenuFlyoutItem();
        menu.Items.Add(merge);
        menu.Opening += (_, _) =>
        {
            merge.Text = _selection.Contains(timeline) && _selection.Count > 1 ? _vm.L.MergeTimelines + "…" : _vm.L.MergeWith;
            merge.IsEnabled = _vm.CanMerge && PageHost.Content is not DesignerPage;
        };
        merge.Click += async (_, _) => await MergeAsync(timeline, _selection.Contains(timeline) ? _selection : []);
        row.ContextFlyout = menu;
        row.DragStarting += (_, e) =>
        {
            if (!_vm.CanMerge || PageHost.Content is DesignerPage) { e.Cancel = true; return; }
            _dragging = timeline;
            e.Data.SetData(TimelineFormat, TimelineFormat);
            e.AllowedOperations = DataPackageOperation.Move;
        };
        row.DropCompleted += (_, _) => _dragging = null;
        row.DragOver += (_, e) =>
        {
            if (_dragging is null || _dragging == timeline || !e.DataView.Contains(TimelineFormat) || !_vm.CanMerge) return;
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = _vm.L.MergeTimelines;
            e.Handled = true;
        };
        row.Drop += (_, e) =>
        {
            if (_dragging is not { } source || source == timeline || !e.DataView.Contains(TimelineFormat)) return;
            e.Handled = true;
            DispatcherQueue.TryEnqueue(() => _ = MergeAsync(timeline, [source]));
        };
        return row;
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
