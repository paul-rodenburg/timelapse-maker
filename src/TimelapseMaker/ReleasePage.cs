using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TimelapseMaker.Core;
using Windows.System;

namespace TimelapseMaker;

/// <summary>Part of the settings: the release notes of this version, or the list of earlier versions.</summary>
public sealed partial class ReleasePage : UserControl, IPage
{
    private readonly MainWindow _window;
    private readonly Strings L;
    private readonly StackPanel _content = new();

    public ReleasePage(MainViewModel vm, MainWindow window, bool earlierVersions)
    {
        (_window, L) = (window, vm.L);
        Language = L.Culture.Name;
        var back = new Button { Content = new FontIcon { Glyph = "\uE72B", FontSize = 16 }, Style = Look("SubtleButtonStyle"), Padding = new(10, 8, 10, 8) };
        back.Click += (_, _) => _window.ShowSettings();
        AutomationProperties.SetName(back, L.Back);
        ToolTipService.SetToolTip(back, L.Back);
        var title = new TextBlock
        {
            Text = earlierVersions ? L.EarlierVersions : L.ReleaseNotes,
            Style = Look("TitleTextBlockStyle"), VerticalAlignment = VerticalAlignment.Center,
        };
        Content = new ScrollViewer
        {
            MaxWidth = 1080,
            Content = new StackPanel
            {
                Padding = new(28, 20, 28, 32), Spacing = 16,
                Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { back, title } }, _content },
            },
        };
        Loaded += OnLoaded;

        async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            if (earlierVersions) await ShowVersionsAsync();
            else await ShowNotesAsync();
        }
    }

    public void Detach() { }

    private static Style Look(string key) => (Style)Application.Current.Resources[key];

    private static TextBlock Hint(string text) => new() { Text = text, Style = Look("SettingDescription"), Margin = new(0, 0, 0, 12) };

    private async Task ShowNotesAsync()
    {
        string version = _window.Updater.CurrentText, notes = "";
        try
        {
            notes = ReleaseNotes.ReadHistory(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "versions.md")), version)
                .FirstOrDefault(n => n.Version == version)?.Markdown ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { }
        _content.Children.Add(new TextBlock { Text = L.Format(L.Version, version), Style = Look("SettingGroup") });
        _content.Children.Add(new Grid { Style = Look("Card"), Padding = new(20, 14, 20, 14), Children = { Updater.Notes(notes, L) } });
    }

    private async Task ShowVersionsAsync()
    {
        var updater = _window.Updater;
        var ring = new ProgressRing { IsActive = true, HorizontalAlignment = HorizontalAlignment.Left };
        _content.Children.Add(ring);
        PublishedVersion[] versions;
        try { versions = await updater.ListEarlierAsync(); }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine(e);
            _content.Children.Remove(ring);
            _content.Children.Add(Hint(L.VersionsFailed));
            return;
        }
        _content.Children.Remove(ring);
        _content.Children.Add(Hint(versions.Length == 0 ? L.NoVersions : updater.IsInstalled ? L.RestoreHint : L.InstallHint));
        foreach (var version in versions)
        {
            var name = ReleaseNotes.DisplayVersion(version.Version.ToString());
            var button = new Button { Content = updater.CanInstall(version) ? L.RestoreVersion : L.ViewOnGitHub, VerticalAlignment = VerticalAlignment.Center };
            button.Click += async (_, _) =>
            {
                if (updater.CanInstall(version)) await updater.RestoreAsync(version);
                else await Launcher.LaunchUriAsync(new Uri(version.Page));
            };
            var date = version.Date.ToLocalTime().ToString("d", L.Culture) + (version.Prerelease ? $" · {L.PrereleaseLabel}" : "");
            var text = new StackPanel
            {
                Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
                Children = { new TextBlock { Text = name, FontWeight = new(600) }, new TextBlock { Text = date, Style = Look("SettingDescription") } },
            };
            var header = new Grid { Padding = new(4, 14, 4, 14), ColumnDefinitions = { new() { Width = new(38) }, new(), new() { Width = GridLength.Auto } } };
            header.Children.Add(new FontIcon { Glyph = "\uE81C", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Left });
            Grid.SetColumn(text, 1);
            header.Children.Add(text);
            Grid.SetColumn(button, 2);
            header.Children.Add(button);
            var notes = new StackPanel();
            if (!version.Installable) notes.Children.Add(Hint(L.NotRestorable));
            notes.Children.Add(Updater.Notes(version.Notes, L));
            var expander = new Expander
            {
                Header = header, Content = notes, IsExpanded = version == versions[0], Margin = new(0, 0, 0, 6),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetName(expander, name);
            _content.Children.Add(expander);
        }
    }
}
