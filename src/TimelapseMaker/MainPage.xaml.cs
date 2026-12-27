using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using TimelapseMaker.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Globalization.NumberFormatting;
using Windows.System;

namespace TimelapseMaker;

public sealed partial class MainPage : UserControl
{
    private readonly MainWindow _window;
    private readonly PreviewPlayer _player;
    private readonly DispatcherQueueTimer _thresholdDelay, _hideControls;
    private bool _updating; // True while code, not the user, changes a control.
    private bool _cursorHidden;
    private Windows.Foundation.Point _lastPointer;
    private string? _videoPath;
    private readonly int _startIndex;

    /// <param name="startIndex">Image to show first; keeps the position when the language changes.</param>
    public MainPage(MainViewModel vm, MainWindow window, int startIndex)
    {
        _startIndex = startIndex;
        Vm = vm;
        L = vm.L;
        _window = window;
        Language = LanguageTag;
        InitializeComponent();

        _player = new PreviewPlayer(Canvas, Settings, L);
        _player.StateChanged += UpdateTransport;
        _thresholdDelay = DispatcherQueue.CreateTimer();
        _thresholdDelay.Interval = TimeSpan.FromMilliseconds(120);
        _thresholdDelay.IsRepeating = false;
        _thresholdDelay.Tick += (_, _) => Settings.SimilarityThreshold = ThresholdSlider.Value;
        _hideControls = DispatcherQueue.CreateTimer();
        _hideControls.Interval = TimeSpan.FromSeconds(2.5);
        _hideControls.IsRepeating = false;
        _hideControls.Tick += (_, _) => { if (_window.IsFullScreen) ShowFullScreenControls(false); };

        FillChoices();
        UpdateFullScreenButton();
        Loaded += OnLoaded;
    }

    // Showing data before the page is loaded makes XAML crash now and then, so connect to it only here.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Vm.PropertyChanged += OnVmChanged;
        Vm.SequenceChanged += OnSequenceChanged;
        Vm.Message += OnMessage;
        Vm.References.CollectionChanged += OnReferencesChanged;
        Settings.PropertyChanged += OnSettingChanged;

