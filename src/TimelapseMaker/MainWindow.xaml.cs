using System.ComponentModel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using TimelapseMaker.Core;
using Windows.Graphics;

namespace TimelapseMaker;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new(SettingsStore.Load());
    private bool _closing;

    public MainWindow(string? folder)
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        double dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        int w = Math.Min((int)(1320 * dpi), area.Width), h = Math.Min((int)(860 * dpi), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)(860 * dpi);
            p.PreferredMinimumHeight = (int)(560 * dpi);
        }

        _vm.Settings.PropertyChanged += OnSettingChanged;
        AppWindow.Closing += OnClosing;
        ShowPage();
        if (folder is not null)
        {
            void OpenOnce(object sender, RoutedEventArgs e)
            {
                PageHost.Loaded -= OpenOnce;
                _ = _vm.OpenFolderAsync(folder);
            }
            PageHost.Loaded += OpenOnce;
        }
    }

    public bool IsFullScreen
    {
        get => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        set
        {
            AppWindow.SetPresenter(value ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Default);
            AppTitleBar.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    // Rebuilding the page is what applies another language everywhere, including open combo boxes and dates.
    private void ShowPage()
    {
        var old = PageHost.Content as MainPage;
        int index = old?.CurrentIndex ?? 0;
        old?.Detach();
        PageHost.Content = new MainPage(_vm, this, index);
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TimelapseSettings.Language)) DispatcherQueue.TryEnqueue(ShowPage);
    }

    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        SettingsStore.Save(_vm.Settings);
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
