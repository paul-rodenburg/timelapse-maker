using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TimelapseMaker.Core;

namespace TimelapseMaker;

internal static class MergeDialog
{
    public static async Task<TimelineMerge?> AskAsync(XamlRoot root, MainViewModel vm, ProjectTimeline destination, IEnumerable<ProjectTimeline> others)
    {
        if (vm.Project is not { } project || !vm.CanMerge || !project.Timelines.Contains(destination) || Shortcuts.DialogIsOpen(root)) return null;
        var L = vm.L;
        var plan = new TimelineMerge(project, L, destination, others);
        var name = new TextBox { Header = L.MergeName, Text = plan.Name };
        var inputs = new StackPanel();
        var picker = new ComboBox { Header = L.MergeSettings, HorizontalAlignment = HorizontalAlignment.Stretch };
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = L.MergeHelp, TextWrapping = TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = Math.Clamp(root.Size.Height - 460, 155, 320), Content = inputs },
                picker,
                name,
            },
        };
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            RequestedTheme = ((FrameworkElement)root.Content).ActualTheme,
            Title = L.MergeTimelines,
            Content = new ScrollViewer { Content = body, MaxHeight = Math.Max(180, root.Size.Height - 250) },
            PrimaryButtonText = L.Merge,
            CloseButtonText = L.Cancel,
        };
        void Validate() => dialog.IsPrimaryButtonEnabled = vm.Project == project && vm.CanMerge && plan.Valid(project);
        List<ProjectTimeline> selected = [];
        bool updating = false;
        void Refresh()
        {
            updating = true;
            selected = project.Timelines.Where(plan.Selected.Contains).ToList();
            picker.ItemsSource = selected.ConvertAll(t => project.Title(t, L));
            picker.SelectedIndex = selected.IndexOf(plan.SettingsSource);
            picker.IsEnabled = selected.Count > 1;
            updating = false;
            Validate();
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (!updating && picker.SelectedIndex >= 0) plan.CopySettingsFrom(selected[picker.SelectedIndex]);
        };
        foreach (var timeline in project.Timelines)
        {
            var check = new CheckBox
            {
                MinWidth = 0, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 9, 0, 0),
                IsEnabled = timeline != destination,
                IsChecked = plan.Selected.Contains(timeline),
            };
            check.Click += (_, _) =>
            {
                plan.Select(timeline, check.IsChecked == true);
                Refresh();
            };
            string title = project.Title(timeline, L);
            AutomationProperties.SetName(check, title);
            var details = new Expander
            {
                Header = title + " · " + L.Format(L.ProjectCount, timeline.Sequence().Count, timeline.Images.Count),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            details.Expanding += (_, _) => details.Content ??= Preview(timeline.Settings, L);
            var row = new Grid { ColumnSpacing = 6, Margin = new(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new(1, GridUnitType.Star) });
            row.Children.Add(check);
            Grid.SetColumn(details, 1);
            row.Children.Add(details);
            inputs.Children.Add(row);
        }
        name.TextChanged += (_, _) => { plan.Name = name.Text; Validate(); };
        Refresh();
        void OnChanged(object? sender, PropertyChangedEventArgs e) => Validate();
        vm.PropertyChanged += OnChanged;
        try { return await dialog.ShowAsync() == ContentDialogResult.Primary ? plan : null; }
        finally { vm.PropertyChanged -= OnChanged; }
    }

    private static StackPanel Preview(TimelapseSettings settings, Strings l)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var (title, rows) in SettingsPreview.Sections(settings, l))
        {
            panel.Children.Add(new TextBlock
            {
                Text = title, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                Margin = new(0, 8, 0, 2),
            });
            foreach (var (label, value) in rows)
            {
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new(1, GridUnitType.Star) });
                row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["Help"] });
                var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, FontSize = 12 };
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                panel.Children.Add(row);
            }
        }
        return panel;
    }
}
