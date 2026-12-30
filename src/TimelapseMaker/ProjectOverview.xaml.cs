using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TimelapseMaker.Core;
using Windows.System;

namespace TimelapseMaker;

public sealed class TimelineRow(Project project, ProjectTimeline timeline, Strings l)
{
    public ProjectTimeline Timeline { get; } = timeline;
    public string Name { get; } = project.Title(timeline, l);
    public string Detail { get; } = l.Format(l.ProjectCount, timeline.Sequence().Count, timeline.Images.Count);
    public FrameItem Cover { get; } = new(new ImageItem { Path = timeline.Cover ?? "" }, l, DateSource.Auto);
    public string OpenText { get; } = l.Open;
}

public sealed partial class ProjectOverview : UserControl, IPage
{
    private readonly MainViewModel _vm;
    private readonly MainWindow _window;
    private bool _updating = true;
    public Strings L { get; }

    public ProjectOverview(MainViewModel vm, MainWindow window)
    {
        (_vm, _window, L) = (vm, window, vm.L);
        Language = L.Culture.Name;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Watch.ItemsSource = L.WatchOptions;
        Minimum.Minimum = Grouping.LeastMinimum;
        Minimum.Maximum = Grouping.MostMinimum;
        _vm.ProjectChanged += Refresh;
        _vm.SequenceChanged += Refresh;
        _vm.PropertyChanged += OnChanged;
        Refresh();
    }

    public void Detach()
    {
        Loaded -= OnLoaded;
        _vm.ProjectChanged -= Refresh;
        _vm.SequenceChanged -= Refresh;
        _vm.PropertyChanged -= OnChanged;
        Bindings.StopTracking();
    }

    private void Refresh()
    {
        if (_vm.Project is not { } project) return;
        _updating = true;
        TitleText.Text = project.Name;
        Watch.SelectedIndex = project.WatchFolders switch { true => 1, false => 2, null => 0 };
        Minimum.Visibility = MinimumLabel.Visibility = project.Automatic is null ? Visibility.Collapsed : Visibility.Visible;
        if (project.Automatic is { } search) Minimum.Value = search.Minimum;
        ScanButton.Visibility = project.AllSources.Any(s => s.IsFolder) ? Visibility.Visible : Visibility.Collapsed;
        var selected = Rows.SelectedItems.Cast<TimelineRow>().Select(r => r.Timeline).ToHashSet();
        var rows = project.Timelines.ConvertAll(t => new TimelineRow(project, t, L));
        Rows.SelectionMode = rows.Count > 1 ? ListViewSelectionMode.Multiple : ListViewSelectionMode.None;
        Rows.ItemsSource = rows;
        if (rows.Count > 1)
            foreach (var row in rows.Where(r => selected.Contains(r.Timeline))) Rows.SelectedItems.Add(row);
        _updating = false;
        OnChanged(null, new(null));
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        Saved.Show(_vm.SaveState, L);
        UndoButton.IsEnabled = _vm.CanUndo;
        RedoButton.IsEnabled = _vm.CanRedo;
        MergeButton.IsEnabled = _vm.CanMerge;
        Watch.IsEnabled = Minimum.IsEnabled = AddButton.IsEnabled = ScanButton.IsEnabled = _vm.CanEditProject;
        Status.Text = _vm.BusyText ?? _vm.Message?.Text ?? "";
        Status.Visibility = Status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnWatch(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating) _vm.SetWatchFolders(Watch.SelectedIndex switch { 1 => true, 2 => false, _ => null });
    }

    private void OnMinimum(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_updating || _vm.Project?.Automatic is not { } search) return;
        if (double.IsFinite(args.NewValue)) _vm.SetMinimum((int)Math.Round(args.NewValue));
        if (sender.Value != search.Minimum) sender.Value = search.Minimum;
    }

    private async void OnMerge(object sender, RoutedEventArgs e)
    {
        if (_vm.Project is not { } project) return;
        var selected = Rows.SelectedItems.Cast<TimelineRow>().Select(r => r.Timeline).ToList();
        await _window.MergeAsync(project.Timelines.Find(selected.Contains) ?? project.Current, selected);
    }

    private async void OnRename(object sender, RoutedEventArgs e)
    {
        if (_vm.Project is { } project && await RenameDialog.AskAsync(XamlRoot, L, project.Name) is { } name) _vm.Rename(name);
    }

    private void OnOpen(object sender, RoutedEventArgs e) => _window.OpenTimeline(((TimelineRow)((Button)sender).Tag).Timeline);
    private void OnUndo(object sender, RoutedEventArgs e) => _vm.Undo();
    private void OnRedo(object sender, RoutedEventArgs e) => _vm.Redo();
    private async void OnScan(object sender, RoutedEventArgs e) => await _vm.CheckForNewAsync();
    private async void OnPhotos(object sender, RoutedEventArgs e) => await _window.AddTimelinesAsync(await Pickers.ImagesAsync(_window.AppWindow.Id));

    private async void OnFolder(object sender, RoutedEventArgs e)
    {
        if (await Pickers.FolderAsync(_window.AppWindow.Id) is { } folder) await _window.AddTimelinesAsync([folder]);
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.F2) OnRename(sender, e);
        else if (Shortcuts.UndoKey(e.Key) is { } undo && !Shortcuts.IsTyping(XamlRoot))
        {
            if (undo) _vm.Undo();
            else _vm.Redo();
        }
        else return;
        e.Handled = true;
    }
}
