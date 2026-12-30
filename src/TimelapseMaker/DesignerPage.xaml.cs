using System.ComponentModel;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TimelapseMaker.Core;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace TimelapseMaker;

/// <summary>Places and styles the date text on a real photo. Works on a copy until the user chooses Done.</summary>
public sealed partial class DesignerPage : UserControl, IPage
{
    private enum Grip { None, Move, Resize, Rotate }

    // In canvas pixels, so that the handles stay the same size at any zoom.
    private const float HandleRadius = 6, HitRadius = 14, RotateDistance = 30, SnapDistance = 8;
    private static readonly double[] SnapX = [0, 0.03, 0.5, 0.97, 1], SnapY = [0, 0.04, 0.5, 0.96, 1];

    private readonly MainViewModel _vm;
    private readonly MainWindow _window;
    private readonly PreviewPlayer _player;
    private readonly TimelapseSettings _draft;
    private readonly ProjectTimeline _timeline;
    private readonly List<Action> _refresh = [];
    private readonly History<string> _history; // The whole style as text.
    private bool _updating;

    private Stamp? _stamp; // As last drawn; used for its measurements only.
    private Grip _grip;
    private Vector2 _grabOffset, _grabCenter;
    private float _grabDistance;
    private double _grabSize;
    private double? _guideX, _guideY;

    public DesignerPage(MainViewModel vm, MainWindow window)
    {
        (_vm, _window, L) = (vm, window, vm.L);
        Language = L.Culture.Name;
        _timeline = vm.Timeline!;
        _draft = _timeline.Settings.Clone();
        _draft.ShowDate = true;
        _history = new(_draft.ToJson());
        InitializeComponent();
        _player = new PreviewPlayer(Canvas, _draft, L);
        _player.FrameDrawn += DrawHandles;
        ConnectControls();
        Loaded += OnLoaded;
    }

    public Strings L { get; }
    private StampStyle Look => _draft.Stamp;

    public void Detach()
    {
        Look.PropertyChanged -= OnStyleChanged;
        Bindings.StopTracking();
        _player.Dispose();
        Canvas.RemoveFromVisualTree();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Look.PropertyChanged += OnStyleChanged;
        _player.SetSequence(_vm.Sequence);
        ShowPhoto(_vm.CurrentIndex);
        RefreshControls();
        UpdateUndo();
        Canvas.Focus(FocusState.Programmatic);
    }

    // ---- Controls ----

    private void ConnectControls()
    {
        var sample = new DateTime(DateTime.Today.Year, 3, 31, 14, 5, 9); // Day above 12 shows which part is the month.
        foreach (var p in DateFormats.Patterns) DateFormatBox.Items.Add(DateFormats.Format(sample, p, L.Culture));
        DateFormatBox.Items.Add(L.CustomFormat);
        Connect(DateFormatBox, () => Look.DateFormatIndex, i => Look.DateFormatIndex = i);

        var fonts = CanvasTextFormat.GetSystemFontFamilies([L.Culture.Name, "en-US"]).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!fonts.Contains(Look.FontFamily)) fonts.Insert(0, Look.FontFamily);
        foreach (var font in fonts) FontBox.Items.Add(new ComboBoxItem { Content = font, FontFamily = new FontFamily(font) });
        Connect(FontBox, () => fonts.IndexOf(Look.FontFamily), i => Look.FontFamily = fonts[i]);

