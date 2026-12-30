using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>A project as shown in the list.</summary>
public sealed class ProjectRow(ProjectSummary summary, Strings L)
{
    public Guid Id { get; } = summary.Id;
    public string Name { get; } = summary.Name;
    public FrameItem Cover { get; } = new(new ImageItem { Path = summary.Cover ?? "" }, L, DateSource.Auto);
    public string Detail { get; } = (summary.Timelines > 1 ? L.Format(L.TimelineCount, summary.Timelines) + " · " : "")
        + L.Format(L.ProjectCount, summary.Selected, summary.Total)
        + (summary is { From: { } from, To: { } to } ? $" · {from.ToString("d MMM yyyy", L.Culture)} – {to.ToString("d MMM yyyy", L.Culture)}" : "");
    public string Used { get; } = L.Format(L.LastOpened, summary.Modified.ToString("g", L.Culture));
    public string MoreText { get; } = L.MoreActions;
    public string OpenText { get; } = L.Open;
    public string RenameText { get; } = L.Rename;
    public string DuplicateText { get; } = L.Duplicate;
    public string BackupText { get; } = L.Backup;
    public string DeleteText { get; } = L.Delete;
}

/// <summary>All saved projects.</summary>
public sealed partial class ProjectsPage : UserControl, IPage
{
    private readonly MainViewModel _vm;
    private readonly MainWindow _window;

    public ProjectsPage(MainViewModel vm, MainWindow window)
    {
        (_vm, _window, L) = (vm, window, vm.L);
        Language = L.Culture.Name;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public Strings L { get; }

    public void Detach() => Bindings.StopTracking();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _vm.Save(); // So that the open project is up to date in the list.
        var (projects, damaged) = await Task.Run(_vm.Store.List);
        List.ItemsSource = projects.ConvertAll(p => new ProjectRow(p, L));
        EmptyText.Visibility = projects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (damaged > 0) ShowError(L.Format(L.ProjectsDamaged, damaged));
    }

    private void ShowError(string text) => ShowMessage(text, InfoBarSeverity.Error);

    private void ShowMessage(string text, InfoBarSeverity severity)
    {
        MessageBar.Severity = severity;
        MessageBar.Message = text;
        MessageBar.IsOpen = true;
    }

    private void OnNew(object sender, RoutedEventArgs e) => _window.ShowNew();

    private static ProjectRow RowOf(object sender) => (ProjectRow)((FrameworkElement)sender).Tag;

    private void OnOpen(object sender, ItemClickEventArgs e) => _ = OpenAsync((ProjectRow)e.ClickedItem);
    private void OnOpenMenu(object sender, RoutedEventArgs e) => _ = OpenAsync(RowOf(sender));

    private async Task OpenAsync(ProjectRow row)
    {
        if (!await _window.OpenProjectAsync(row.Id)) ShowError(L.ProjectDamaged);
    }

    private async void OnRename(object sender, RoutedEventArgs e)
    {
        var row = RowOf(sender);
        if (await RenameDialog.AskAsync(XamlRoot, L, row.Name) is not { } name) return;
        if (_vm.Project?.Id == row.Id) _vm.Rename(name);
        else if (!await ChangeAsync(() =>
        {
            var project = _vm.Store.Load(row.Id);
            project.Name = name;
            _vm.Store.Save(project, fingerprints: false);
        })) return;
        await RefreshAsync();
    }

    private async void OnDuplicate(object sender, RoutedEventArgs e)
    {
        var row = RowOf(sender);
        try
        {
            var copy = await _vm.DuplicateAsync(row.Id, row.Name);
            if (!await _window.OpenProjectAsync(copy)) ShowError(L.ProjectDamaged);
        }
        catch (JsonException) { ShowError(L.ProjectDamaged); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError($"{L.SaveFailed} {ex.Message}"); }
    }

    private async void OnBackup(object sender, RoutedEventArgs e)
    {
        var row = RowOf(sender);
        Project project;
        try { project = _vm.Project?.Id == row.Id ? _vm.Project : await Task.Run(() => _vm.Store.Load(row.Id)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ShowError(L.ProjectDamaged);
            return;
        }
        if (await BackupActions.SaveAsync(project, _window, this, L) is { } message)
            ShowMessage(message.Text, message.Kind == MessageKind.Error ? InfoBarSeverity.Error : InfoBarSeverity.Success);
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var (project, problem) = await BackupActions.RestoreAsync(_vm, _window, this);
        if (problem is not null) ShowError(problem);
        else if (project is not null) await _window.OpenProjectAsync(project.Id);
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        var row = RowOf(sender);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = L.Format(L.DeleteTitle, row.Name),
            Content = new TextBlock { Text = L.DeleteText, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = L.Delete,
            CloseButtonText = L.Cancel,
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (_vm.Project?.Id == row.Id) _vm.Discard();
        if (await ChangeAsync(() => _vm.Store.Delete(row.Id))) await RefreshAsync();
    }

    private async Task<bool> ChangeAsync(Action change)
    {
        try
        {
            await Task.Run(change);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ShowError(e.Message);
            return false;
        }
    }
}

internal static class RenameDialog
{
    /// <summary>Asks for a name; returns null when cancelled or empty.</summary>
    public static async Task<string?> AskAsync(XamlRoot root, Strings L, string name, bool isTimeline = false)
    {
        var box = new TextBox { Header = isTimeline ? L.Timeline : L.ProjectName, Text = name, MaxLength = 100 };
        box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            RequestedTheme = ((FrameworkElement)root.Content).ActualTheme,
            Title = isTimeline ? L.RenameTimeline : L.Rename,
            Content = box,
            PrimaryButtonText = L.Save,
            CloseButtonText = L.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }
}