        Vm.RefreshReferenceItems();
        OnVmChanged(null, new(null));
        OnSequenceChanged();
        _player.SeekToImage(_startIndex);
        UpdateOptions();
    }

    public MainViewModel Vm { get; }
    public Strings L { get; }
    public TimelapseSettings Settings => Vm.Settings;
    public string LanguageTag => L.Culture.Name;
    public int CurrentIndex => _player.Index;

    /// <summary>Disconnects the page before another one, in a different language, replaces it.</summary>
    public void Detach()
    {
        Vm.PropertyChanged -= OnVmChanged;
        Vm.SequenceChanged -= OnSequenceChanged;
        Vm.Message -= OnMessage;
        Vm.References.CollectionChanged -= OnReferencesChanged;
        Settings.PropertyChanged -= OnSettingChanged;
        Bindings.StopTracking();
        _thresholdDelay.Stop();
        _hideControls.Stop();
        _player.Dispose();
        Canvas.RemoveFromVisualTree();
    }

    // ---- Settings ----

    private void FillChoices()
    {
        static void Fill(ComboBox box, IEnumerable<string> labels, int selected, Action<int> set)
        {
            foreach (var label in labels) box.Items.Add(label);
            box.SelectedIndex = selected;
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) set(box.SelectedIndex); };
        }
        var s = Settings;
        Fill(LanguageBox, [L.Culture.Name == "nl-NL" ? "Windows-taal" : "Windows language", "English", "Nederlands"], (int)s.Language, i => s.Language = (AppLanguage)i);
        Fill(OrderBox, L.Orders, (int)s.Order, i => s.Order = (SortOrder)i);
        Fill(DateSourceBox, L.DateSources, (int)s.DateSource, i => s.DateSource = (DateSource)i);
        Fill(ThinningBox, L.Thinnings, (int)s.Thinning, i => s.Thinning = (Thinning)i);
        Fill(MatchModeBox, L.MatchModes, (int)s.MatchMode, i => s.MatchMode = (MatchMode)i);
        Fill(TransitionBox, L.Transitions, (int)s.Transition, i => s.Transition = (Transition)i);
        Fill(FitBox, L.Fits, (int)s.FitMode, i => s.FitMode = (FitMode)i);
        Fill(BackgroundBox, L.Backgrounds, (int)s.Background, i => s.Background = (BackgroundColor)i);
        var sample = new DateTime(DateTime.Today.Year, 3, 31, 14, 5, 9); // Day above 12 shows which part is the month.
        Fill(DateFormatBox, [.. DateFormats.Patterns.Select(p => DateFormats.Format(sample, p, L.Culture)), L.CustomFormat],
            s.DateFormatIndex, i => s.DateFormatIndex = i);
        Fill(StampPositionBox, L.StampPositions, (int)s.StampPosition, i => s.StampPosition = (StampPosition)i);
        Fill(StampColorBox, L.StampColors, (int)s.StampColor, i => s.StampColor = (StampColor)i);
        Fill(AspectBox, L.AspectRatios, (int)s.AspectRatio, i => s.AspectRatio = (AspectRatio)i);
        Fill(ResolutionBox, ["720p (HD)", "1080p (Full HD)", "1440p (QHD)", "2160p (4K)"], (int)s.Resolution, i => s.Resolution = (Resolution)i);
        Fill(FrameRateBox, new[] { 24, 25, 30, 60 }.Select(n => L.Format(L.FramesPerSecond, n)), (int)s.FrameRate, i => s.FrameRate = (FrameRate)i);
        Fill(QualityBox, L.Qualities, (int)s.Quality, i => s.Quality = (VideoQuality)i);
        Fill(CodecBox, L.Codecs, (int)s.Codec, i => s.Codec = (VideoCodec)i);

        foreach (var box in new[] { SecondsBox, TransitionSecondsBox, EndHoldBox })
            box.NumberFormatter = new DecimalFormatter([LanguageTag], L.Culture.Name[^2..])
            {
                FractionDigits = 0,
                NumberRounder = new IncrementNumberRounder { Increment = 0.01 },
            };
        _updating = true;
        ThresholdSlider.Value = s.SimilarityThreshold;
        _updating = false;
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TimelapseSettings.SecondsPerImage) or nameof(TimelapseSettings.Transition)
                or nameof(TimelapseSettings.TransitionSeconds) or nameof(TimelapseSettings.EndHoldSeconds):
                _player.UpdateTiming();
                break;
            case nameof(TimelapseSettings.FitMode) or nameof(TimelapseSettings.AspectRatio):
                _player.ResetCache();
                break;
            case nameof(TimelapseSettings.Order):
                _player.Seek(0); // The new sequence has already been built.
                break;
            default:
                _player.Redraw();
                break;
        }
        UpdateOptions();
    }

    /// <summary>Shows only the options that currently have an effect.</summary>
    private void UpdateOptions()
    {
        static Visibility Show(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
        var s = Settings;
        ClearDatesButton.Visibility = Show(s.FromDate is not null || s.ToDate is not null);
        RestoreButton.Visibility = Show(Vm.ExcludedCount > 0);
        RestoreButton.Content = L.Format(L.RestoreExcluded, Vm.ExcludedCount);
        ReferenceList.Visibility = ReferenceOptions.Visibility = Show(Vm.References.Count > 0);
        ThresholdText.Text = L.Format(L.Threshold, (int)ThresholdSlider.Value);
        AutomationProperties.SetName(ThresholdSlider, ThresholdText.Text);
        TransitionSecondsBox.Visibility = Show(s.Transition != Transition.None);
        BackgroundBox.Visibility = Show(s.FitMode == FitMode.Fit);
        StampOptions.Visibility = Show(s.ShowDate);
        CustomFormatPanel.Visibility = Show(s.DateFormatIndex == DateFormats.CustomIndex);
        CustomFormatText.Text = DateFormats.IsValid(s.CustomDateFormat) ? L.CustomFormatHelp : L.CustomFormatInvalid;

        double megabytes = s.Bitrate / 8.0 * _player.Duration / 1_000_000;
        SizeText.Visibility = Show(_player.Duration > 0);
        SizeText.Text = L.Format(L.EstimatedSize, Math.Max(1, Math.Ceiling(megabytes)).ToString("N0", L.Culture));
        StatusText.Text = Vm.Images.Count == 0 ? ""
            : L.Format(L.StatusCount, Vm.Sequence.Count.ToString("N0", L.Culture), Vm.Images.Count.ToString("N0", L.Culture), Clock(_player.Duration));
    }

    private void OnNumberChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsNaN(args.NewValue) && !double.IsNaN(args.OldValue)) sender.Value = args.OldValue;
    }

    private void OnThresholdChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_updating || _thresholdDelay is null) return;
        ThresholdText.Text = L.Format(L.Threshold, (int)e.NewValue);
        _thresholdDelay.Start();
    }

    private void OnClearDates(object sender, RoutedEventArgs e) => Settings.FromDate = Settings.ToDate = null;
    private void OnRestoreExcluded(object sender, RoutedEventArgs e) => Vm.RestoreExcluded();

    // ---- Folder, references and messages ----

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        BusyPanel.Visibility = Vm.BusyText is null ? Visibility.Collapsed : Visibility.Visible;
        BusyText.Text = Vm.BusyText ?? "";
        BusyBar.IsIndeterminate = Vm.BusyProgress == 0;
        BusyBar.Value = Vm.BusyProgress;
        UpdateEmptyState();
    }

    private void OnSequenceChanged()
    {
        _player.SetSequence(Vm.Sequence);
        _updating = true;
        Filmstrip.ItemsSource = Vm.Sequence.Select(i => new FrameItem(i, L, Settings.DateSource)).ToList();
        _updating = false;
        FolderText.Text = Vm.FolderPath ?? "";
        ExportButton.IsEnabled = Transport.IsHitTestVisible = Vm.Sequence.Count > 0;
        Transport.Opacity = Vm.Sequence.Count > 0 ? 1 : 0.4;
        UpdateOptions();
        UpdateEmptyState();
        UpdateTransport();
    }

    private void UpdateEmptyState()
    {
        bool noMatch = Vm.Images.Count > 0;
        EmptyState.Visibility = Vm.Sequence.Count == 0 && Vm.BusyText is null ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = noMatch ? L.NoMatchTitle : L.EmptyTitle;
        EmptyText.Text = noMatch ? L.NoMatchText : L.EmptyText;
        EmptyButton.Visibility = noMatch ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnReferencesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateOptions();

    private void OnMessage(MessageKind kind, string text) => ShowMessage(kind, text);

    private void ShowMessage(MessageKind kind, string text, string? video = null)
    {
        _videoPath = video;
        VideoActions.Visibility = video is null ? Visibility.Collapsed : Visibility.Visible;
        MessageBar.Severity = kind switch
        {
            MessageKind.Success => InfoBarSeverity.Success,
            MessageKind.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        };
        MessageBar.Message = text;
        MessageBar.IsOpen = true;
    }

    private async void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker(_window.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        if (await picker.PickSingleFolderAsync() is { } folder) await OpenAsync(folder.Path);
    }

    private Task OpenAsync(string folder)
    {
        MessageBar.IsOpen = false;
        return Vm.OpenFolderAsync(folder);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems)) e.AcceptedOperation = DataPackageOperation.Link;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        // Dropping a photo opens the folder it is in.
        var folder = items.Select(i => Directory.Exists(i.Path) ? i.Path : Path.GetDirectoryName(i.Path)).FirstOrDefault(p => !string.IsNullOrEmpty(p));
        if (folder is not null) await OpenAsync(folder);
    }

    private async void OnAddReference(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(_window.AppWindow.Id)
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
        };
        foreach (var ext in ImageScanner.Extensions) picker.FileTypeFilter.Add(ext);
        var files = await picker.PickMultipleFilesAsync();
        if (files.Count > 0) await Vm.AddReferencesAsync(files.Select(f => f.Path).ToList());
    }

    private async void OnRemoveReference(object sender, RoutedEventArgs e) =>
        await Vm.RemoveReferenceAsync((ImageItem)((FrameworkElement)sender).Tag);

    private async void OnRemoveAllReferences(object sender, RoutedEventArgs e) => await Vm.RemoveReferenceAsync(null);

    // ---- Filmstrip ----

    private List<ImageItem> SelectedImages => Filmstrip.SelectedItems.Cast<FrameItem>().Select(f => f.Image).ToList();

    private void OnFilmstripSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || Filmstrip.SelectedItems.Count != 1) return;
        _player.Pause();
        _player.SeekToImage(Filmstrip.SelectedIndex);
    }

    private void OnFilmstripContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        // Right-clicking an image that is not selected should act on that image.
        var source = e.OriginalSource as FrameworkElement;
        var item = (source as ListViewItem)?.Content as FrameItem ?? source?.DataContext as FrameItem;
        if (item is not null && !Filmstrip.SelectedItems.Contains(item)) Filmstrip.SelectedItem = item;
        if (Filmstrip.SelectedItems.Count == 0) e.Handled = true;
    }

    private async void OnUseAsReference(object sender, RoutedEventArgs e) =>
        await Vm.AddReferencesAsync(SelectedImages.ConvertAll(i => i.Path));

    private void OnExclude(object sender, RoutedEventArgs e) => Vm.Exclude(SelectedImages);

    private void OnShowImage(object sender, RoutedEventArgs e)
    {
        if (SelectedImages is [var first, ..]) ShowInExplorer(first.Path);
    }

    private static void ShowInExplorer(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"");

    // ---- Playback ----

    private static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");
    }

    private void UpdateTransport()
    {
        _updating = true;
        PositionSlider.Maximum = Math.Max(0.01, _player.Duration);
        PositionSlider.Value = _player.Time;
        if (Filmstrip.Items.Count > _player.Index && Filmstrip.SelectedItems.Count <= 1 && Filmstrip.SelectedIndex != _player.Index)
        {
            Filmstrip.SelectedIndex = _player.Index;
            if (!_window.IsFullScreen) Filmstrip.ScrollIntoView(Filmstrip.SelectedItem);
        }
        _updating = false;
        TimeText.Text = $"{Clock(_player.Time)} / {Clock(_player.Duration)}";
        var action = _player.IsPlaying ? L.Pause : L.Play;
        if (AutomationProperties.GetName(PlayButton) == action) return;
        PlayIcon.Glyph = _player.IsPlaying ? "\uE769" : "\uE768";
        AutomationProperties.SetName(PlayButton, action);
        ToolTipService.SetToolTip(PlayButton, action);
    }

    private void OnPositionChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_updating) _player?.Seek(e.NewValue);
    }

    private void OnPlay(object sender, RoutedEventArgs e) => _player.TogglePlay();
    private void OnPrevious(object sender, RoutedEventArgs e) => _player.Step(-1);
    private void OnNext(object sender, RoutedEventArgs e) => _player.Step(1);

    private void OnCanvasTapped(object sender, TappedRoutedEventArgs e)
    {
        Canvas.Focus(FocusState.Pointer);
        _player.TogglePlay();
    }

    private void OnCanvasDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        _player.TogglePlay(); // Undo what the first tap did.
        ToggleFullScreen();
    }

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool full = _window.IsFullScreen;
        if (e.Key == VirtualKey.F11 && (full || Vm.Sequence.Count > 0)) ToggleFullScreen();
        else if (e.Key == VirtualKey.Escape && full) ToggleFullScreen();
        // Elsewhere these keys belong to the focused control.
        else if (full || ReferenceEquals(e.OriginalSource, Canvas))
        {
            switch (e.Key)
            {
                case VirtualKey.Space: _player.TogglePlay(); break;
                case VirtualKey.Left: _player.Step(-1); break;
                case VirtualKey.Right: _player.Step(1); break;
                case VirtualKey.Home: _player.Seek(0); break;
                case VirtualKey.End: _player.Seek(_player.Duration); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }

    // ---- Full screen ----

    private void OnFullScreen(object sender, RoutedEventArgs e) => ToggleFullScreen();

    private void ToggleFullScreen()
    {
        bool full = !_window.IsFullScreen;
        _window.IsFullScreen = full;

        var chrome = full ? Visibility.Collapsed : Visibility.Visible;
        CommandRow.Visibility = MessageBar.Visibility = FilmstripArea.Visibility = SettingsPane.Visibility = chrome;
        PreviewArea.Margin = full ? new(0) : new(16, 0, 8, 0);
        PreviewArea.CornerRadius = new(full ? 0 : 8);
        PreviewArea.Background = full
            ? new SolidColorBrush(Microsoft.UI.Colors.Black)
            : (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"];
        Grid.SetRow(Transport, full ? 2 : 3);
        Transport.VerticalAlignment = full ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
        Transport.Margin = full ? new(24) : new(16, 8, 8, 8);
        Transport.Background = full ? (Brush)Application.Current.Resources["AcrylicInAppFillColorDefaultBrush"] : null;
        UpdateFullScreenButton();

        ShowFullScreenControls(true);
        Canvas.Focus(FocusState.Programmatic);
        if (full) _player.Play();
    }

    private void UpdateFullScreenButton()
    {
        bool full = _window.IsFullScreen;
        FullScreenIcon.Glyph = full ? "\uE73F" : "\uE740";
        var text = full ? L.ExitFullScreen : L.FullScreen;
        AutomationProperties.SetName(FullScreenButton, text);
        ToolTipService.SetToolTip(FullScreenButton, text);
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_window.IsFullScreen) return;
        var p = e.GetCurrentPoint(Root).Position;
        if (Math.Abs(p.X - _lastPointer.X) + Math.Abs(p.Y - _lastPointer.Y) < 3) return; // Layout changes also raise this.
        _lastPointer = p;
        ShowFullScreenControls(true);
    }

    private void ShowFullScreenControls(bool show)
    {
        Transport.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (_cursorHidden == show)
        {
            _cursorHidden = !show;
            ShowCursor(show); // Windows counts these calls, so they must stay balanced.
        }
        _hideControls.Stop();
        if (show && _window.IsFullScreen) _hideControls.Start();
    }

    [DllImport("user32.dll")]
    private static extern int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool show);

    // ---- Export ----

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker(_window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
            SuggestedFileName = L.DefaultFileName,
            DefaultFileExtension = ".mp4",
        };
        picker.FileTypeChoices.Add(L.VideoFile, new List<string> { ".mp4" });
        if (await picker.PickSaveFileAsync() is not { } file) return;

        _player.Pause();
        MessageBar.IsOpen = false;
        var bar = new ProgressBar { Maximum = 1, Width = 360 };
        var text = new TextBlock { Text = "0%" };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = L.Exporting,
            Content = new StackPanel { Spacing = 12, Children = { bar, text } },
            CloseButtonText = L.Cancel,
        };
        var clock = Stopwatch.StartNew();
        double shown = -1;
        var progress = new Progress<double>(p =>
        {
            if (p - shown < 0.005 && p < 1) return;
            shown = p;
            bar.Value = p;
            text.Text = p.ToString("P0", L.Culture);
            if (p > 0.03 && clock.Elapsed.TotalSeconds > 2)
                text.Text += " · " + L.Format(L.TimeLeft, Clock(Math.Max(1, clock.Elapsed.TotalSeconds * (1 - p) / p)));
        });

        var export = Vm.ExportAsync(file.Path, progress);
        bool finished = false;
        dialog.Closing += (_, args) =>
        {
            if (finished) return;
            // Keep the dialog until the encoder has really stopped.
            args.Cancel = true;
            Vm.CancelExport();
        };
        var showing = dialog.ShowAsync();
        try
        {
            int skipped = await export;
            var message = skipped == 0 ? L.ExportDone : $"{L.ExportDone} {L.Format(L.ExportSkipped, skipped)}";
            ShowMessage(MessageKind.Success, $"{message} {file.Path}", file.Path);
        }
        catch (OperationCanceledException) { ShowMessage(MessageKind.Info, L.ExportCancelled); }
        catch (EncoderUnavailableException) { ShowMessage(MessageKind.Error, L.EncoderMissing); }
        catch (Exception ex) { ShowMessage(MessageKind.Error, $"{L.ExportFailed} {ex.Message}"); }
        finished = true;
        dialog.Hide();
        await showing;
    }

    private void OnPlayVideo(object sender, RoutedEventArgs e)
    {
        if (File.Exists(_videoPath)) Process.Start(new ProcessStartInfo(_videoPath) { UseShellExecute = true });
    }

    private void OnShowVideo(object sender, RoutedEventArgs e)
    {
        if (_videoPath is not null) ShowInExplorer(_videoPath);
    }
}
