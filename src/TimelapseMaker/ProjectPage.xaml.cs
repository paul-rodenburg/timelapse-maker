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

/// <summary>The open project: preview, photos and all options of the timelapse.</summary>
public sealed partial class ProjectPage : UserControl, IPage
{
    private readonly MainWindow _window;
    private readonly PreviewPlayer _player;
    private readonly DispatcherQueueTimer _thresholdDelay, _hideControls;
    private bool _updating; // True while code, not the user, changes a control.
    private bool _cursorHidden;
    private Windows.Foundation.Point _lastPointer;
    private readonly int _startIndex;
    private readonly List<Action> _refresh = []; // Shows the settings again after undo.
    private bool _renaming;

    public ProjectPage(MainViewModel vm, MainWindow window)
    {
        _startIndex = vm.CurrentIndex;
        Vm = vm;
        Settings = vm.Timeline!.Settings;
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

        ViewBar.SelectedItem = InView;
        FillChoices();
        FillExportMenu();
        UpdateFullScreenButton();
        Loaded += OnLoaded;
    }

    // Showing data before the page is loaded makes XAML crash now and then, so connect to it only here.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Vm.PropertyChanged += OnVmChanged;
        Vm.SequenceChanged += OnSequenceChanged;
        Vm.AlignChanged += OnAlignChanged;
        Vm.ProjectChanged += OnProjectChanged;
        Vm.Restored += OnRestored;
        Vm.References.CollectionChanged += OnReferencesChanged;
        Settings.PropertyChanged += OnSettingChanged;