        Connect(TemplateBox, () => Look.Template, v => Look.Template = v);
        Connect(CustomFormatBox, () => Look.CustomDateFormat, v => Look.CustomDateFormat = v);
        Connect(UppercaseCheck, () => Look.Uppercase, v => Look.Uppercase = v);
        Connect(BoldCheck, () => Look.Bold, v => Look.Bold = v);
        Connect(ItalicCheck, () => Look.Italic, v => Look.Italic = v);
        Connect(BoxCheck, () => Look.Box, v => Look.Box = v, BoxOptions);
        Connect(OutlineCheck, () => Look.Outline, v => Look.Outline = v, OutlineOptions);
        Connect(ShadowCheck, () => Look.Shadow, v => Look.Shadow = v, ShadowOptions);
        Connect(RotationSlider, RotationText, L.Rotation, () => Look.Rotation, v => Look.Rotation = v);
        Connect(SizeSlider, SizeText, L.Size, () => Look.Size, v => Look.Size = v);
        Connect(LetterSpacingSlider, LetterSpacingText, L.LetterSpacing, () => Look.LetterSpacing, v => Look.LetterSpacing = v);
        Connect(BoxPaddingSlider, BoxPaddingText, L.BoxPadding, () => Look.BoxPadding, v => Look.BoxPadding = v);
        Connect(BoxRadiusSlider, BoxRadiusText, L.BoxRadius, () => Look.BoxRadius, v => Look.BoxRadius = v);
        Connect(OutlineWidthSlider, OutlineWidthText, L.OutlineWidth, () => Look.OutlineWidth, v => Look.OutlineWidth = v);
        Connect(ShadowStrengthSlider, ShadowStrengthText, L.ShadowStrength, () => Look.ShadowStrength, v => Look.ShadowStrength = v);
        Connect(ColorButton, ColorSwatch, () => Look.Color, v => Look.Color = v);
        Connect(BoxColorButton, BoxColorSwatch, () => Look.BoxColor, v => Look.BoxColor = v);
        Connect(OutlineColorButton, OutlineColorSwatch, () => Look.OutlineColor, v => Look.OutlineColor = v);
        _refresh.Add(() =>
        {
            CustomFormatPanel.Visibility = Look.DateFormatIndex == DateFormats.CustomIndex ? Visibility.Visible : Visibility.Collapsed;
            CustomFormatText.Text = DateFormats.IsValid(Look.CustomDateFormat) ? L.CustomFormatHelp : L.CustomFormatInvalid;
        });
    }

    private void Connect(ComboBox box, Func<int> get, Action<int> set)
    {
        box.SelectionChanged += (_, _) => { if (!_updating && box.SelectedIndex >= 0) set(box.SelectedIndex); };
        _refresh.Add(() => box.SelectedIndex = get());
    }

    private void Connect(TextBox box, Func<string> get, Action<string> set)
    {
        // The text box uses \r for new lines, and rewriting equal text would move the caret.
        box.TextChanged += (_, _) => { if (!_updating) set(box.Text.Replace('\r', '\n')); };
        _refresh.Add(() => { if (box.Text.Replace('\r', '\n') != get()) box.Text = get(); });
    }

    private void Connect(CheckBox box, Func<bool> get, Action<bool> set, FrameworkElement? options = null)
    {
        box.Click += (_, _) => set(box.IsChecked == true);
        _refresh.Add(() =>
        {
            box.IsChecked = get();
            if (options is not null) options.Visibility = get() ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private void Connect(Slider slider, TextBlock label, string template, Func<double> get, Action<double> set)
    {
        slider.ValueChanged += (_, e) => { if (!_updating) set(e.NewValue); };
        _refresh.Add(() =>
        {
            slider.Value = get();
            label.Text = L.Format(template, get().ToString("0.#", L.Culture));
            AutomationProperties.SetName(slider, label.Text);
        });
    }

    private void Connect(Button button, Border swatch, Func<Color> get, Action<Color> set)
    {
        var picker = new ColorPicker { IsAlphaEnabled = true, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false };
        picker.ColorChanged += (_, e) => { if (!_updating) set(e.NewColor); };
        button.Flyout = new Flyout { Content = picker, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Left };
        _refresh.Add(() =>
        {
            if (picker.Color != get()) picker.Color = get();
            swatch.Background = new SolidColorBrush(get());
        });
    }

    private void OnStyleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_updating) return;
        RefreshControls();
        _player.Redraw();
        Record(e.PropertyName);
    }

    // ---- Undo ----

    private string WithKey(string text, string key) => $"{text} ({key})";

    private void Record(string? kind)
    {
        _history.Record(_draft.ToJson(), kind);
        UpdateUndo();
    }

    private void UpdateUndo() => (UndoButton.IsEnabled, RedoButton.IsEnabled) = (_history.CanUndo, _history.CanRedo);

    private void OnUndo(object sender, RoutedEventArgs e) => Restore(_history.Undo(_draft.ToJson()));
    private void OnRedo(object sender, RoutedEventArgs e) => Restore(_history.Redo(_draft.ToJson()));

    private void Restore(string? state)
    {
        if (state is null) return;
        _updating = true;
        Look.CopyFrom(TimelapseSettings.FromJson(state).Stamp);
        _updating = false;
        RefreshControls();
        UpdateUndo();
        _player.Redraw();
    }

    private void OnShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_grip != Grip.None || Shortcuts.IsTyping(XamlRoot)) return; // A text box has its own undo.
        args.Handled = true;
        if (sender.Key == VirtualKey.Y || sender.Modifiers.HasFlag(VirtualKeyModifiers.Shift)) OnRedo(this, new());
        else OnUndo(this, new());
    }

    private void RefreshControls()
    {
        _updating = true;
        foreach (var refresh in _refresh) refresh();
        _updating = false;
    }

    /// <summary>Makes several changes with a single update of the screen.</summary>
    /// <param name="kind">Quick changes of the same kind become one step to undo.</param>
    private void Change(Action change, string? kind = null)
    {
        _updating = true;
        change();
        _updating = false;
        RefreshControls();
        _player.Redraw();
        Record(kind);
    }

    private void OnInsert(object sender, RoutedEventArgs e)
    {
        int at = TemplateBox.SelectionStart;
        var text = (string)((Button)sender).Tag;
        TemplateBox.Text = TemplateBox.Text.Remove(at, TemplateBox.SelectionLength).Insert(at, text);
        TemplateBox.Focus(FocusState.Programmatic);
        TemplateBox.SelectionStart = at + text.Length;
    }

    private void OnPlace(object sender, RoutedEventArgs e)
    {
        int place = int.Parse((string)((Button)sender).Tag);
        Change(() => (Look.X, Look.Y) = (new[] { 0.03, 0.5, 0.97 }[place % 3], new[] { 0.04, 0.5, 0.96 }[place / 3]));
    }

    /// <summary>Applies a ready-made look, keeping the text itself, its place and its size.</summary>
    private void OnStyle(object sender, RoutedEventArgs e)
    {
        static Color Argb(uint v) => Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        var look = ((Button)sender).Tag switch
        {
            "Clean" => new StampStyle { FontFamily = "Segoe UI", Bold = false, Box = false, Shadow = true, LetterSpacing = 4 },
            "Camera" => new StampStyle { FontFamily = "Consolas", Bold = true, Box = false, Color = Argb(0xFFFF9A2E), Shadow = true, ShadowStrength = 90, LetterSpacing = 6 },
            "Bold" => new StampStyle { FontFamily = "Arial Black", Bold = true, Box = false, Outline = true, OutlineWidth = 14, Uppercase = true },
            _ => new StampStyle(),
        };
        Change(() =>
        {
            (look.Template, look.DateFormatIndex, look.CustomDateFormat) = (Look.Template, Look.DateFormatIndex, Look.CustomDateFormat);
            (look.X, look.Y, look.Rotation, look.Size) = (Look.X, Look.Y, Look.Rotation, Look.Size);
            Look.CopyFrom(look);
        });
    }

    // ---- Photo and closing ----

    private void ShowPhoto(int index)
    {
        _player.SeekToImage(index);
        PhotoText.Text = $"{_player.Index + 1} / {_vm.Sequence.Count}";
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => ShowPhoto((_player.Index - 1 + _vm.Sequence.Count) % _vm.Sequence.Count);
    private void OnNext(object sender, RoutedEventArgs e) => ShowPhoto((_player.Index + 1) % _vm.Sequence.Count);

    private void OnCancel(object sender, RoutedEventArgs e) => _window.ShowProject();

    private void OnDone(object sender, RoutedEventArgs e)
    {
        Look.Repair();
        _vm.ChangeTogether(() => (_timeline.Settings.Stamp, _timeline.Settings.ShowDate) = (Look.Clone(), true));
        _vm.CurrentIndex = _player.Index;
        _window.ShowProject();
    }

    // ---- Direct manipulation ----

    private Vector2 ToFrame(Point p)
    {
        var (scale, offset) = _player.View;
        return scale <= 0 ? default : (new Vector2((float)p.X, (float)p.Y) - offset) / scale;
    }

    /// <summary>The corners of the text box in frame units, and the rotate handle above or, near the top edge, below it.</summary>
    private static (Vector2[] Corners, Vector2 Anchor, Vector2 Rotate) HandlesOf(Stamp s, float view)
    {
        var corners = new[] { new Vector2(0, 0), new(s.Width, 0), new(s.Width, s.Height), new(0, s.Height) };
        for (int i = 0; i < 4; i++) corners[i] = Vector2.Transform(corners[i], s.Transform);
        Vector2 top = (corners[0] + corners[1]) / 2, bottom = (corners[2] + corners[3]) / 2;
        var up = Vector2.Normalize(top - bottom) * RotateDistance / view;
        return (top + up).Y < HandleRadius / view ? (corners, bottom, bottom - up) : (corners, top, top + up);
    }

    private Grip GripAt(Vector2 p)
    {
        float view = _player.View.Scale;
        if (_stamp is not { } s || view <= 0) return Grip.None;
        var (corners, _, rotate) = HandlesOf(s, view);
        if (Vector2.Distance(p, rotate) * view < HitRadius) return Grip.Rotate;
        if (corners.Any(c => Vector2.Distance(p, c) * view < HitRadius)) return Grip.Resize;
        Matrix3x2.Invert(s.Transform, out var inverse);
        var local = Vector2.Transform(p, inverse);
        return local.X >= 0 && local.Y >= 0 && local.X <= s.Width && local.Y <= s.Height ? Grip.Move : Grip.None;
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        Canvas.Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(Canvas);
        var p = ToFrame(point.Position);
        if (point.PointerDeviceType == PointerDeviceType.Mouse && !point.Properties.IsLeftButtonPressed) return;
        _grip = GripAt(p);
        if (_grip == Grip.None) return;
        _grabCenter = _stamp!.Center;
        _grabOffset = p - _grabCenter;
        _grabDistance = Math.Max(1, _grabOffset.Length());
        _grabSize = Look.Size * _stamp.Scale; // What is visible, when a large text had to shrink.
        Canvas.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var p = ToFrame(e.GetCurrentPoint(Canvas).Position);
        ProtectedCursor = InputSystemCursor.Create((_grip == Grip.None ? GripAt(p) : _grip) switch
        {
            Grip.Move => InputSystemCursorShape.SizeAll,
            Grip.Resize => InputSystemCursorShape.Cross,
            Grip.Rotate => InputSystemCursorShape.Hand,
            _ => InputSystemCursorShape.Arrow,
        });
        if (_stamp is not { } s) return;
        bool free = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift); // Shift switches snapping off.
        switch (_grip)
        {
            case Grip.Move:
                var (x, y) = s.PositionFor(p - _grabOffset);
                float view = _player.View.Scale;
                _guideX = free ? null : Snap(ref x, SnapX, (s.Picture.Width - s.BoundsWidth) * view);
                _guideY = free ? null : Snap(ref y, SnapY, (s.Picture.Height - s.BoundsHeight) * view);
                Change(() => (Look.X, Look.Y) = (x, y), "move");
                break;
            case Grip.Resize:
                double size = _grabSize * (p - _grabCenter).Length() / _grabDistance;
                if (s.Scale < 1) size = Math.Min(size, Look.Size * s.Scale); // It already fills the picture.
                Look.Size = Math.Round(Math.Clamp(size, StampStyle.MinSize, StampStyle.MaxSize), 1);
                break;
            case Grip.Rotate:
                var direction = p - s.Center;
                var (_, anchor, handle) = HandlesOf(s, _player.View.Scale);
                // Turn by the angle between the handle as drawn and the pointer.
                var from = handle - s.Center;
                double turn = (Math.Atan2(direction.Y, direction.X) - Math.Atan2(from.Y, from.X)) * 180 / Math.PI;
                double angle = Math.IEEERemainder(s.Radians * 180 / Math.PI + turn, 360);
                double near = Math.Round(angle / 15) * 15;
                Look.Rotation = !free && Math.Abs(angle - near) < 3 ? near : Math.Round(angle);
                break;
        }
    }

    private static double? Snap(ref double value, double[] targets, double freePixels)
    {
        foreach (var target in targets)
            if (Math.Abs(value - target) * freePixels < SnapDistance) return value = target;
        return null;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_grip == Grip.None) return;
        _grip = Grip.None;
        _guideX = _guideY = null;
        Canvas.ReleasePointerCaptures();
        _player.Redraw();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_grip == Grip.None) ProtectedCursor = null;
    }

    private void OnCanvasKey(object sender, KeyRoutedEventArgs e)
    {
        const double step = 0.01;
        switch (e.Key)
        {
            case VirtualKey.Left: Look.X = Math.Max(0, Look.X - step); break;
            case VirtualKey.Right: Look.X = Math.Min(1, Look.X + step); break;
            case VirtualKey.Up: Look.Y = Math.Max(0, Look.Y - step); break;
            case VirtualKey.Down: Look.Y = Math.Min(1, Look.Y + step); break;
            case VirtualKey.Add or (VirtualKey)187: Look.Size = Math.Min(StampStyle.MaxSize, Look.Size + 0.5); break;
            case VirtualKey.Subtract or (VirtualKey)189: Look.Size = Math.Max(StampStyle.MinSize, Look.Size - 0.5); break;
            default: return;
        }
        e.Handled = true;
    }

    private void DrawHandles(CanvasDrawingSession ds, Rect picture, string text)
    {
        float view = _player.View.Scale;
        var (w, h) = _draft.FrameSize;
        if (string.IsNullOrWhiteSpace(text)) { _stamp = null; return; }
        using (var stamp = new Stamp(ds, new Rect(0, 0, w, h), picture, Look, text)) _stamp = stamp;

        var accent = (Color)Application.Current.Resources["SystemAccentColor"];
        float line = 1.5f / view;
        if (_guideX is { } gx)
        {
            // At the edges the guide follows the side of the text; in the middle its center.
            float x = _stamp.Center.X + (gx < 0.4 ? -1 : gx > 0.6 ? 1 : 0) * (float)_stamp.BoundsWidth / 2;
            ds.DrawLine(x, (float)picture.Top, x, (float)picture.Bottom, accent, line);
        }
        if (_guideY is { } gy)
        {
            float y = _stamp.Center.Y + (gy < 0.4 ? -1 : gy > 0.6 ? 1 : 0) * (float)_stamp.BoundsHeight / 2;
            ds.DrawLine((float)picture.Left, y, (float)picture.Right, y, accent, line);
        }

        var (corners, anchor, rotate) = HandlesOf(_stamp, view);
        for (int i = 0; i < 4; i++) ds.DrawLine(corners[i], corners[(i + 1) % 4], accent, line);
        ds.DrawLine(anchor, rotate, accent, line);
        foreach (var p in corners.Append(rotate))
        {
            ds.FillCircle(p, HandleRadius / view, Microsoft.UI.Colors.White);
            ds.DrawCircle(p, HandleRadius / view, accent, line);
        }
    }
}
