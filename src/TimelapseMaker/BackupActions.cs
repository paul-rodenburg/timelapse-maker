using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>Asks where a backup goes or comes from, and shows the progress. Used by several pages.</summary>
internal static class BackupActions
{
    public static string SafeFileName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    /// <summary>Returns the outcome to show, or null when cancelled.</summary>
    public static async Task<AppMessage?> SaveAsync(Project project, MainWindow window, FrameworkElement page, Strings L)
    {
        if (await AskPhotosAsync(project, page, L) is not { } onlySelected) return null;
        var picker = new FileSavePicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"{SafeFileName(project.Name)} {DateTime.Now:yyyy-MM-dd}",
            DefaultFileExtension = ProjectBackup.Extension,
        };
        picker.FileTypeChoices.Add(L.BackupFile, new List<string> { ProjectBackup.Extension });
        if (await picker.PickSaveFileAsync() is not { } file) return null;
        try
        {
            var result = await RunAsync(page, L, L.BackingUp, (progress, ct) => ProjectBackup.SaveAsync(project, file.Path, onlySelected, progress, ct));
            if (result is null) return null;
            var text = L.Format(L.BackupDone, result.Photos);
            if (result.Missing > 0) text += " " + L.Format(L.BackupMissing, result.Missing);
            return new(MessageKind.Success, text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(MessageKind.Error, $"{L.BackupFailed} {e.Message}"); }
    }

    /// <summary>Lets the user choose between all photos (false) and only those in the timelapse (true); null when cancelled.</summary>
    private static async Task<bool?> AskPhotosAsync(Project project, FrameworkElement page, Strings L)
    {
        var (all, selected) = await ProjectBackup.MeasureAsync(project);
        if (page.XamlRoot is null) return null; // Another page was opened in the meantime.
        RadioButton Option(string title, BackupSize size)
        {
            var detail = L.Format(L.BackupSize, size.Photos.ToString("N0", L.Culture), SizeText(size.Bytes, L));
            var option = new RadioButton
            {
                GroupName = "BackupPhotos",
                Content = new StackPanel
                {
                    Children = { new TextBlock { Text = title }, new TextBlock { Text = detail, Style = (Style)Application.Current.Resources["Help"] } },
                },
            };
            AutomationProperties.SetName(option, $"{title}, {detail}");
            return option;
        }
        RadioButton everything = Option(L.BackupAll, all), some = Option(L.BackupSelected, selected);
        everything.IsChecked = true;
        some.IsEnabled = project.Timelines.Exists(t => t.Sequence().Count > 0);
        var dialog = new ContentDialog
        {
            XamlRoot = page.XamlRoot,
            RequestedTheme = page.ActualTheme,
            Title = L.BackupChoice,
            Content = new StackPanel
            {
                Spacing = 8,
                Children = { everything, some, new TextBlock { Text = L.BackupChoiceHelp, Style = (Style)Application.Current.Resources["Help"], Margin = new(0, 8, 0, 0) } },
            },
            PrimaryButtonText = L.BackupContinue,
            CloseButtonText = L.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? some.IsChecked == true : null;
    }

    private static string SizeText(long bytes, Strings L)
    {
        double megabytes = bytes / 1048576.0;
        return megabytes < 1000 ? $"{Math.Max(1, Math.Round(megabytes)).ToString("N0", L.Culture)} MB" : $"{(megabytes / 1024).ToString("N1", L.Culture)} GB";
    }

    /// <summary>Restores a backup and saves it as a project. Returns the project or a problem, or neither when cancelled.</summary>
    public static async Task<(Project? Project, string? Problem)> RestoreAsync(MainViewModel vm, MainWindow window, FrameworkElement page)
    {
        var L = vm.L;
        var picker = new FileOpenPicker(window.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(ProjectBackup.Extension);
        if (await picker.PickSingleFileAsync() is not { } file) return default;
        var ask = new ContentDialog
        {
            XamlRoot = page.XamlRoot,
            RequestedTheme = page.ActualTheme,
            Title = L.RestoreTitle,
            Content = new TextBlock { Text = L.RestoreText, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = L.SelectFolder,
            CloseButtonText = L.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return default;
        if (await Pickers.FolderAsync(window.AppWindow.Id) is not { } folder) return default;
        try
        {
            var project = await RunAsync(page, L, L.Restoring, (progress, ct) => ProjectBackup.RestoreAsync(file.Path, folder, progress, ct, L));
            if (project is null) return default;
            project.Name = vm.UniqueName(string.IsNullOrWhiteSpace(project.Name) ? L.DefaultFileName : project.Name);
            await Task.Run(() => vm.Store.Save(project));
            return (project, null);
        }
        catch (InvalidDataException) { return (null, L.RestoreInvalid); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, $"{L.RestoreFailed} {e.Message}"); }
    }

    /// <summary>Runs work behind a dialog that shows the progress. Returns null when the user cancelled.</summary>
    private static async Task<T?> RunAsync<T>(FrameworkElement page, Strings L, string title,
        Func<IProgress<(int Done, int Total)>, CancellationToken, Task<T>> work) where T : class
    {
        using var cancel = new CancellationTokenSource();
        var bar = new ProgressBar { Width = 360, IsIndeterminate = true };
        var text = new TextBlock();
        var dialog = new ContentDialog
        {
            XamlRoot = page.XamlRoot,
            RequestedTheme = page.ActualTheme,
            Title = title,
            Content = new StackPanel { Spacing = 12, Children = { bar, text } },
            CloseButtonText = L.Cancel,
        };
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            (bar.IsIndeterminate, bar.Maximum, bar.Value) = (false, p.Total, p.Done);
            text.Text = L.Format(L.ItemCount, p.Done, p.Total);
        });
        bool finished = false;
        dialog.Closing += (_, e) =>
        {
            if (finished) return;
            e.Cancel = true; // Until the work has really stopped and cleaned up.
            cancel.Cancel();
        };
        var showing = dialog.ShowAsync();
        try { return await Task.Run(() => work(progress, cancel.Token)); }
        catch (OperationCanceledException) { return null; }
        finally
        {
            finished = true;
            dialog.Hide();
            await showing;
        }
    }
}
