using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TimelapseMaker.Core;
using Windows.ApplicationModel.DataTransfer;

namespace TimelapseMaker;

/// <summary>The main screen: choose or drop photos to start a new timelapse.</summary>
public sealed partial class NewPage : UserControl, IPage
{
    private readonly MainViewModel _vm;
    private readonly MainWindow _window;

    public NewPage(MainViewModel vm, MainWindow window)
    {
        (_vm, _window, L) = (vm, window, vm.L);
        Language = L.Culture.Name;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public Strings L { get; }

    public void Detach() => Bindings.StopTracking();

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _vm.Save(); // So that the open project is up to date in the list.
        var (projects, _) = await Task.Run(_vm.Store.List);
        foreach (var project in projects.Take(3))
        {
            var count = new TextBlock
            {
                Text = L.Format(L.ProjectCount, project.Selected, project.Total),
                Style = (Style)Application.Current.Resources["Secondary"],
            };
            Grid.SetColumn(count, 1);
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                Content = new Grid
                {
                    ColumnSpacing = 24,
                    ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
                    Children = { new TextBlock { Text = project.Name, TextTrimming = TextTrimming.CharacterEllipsis }, count },
                },
            };
            AutomationProperties.SetName(button, project.Name);
            button.Click += async (_, _) => { if (!await _window.OpenProjectAsync(project.Id)) button.IsEnabled = false; };
            Recent.Children.Add(button);
        }
        if (projects.Count > 0) Recent.Visibility = Visibility.Visible;
    }

    private async void OnSelectFolder(object sender, RoutedEventArgs e)
    {
        if (await Pickers.FolderAsync(_window.AppWindow.Id) is { } folder) await _window.StartProjectAsync([folder]);
    }

    private async void OnSelectPhotos(object sender, RoutedEventArgs e) =>
        await _window.StartProjectAsync(await Pickers.ImagesAsync(_window.AppWindow.Id));

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Link;
        DropOutline.Opacity = 1;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropOutline.Opacity = 0.45;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropOutline.Opacity = 0.45;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        await _window.StartProjectAsync(items.Select(i => i.Path));
    }
}