        OnProjectChanged();
        OnVmChanged(null, new(null));
        OnSequenceChanged();
        _player.SeekToImage(_startIndex);
        UpdateOptions();
    }

    public MainViewModel Vm { get; }
    public Strings L { get; }
    public TimelapseSettings Settings { get; }
    public string LanguageTag => L.Culture.Name;

    /// <summary>Disconnects the page before another one replaces it.</summary>
    public void Detach()
    {
        Vm.CurrentIndex = _player.Index;
        Vm.PropertyChanged -= OnVmChanged;
        Vm.SequenceChanged -= OnSequenceChanged;
        Vm.AlignChanged -= OnAlignChanged;
        Vm.ProjectChanged -= OnProjectChanged;
        Vm.Restored -= OnRestored;
        Vm.References.CollectionChanged -= OnReferencesChanged;
        Settings.PropertyChanged -= OnSettingChanged;
        Bindings.StopTracking();
        if (_cursorHidden) ShowCursor(true);
        _thresholdDelay.Stop();
        _hideControls.Stop();
        _player.Dispose();
        Canvas.RemoveFromVisualTree();
    }

    // ---- Settings ----

    private void FillChoices()
    {
        void Fill(ComboBox box, IEnumerable<string> labels, Func<int> get, Action<int> set)
        {
            foreach (var label in labels) box.Items.Add(label);
            Refresh(() => box.SelectedIndex = get());
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) set(box.SelectedIndex); };
        }
        var s = Settings;
        Fill(OrderBox, L.Orders, () => (int)s.Order, i => s.Order = (SortOrder)i);
        Fill(DateSourceBox, L.DateSources, () => (int)s.DateSource, i => s.DateSource = (DateSource)i);
        Fill(ThinningBox, L.Thinnings, () => (int)s.Thinning, i => s.Thinning = (Thinning)i);
        Fill(MatchModeBox, L.MatchModes, () => (int)s.MatchMode, i => s.MatchMode = (MatchMode)i);
        Fill(TransitionBox, L.Transitions, () => (int)s.Transition, i => s.Transition = (Transition)i);
        Fill(FitBox, L.Fits, () => (int)s.FitMode, i => s.FitMode = (FitMode)i);
        Fill(BackgroundBox, L.Backgrounds, () => (int)s.Background, i => s.Background = (BackgroundColor)i);
        Fill(AspectBox, L.AspectRatios, () => (int)s.AspectRatio, i => s.AspectRatio = (AspectRatio)i);
        Fill(ResolutionBox, ["720p (HD)", "1080p (Full HD)", "1440p (QHD)", "2160p (4K)"], () => (int)s.Resolution, i => s.Resolution = (Resolution)i);
        Fill(FrameRateBox, new[] { 24, 25, 30, 60 }.Select(n => L.Format(L.FramesPerSecond, n)), () => (int)s.FrameRate, i => s.FrameRate = (FrameRate)i);
        Fill(QualityBox, L.Qualities, () => (int)s.Quality, i => s.Quality = (VideoQuality)i);

        Fill(AlignEdgesBox, L.AlignEdgeChoices, () => (int)s.AlignEdges, i => s.AlignEdges = (AlignEdges)i);
        Fill(ProgressLookBox, L.ProgressLooks, () => (int)s.ProgressLook, i => s.ProgressLook = (ProgressLook)i);
        Fill(ProgressPlaceBox, L.ProgressPlaces, () => (int)s.ProgressPlace, i => s.ProgressPlace = (ProgressPlace)i);
        Fill(ProgressFollowsBox, L.ProgressFollowChoices, () => (int)s.ProgressFollows, i => s.ProgressFollows = (ProgressFollows)i);

        void Slide(Slider slider, TextBlock label, string template, double min, double max, double step, Func<double> get, Action<double> set)
        {
            (slider.Minimum, slider.Maximum, slider.StepFrequency) = (min, max, step);
            Refresh(() => slider.Value = get());
            Describe();
            slider.ValueChanged += (_, e) => { Describe(); set(e.NewValue); };
            void Describe()
            {
                label.Text = L.Format(template, slider.Value.ToString("0.#", L.Culture));
                AutomationProperties.SetName(slider, label.Text);
            }
        }
        Slide(AlignZoomSlider, AlignZoomText, L.AlignZoom, 100, 200, 1, () => s.AlignZoom, v => s.AlignZoom = v);
        Slide(ProgressThicknessSlider, ProgressThicknessText, L.ProgressThickness, 0.2, 5, 0.1, () => s.ProgressThickness, v => s.ProgressThickness = v);
        Slide(ProgressWidthSlider, ProgressWidthText, L.ProgressWidth, 20, 100, 1, () => s.ProgressWidth, v => s.ProgressWidth = v);
        Slide(ProgressMarginSlider, ProgressMarginText, L.ProgressMargin, 0, 20, 0.5, () => s.ProgressMargin, v => s.ProgressMargin = v);

        void Paint(Button button, Border swatch, Func<Windows.UI.Color> get, Action<Windows.UI.Color> set)
        {
            var picker = new ColorPicker { IsAlphaEnabled = true, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false };
            Refresh(() =>
            {
                if (picker.Color != get()) picker.Color = get();
                swatch.Background = new SolidColorBrush(get());
            });
            picker.ColorChanged += (_, e) =>
            {
                swatch.Background = new SolidColorBrush(e.NewColor);
                set(e.NewColor);
            };
            button.Flyout = new Flyout { Content = picker, Placement = FlyoutPlacementMode.Left };
        }
        Paint(ProgressColorButton, ProgressColorSwatch, () => s.ProgressColor, c => s.ProgressColor = c);
        Paint(ProgressTrackColorButton, ProgressTrackColorSwatch, () => s.ProgressTrackColor, c => s.ProgressTrackColor = c);

        foreach (var box in new[] { SecondsBox, TransitionSecondsBox, EndHoldBox, LongestGapBox })
            box.NumberFormatter = new DecimalFormatter([LanguageTag], L.Culture.Name[^2..])
            {
                FractionDigits = 0,
                NumberRounder = new IncrementNumberRounder { Increment = 0.01 },
            };
        Refresh(() =>
        {
            _updating = true;
            ThresholdSlider.Value = s.SimilarityThreshold;
            _updating = false;
        });

        void Refresh(Action show)
        {
            show();
            _refresh.Add(show);
        }
    }

    // ---- Undo and shortcuts ----

    private string WithKey(string text, string key) => $"{text} ({key})";

    private void OnRestored()
    {
        _thresholdDelay.Stop();
        foreach (var show in _refresh) show();
        UpdateOptions();
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Vm.Undo();
    private void OnRedo(object sender, RoutedEventArgs e) => Vm.Redo();

    private void OnShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_window.IsFullScreen || _renaming || Shortcuts.DialogIsOpen(XamlRoot)) return;
        if (sender.Key == VirtualKey.F2) OnRename(this, new());
        else if (Shortcuts.IsTyping(XamlRoot)) args.Handled = false; // The text box has its own undo.
        else if (sender.Key == VirtualKey.Y || sender.Modifiers.HasFlag(VirtualKeyModifiers.Shift)) Vm.Redo();
        else Vm.Undo();
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TimelapseSettings.SecondsPerImage) or nameof(TimelapseSettings.Transition)
                or nameof(TimelapseSettings.TransitionSeconds) or nameof(TimelapseSettings.EndHoldSeconds)
                or nameof(TimelapseSettings.DateTiming) or nameof(TimelapseSettings.LongestGap):
                _player.UpdateTiming();
                break;
            case nameof(TimelapseSettings.ShowProgress) or nameof(TimelapseSettings.ProgressFollows):
                _player.ResetProgress();
                break;
            case nameof(TimelapseSettings.FitMode) or nameof(TimelapseSettings.AspectRatio)
                or nameof(TimelapseSettings.AutoAlign) or nameof(TimelapseSettings.AlignZoom):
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
        ClearManualButton.Visibility = Show(Vm.ManualCount > 0);
        ClearManualButton.Content = L.Format(L.UndoManual, Vm.ManualCount);
        int locked = Vm.Timeline?.LockedCount ?? 0;
        LockedPanel.Visibility = Show(locked > 0);
        LockedText.Text = L.Format(L.Locked, locked);
        ReferenceList.Visibility = ReferenceOptions.Visibility = Show(Vm.References.Count > 0);
        ThresholdText.Text = L.Format(L.Threshold, (int)ThresholdSlider.Value);
        AutomationProperties.SetName(ThresholdSlider, ThresholdText.Text);
        TransitionSecondsBox.Visibility = Show(s.Transition != Transition.None);
        LongestGapBox.Visibility = Show(s.DateTiming);
        AlignOptions.Visibility = Show(s.AutoAlign);
        int aligned = Vm.Sequence.Count(i => i.Pose is not null);
        AlignText.Text = !s.AutoAlign || Vm.Sequence.Count == 0 ? L.AlignHelp
            : Vm.IsAlignPending ? L.Aligning
            : aligned == Vm.Sequence.Count ? L.Format(L.AlignAll, aligned)
            : L.Format(L.AlignResult, aligned, Vm.Sequence.Count);
        ProgressOptions.Visibility = Show(s.ShowProgress);
        ExportButton.IsEnabled = Vm.Sequence.Count > 0 && !Vm.IsAlignPending;
        BackgroundBox.Visibility = Show(s.FitMode == FitMode.Fit || (s.AutoAlign && s.AlignEdges == AlignEdges.Background));
        DesignButton.IsEnabled = Vm.Sequence.Count > 0;

        // For H.264; H.265 stays below it.
        double megabytes = s.BitrateFor(VideoCodec.H264) / 8.0 * _player.Duration / 1_000_000;
        SizeText.Visibility = Show(_player.Duration > 0);
        SizeText.Text = L.Format(L.EstimatedSize, Math.Max(1, Math.Ceiling(megabytes)).ToString("N0", L.Culture));
        StatusText.Text = Vm.Timeline is not { Images.Count: > 0 } timeline ? ""
            : L.Format(L.StatusCount, Vm.Sequence.Count.ToString("N0", L.Culture), timeline.Images.Count.ToString("N0", L.Culture), Clock(_player.Duration));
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

    private void OnClearDates(object sender, RoutedEventArgs e) => Vm.ChangeTogether(() => Settings.FromDate = Settings.ToDate = null);
    private void OnClearManual(object sender, RoutedEventArgs e) => Vm.ClearManual();

    // ---- Folder, references and messages ----

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        BusyPanel.Visibility = Vm.BusyText is null ? Visibility.Collapsed : Visibility.Visible;
        BusyText.Text = Vm.BusyText ?? "";
        BusyBar.IsIndeterminate = Vm.BusyProgress == 0;
        BusyBar.Value = Vm.BusyProgress;
        CheckButton.IsEnabled = AddButton.IsEnabled = !Vm.IsAdding;
        DuplicateItem.IsEnabled = !Vm.IsAdding && Vm.Project is { IsEmpty: false }; // Without photos it is not saved.
        DeleteTimelineItem.IsEnabled = !Vm.IsAdding;
        (UndoButton.IsEnabled, RedoButton.IsEnabled) = (Vm.CanUndo, Vm.CanRedo);
        Saved.Show(Vm.SaveState, L);
        ReanalyzeButton.IsEnabled = Vm.BusyText is null;
        if (e.PropertyName is null or nameof(MainViewModel.Message)) ShowMessage();
        UpdateEmptyState();
    }

    private void OnSequenceChanged()
    {
        _player.SetSequence(Vm.Sequence);
        InView.Text = L.Format(L.InTimelapse, Vm.Sequence.Count);
        OutView.Text = L.Format(L.LeftOut, Vm.LeftOut.Count);
        CheckButton.Visibility = Vm.Project?.AllSources.Any(s => s.IsFolder) == true ? Visibility.Visible : Visibility.Collapsed;
        ShowPhotos();
        Transport.IsHitTestVisible = Vm.Sequence.Count > 0;
        Transport.Opacity = Vm.Sequence.Count > 0 ? 1 : 0.4;
        UpdateOptions();
        UpdateEmptyState();
        UpdateTransport();
    }

    private void OnAlignChanged()
    {
        UpdateOptions();
        _player.Redraw();
    }

    private bool ShowsLeftOut => ViewBar.SelectedItem == OutView;

    /// <summary>Fills the filmstrip with the photos in the timelapse or the ones that were left out.</summary>
    private void ShowPhotos()
    {
        var timeline = Vm.Timeline;
        _updating = true;
        Filmstrip.ItemsSource = (ShowsLeftOut ? Vm.LeftOut : Vm.Sequence)
            .Select(i => new FrameItem(i, L, Settings.DateSource, timeline?.IsNew(i) == true)).ToList();
        _updating = false;
        var action = ShowsLeftOut ? L.Include : L.Exclude;
        ManualButton.Content = ManualItem.Text = action;
        ManualButton.IsEnabled = false;
    }

    private void OnViewChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (!IsLoaded) return;
        ShowPhotos();
        _player.Seek(_player.Time); // Back to the timelapse when a left-out photo was showing.
    }

    private void UpdateEmptyState()
    {
        bool noMatch = Vm.Timeline is { Images.Count: > 0 };
        EmptyState.Visibility = Vm.Sequence.Count == 0 && Vm.BusyText is null ? Visibility.Visible : Visibility.Collapsed;
        bool missing = AllMissing;
        EmptyTitle.Text = missing ? L.AllMissingTitle : noMatch ? L.NoMatchTitle : L.EmptyProjectTitle;
        EmptyText.Text = missing ? L.AllMissingText : noMatch ? L.NoMatchText : L.EmptyProjectText;
        EmptyButton.Content = missing ? L.Relink : L.AddFolder;
        EmptyButton.Visibility = noMatch && !missing ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool AllMissing => Vm.Timeline is { Images.Count: > 0 } timeline && timeline.Images.TrueForAll(i => i.Missing);

    private void OnEmptyButton(object sender, RoutedEventArgs e)
    {
        if (AllMissing) OnRelink(sender, e);
        else OnAddFolder(sender, e);
    }

    private void OnReferencesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateOptions();

    private void OnProjectChanged()
    {
        NameText.Text = Vm.Project?.Name ?? "";
        var several = Vm.HasTimelines ? Visibility.Visible : Visibility.Collapsed;
        TimelineBox.Visibility = TimelineSeparator.Visibility = RenameTimelineItem.Visibility = DeleteTimelineItem.Visibility = several;
        if (Vm.Project is not { } project) return;
        _updating = true;
        TimelineBox.ItemsSource = project.Timelines.ConvertAll(t => project.Title(t, L));
        TimelineBox.SelectedIndex = project.Timelines.IndexOf(project.Current);
        _updating = false;
    }

    // ---- Timelines ----

    private void OnTimelineSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || Vm.Project is not { } project || TimelineBox.SelectedIndex is not (>= 0 and var i) || i >= project.Timelines.Count) return;
        var timeline = project.Timelines[i];
        // This page makes way for another one, which has to wait until the list has closed.
        DispatcherQueue.TryEnqueue(() => { if (Vm.Project == project) Vm.ShowTimeline(timeline); });
    }

    private async void OnNewTimelineFolder(object sender, RoutedEventArgs e)
    {
        if (await Pickers.FolderAsync(_window.AppWindow.Id) is { } folder) await _window.AddTimelinesAsync([folder]);
    }

    private async void OnNewTimelinePhotos(object sender, RoutedEventArgs e) =>
        await _window.AddTimelinesAsync(await Pickers.ImagesAsync(_window.AppWindow.Id));

    private async void OnRenameTimeline(object sender, RoutedEventArgs e)
    {
        if (Vm.Project is not { } project) return;
        var timeline = project.Current;
        _renaming = true;
        try { if (await RenameDialog.AskAsync(XamlRoot, L, project.Title(timeline, L), isTimeline: true) is { } name) Vm.RenameTimeline(timeline, name); }
        finally { _renaming = false; }
    }

    private void OnDeleteTimeline(object sender, RoutedEventArgs e) => Vm.DeleteTimeline(Vm.Timeline!);

    private void ShowMessage()
    {
        if (Vm.Message is not { } message)
        {
            MessageBar.IsOpen = false;
            return;
        }
        VideoActions.Visibility = message.Exported is null ? Visibility.Collapsed : Visibility.Visible;
        PlayVideoButton.Visibility = IsVideoFile(message.Exported) ? Visibility.Visible : Visibility.Collapsed;
        RelinkButton.Visibility = message.OffersRelink ? Visibility.Visible : Visibility.Collapsed;
        MessageBar.Severity = message.Kind switch
        {
            MessageKind.Success => InfoBarSeverity.Success,
            MessageKind.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        };
        MessageBar.Message = message.Text;
        MessageBar.IsOpen = true;
    }

    private void OnMessageClosed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (args.Reason == InfoBarCloseReason.CloseButton) Vm.Message = null;
    }

    private async void OnRename(object sender, RoutedEventArgs e)
    {
        _renaming = true;
        try { if (await RenameDialog.AskAsync(XamlRoot, L, Vm.Project!.Name) is { } name) Vm.Rename(name); }
        finally { _renaming = false; }
    }

    private void OnSaveDefaults(object sender, RoutedEventArgs e)
    {
        var defaults = Settings.Clone();
        defaults.FromDate = defaults.ToDate = null; // Belongs to these photos only.
        Vm.App.Defaults = defaults;
        AppData.SaveSettings(Vm.App);
        Vm.Message = new(MessageKind.Success, L.DefaultsSaved);
    }

    private async void OnDuplicate(object sender, RoutedEventArgs e)
    {
        _player.Pause();
        DuplicateItem.IsEnabled = false; // One copy at a time.
        try { await _window.OpenProjectAsync(await Vm.DuplicateAsync(Vm.Project!.Id, Vm.Project.Name)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            DuplicateItem.IsEnabled = true;
            Vm.Message = new(MessageKind.Error, $"{L.SaveFailed} {ex.Message}");
        }
    }

    private async void OnBackup(object sender, RoutedEventArgs e)
    {
        _player.Pause();
        if (await BackupActions.SaveAsync(Vm.Project!, _window, this, L) is { } message) Vm.Message = message;
    }

    private async void OnRelink(object sender, RoutedEventArgs e)
    {
        var project = Vm.Project!;
        await project.RefreshMissingAsync();
        if (!project.Items.Any(i => i.Missing)) Vm.Message = new(MessageKind.Info, L.RelinkNothing);
        else if (await Pickers.FolderAsync(_window.AppWindow.Id) is { } folder) await Vm.RelinkAsync(folder);
    }

    private void OnDesign(object sender, RoutedEventArgs e) => _window.ShowDesigner();

    private void OnCheckForNew(object sender, RoutedEventArgs e) => _ = Vm.CheckForNewAsync();

    private async void OnAddFolder(object sender, RoutedEventArgs e)
    {
        if (await Pickers.FolderAsync(_window.AppWindow.Id) is { } folder) await AddAsync([folder]);
    }

    private async void OnAddPhotos(object sender, RoutedEventArgs e) => await AddAsync(await Pickers.ImagesAsync(_window.AppWindow.Id));

    private Task AddAsync(IEnumerable<string> paths) =>
        Vm.SourcesFrom(paths) is { Count: > 0 } sources ? Vm.AddAsync(sources) : Task.CompletedTask;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!Vm.IsAdding && e.DataView.Contains(StandardDataFormats.StorageItems)) e.AcceptedOperation = DataPackageOperation.Link;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        await AddAsync(items.Select(i => i.Path));
    }

    private async void OnAddReference(object sender, RoutedEventArgs e)
    {
        var files = await Pickers.ImagesAsync(_window.AppWindow.Id);
        if (files.Count > 0) await Vm.AddReferencesAsync(files);
    }

    private async void OnRemoveReference(object sender, RoutedEventArgs e) =>
        await Vm.RemoveReferenceAsync((ImageItem)((FrameworkElement)sender).Tag);

    private async void OnRemoveAllReferences(object sender, RoutedEventArgs e) => await Vm.RemoveReferenceAsync(null);

    private async void OnReanalyze(object sender, RoutedEventArgs e) => await Vm.ReanalyzeAsync();

    // ---- Filmstrip ----

    private List<ImageItem> SelectedImages => Filmstrip.SelectedItems.Cast<FrameItem>().Select(f => f.Image).ToList();

    private void OnFilmstripSelection(object sender, SelectionChangedEventArgs e)
    {
        ManualButton.IsEnabled = Filmstrip.SelectedItems.Count > 0;
        if (_updating || Filmstrip.SelectedItems.Count != 1) return;
        _player.Pause();
        if (ShowsLeftOut)
        {
            _player.Inspect(((FrameItem)Filmstrip.SelectedItem).Image);
            return;
        }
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

    private void OnManual(object sender, RoutedEventArgs e) =>
        Vm.SetManual(SelectedImages, ShowsLeftOut ? ManualChoice.Include : ManualChoice.Exclude);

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
        if (!ShowsLeftOut && Filmstrip.Items.Count > _player.Index && Filmstrip.SelectedItems.Count <= 1 && Filmstrip.SelectedIndex != _player.Index)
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
        // A number box keeps the focus after a change, and its text box would only undo the text.
        if (!full && Shortcuts.UndoKey(e.Key) is { } undo && !Shortcuts.IsTyping(XamlRoot))
        {
            if (undo) Vm.Undo();
            else Vm.Redo();
        }
        else if (e.Key == VirtualKey.F11 && (full || Vm.Sequence.Count > 0)) ToggleFullScreen();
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
        PreviewArea.Margin = full ? new(0) : new(22, 0, 8, 0);
        PreviewArea.BorderThickness = new(full ? 0 : 1);
        PreviewArea.CornerRadius = new(full ? 0 : 8);
        if (full) PreviewArea.Background = new SolidColorBrush(Microsoft.UI.Colors.Black);
        else PreviewArea.ClearValue(Grid.BackgroundProperty); // Back to the style.
        Grid.SetRow(Transport, full ? 2 : 3);
        Transport.VerticalAlignment = full ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
        Transport.Margin = full ? new(24) : new(22, 8, 8, 4);
        Transport.Background = full ? new SolidColorBrush(Windows.UI.Color.FromArgb(200, 32, 32, 32)) : null;
        Transport.RequestedTheme = full ? ElementTheme.Dark : ElementTheme.Default;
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

    private void FillExportMenu()
    {
        void Header(string text) => ExportMenu.Items.Add(new MenuFlyoutItem { Text = text, IsEnabled = false, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        void Item(string text, ExportFormat format)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => _ = ExportAsync(format);
            ExportMenu.Items.Add(item);
        }
        Header(L.ExportVideos);
        Item(L.Codecs[0], ExportFormat.H264);
        Item(L.Codecs[1], ExportFormat.Hevc);
        ExportMenu.Items.Add(new MenuFlyoutSeparator());
        Header(L.ExportProjects);
        Item(L.ExportPremiere, ExportFormat.Premiere);
        Item(L.ExportFinalCut, ExportFormat.FinalCut);
    }

    private static bool IsVideoFile(string? path) => string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase);

    /// <summary>Asks for a file, or makes up a new name in the export folder when the user prefers that.</summary>
    private async Task<string?> ChooseExportPathAsync(ExportFormat format)
    {
        var project = Vm.Project!;
        var extension = format.Extension();
        var name = BackupActions.SafeFileName(Vm.HasTimelines ? $"{project.Name} - {project.Title(project.Current, L)}" : project.Name);
        var folder = Vm.App.ExportFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if (!Vm.App.AskExportLocation && Directory.Exists(folder))
        {
            var path = Path.Combine(folder, name + extension);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{name} ({n}){extension}");
            return path;
        }
        var picker = new FileSavePicker(_window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
            SuggestedFileName = name,
            DefaultFileExtension = extension,
        };
        if (Directory.Exists(Vm.App.ExportFolder)) picker.SuggestedFolder = Vm.App.ExportFolder;
        picker.FileTypeChoices.Add(format.IsVideo() ? L.VideoFile : L.ProjectFile, new List<string> { extension });
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private async Task ExportAsync(ExportFormat format)
    {
        if (await ChooseExportPathAsync(format) is not { } path) return;

        _player.Pause();
        Vm.Message = null;
        var bar = new ProgressBar { Maximum = 1, Width = 360 };
        var text = new TextBlock { Text = "0%" };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = format.IsVideo() ? L.Exporting : L.ExportingProject,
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

        var export = Vm.ExportAsync(path, format, progress);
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
            var done = format.IsVideo() ? L.ExportDone : L.ExportProjectDone;
            var message = skipped == 0 ? done : $"{done} {L.Format(L.ExportSkipped, skipped)}";
            Vm.Message = new(MessageKind.Success, $"{message} {path}", path);
        }
        catch (OperationCanceledException) { Vm.Message = new(MessageKind.Info, L.ExportCancelled); }
        catch (EncoderUnavailableException) { Vm.Message = new(MessageKind.Error, L.EncoderMissing); }
        catch (Exception ex) { Vm.Message = new(MessageKind.Error, $"{(format.IsVideo() ? L.ExportFailed : L.ExportProjectFailed)} {ex.Message}"); }
        finished = true;
        dialog.Hide();
        await showing;
    }

    private void OnPlayVideo(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Vm.Message?.Exported)) Process.Start(new ProcessStartInfo(Vm.Message.Exported) { UseShellExecute = true });
    }

    private void OnShowVideo(object sender, RoutedEventArgs e)
    {
        if (Vm.Message?.Exported is { } path) ShowInExplorer(path);
    }
}
