using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using TimelapseMaker.Core;
using Windows.Foundation;

namespace TimelapseMaker;

/// <summary>Plays the sequence on a canvas, using the same timing and drawing code as the export.</summary>
public sealed class PreviewPlayer
{
    private const int Ahead = 10;
    private const double LongEdge = 2560;

    private readonly CanvasControl _canvas;
    private readonly TimelapseSettings _settings;
    private readonly Strings _strings;
    private readonly Stopwatch _clock = new();
    private IReadOnlyList<ImageItem> _sequence = [];
    private Timeline _timeline;
    private FrameCache? _cache;
    private TimelinePosition _shown;
    private int _windowIndex = -1;

    public PreviewPlayer(CanvasControl canvas, TimelapseSettings settings, Strings strings)
    {
        (_canvas, _settings, _strings) = (canvas, settings, strings);
        _timeline = new(0, settings);
        canvas.CreateResources += (_, _) => ResetCache(); // Also raised after the graphics device was lost.
        canvas.Draw += Draw;
    }

    public event Action? StateChanged;

    public bool IsPlaying { get; private set; }
    public double Time { get; private set; }
    public double Duration => _timeline.Duration;
    public int Index => _shown.Index;

    /// <summary>Replaces the images, staying on the image that is currently shown when it is still included.</summary>
    public void SetSequence(IReadOnlyList<ImageItem> sequence)
    {
        var current = _shown.Index < _sequence.Count ? _sequence[_shown.Index] : null;
        _sequence = sequence;
        _timeline = new(sequence.Count, _settings);
        int index = current is null ? 0 : Math.Max(0, sequence.ToList().IndexOf(current));
        if (sequence.Count == 0) Pause();
        _windowIndex = -1;
        SeekToImage(index);
    }

    /// <summary>Applies changed timing settings while keeping the current image.</summary>
    public void UpdateTiming()
    {
        _timeline = new(_sequence.Count, _settings);
        SeekToImage(_shown.Index);
    }

    public void ResetCache()
    {
        _cache?.Dispose();
        _cache = null;
        if (!_canvas.ReadyToDraw && _canvas.Device is null) return;
        var (w, h) = _settings.FrameSize;
        double scale = LongEdge / Math.Max(w, h);
        _cache = new FrameCache(_canvas.Device, (int)(w * scale), (int)(h * scale), _settings.FitMode);
        _windowIndex = -1;
        Seek(Time);
    }

    public void Redraw() => _canvas.Invalidate();

    public void TogglePlay()
    {
        if (IsPlaying) Pause();
        else Play();
    }

    public void Play()
    {
        if (IsPlaying || _sequence.Count == 0) return;
        if (Time >= Duration - 0.01) Seek(0);
        IsPlaying = true;
        _clock.Restart();
        CompositionTarget.Rendering += Tick;
        StateChanged?.Invoke();
    }

    public void Pause()
    {
        if (!IsPlaying) return;
        IsPlaying = false;
        CompositionTarget.Rendering -= Tick;
        StateChanged?.Invoke();
    }

    public void Step(int direction)
    {
        if (_sequence.Count == 0) return;
        Pause();
        SeekToImage((_shown.Index + direction + _sequence.Count) % _sequence.Count);
    }

    public void SeekToImage(int index) => Seek(_timeline.StartOf(Math.Clamp(index, 0, Math.Max(0, _sequence.Count - 1))));

    public async void Seek(double time)
    {
        Time = Math.Clamp(time, 0, Duration);
        var position = _timeline.At(Time);
        _shown = position;
        LoadAround(position.Index);
        _canvas.Invalidate();
        StateChanged?.Invoke();

        // Draw again once the pictures have arrived, unless the user moved on by then.
        if (_cache is not { } cache || _sequence.Count == 0) return;
        try
        {
            await cache.GetAsync(_sequence[position.Index].Path);
            if (position.Blend > 0 && cache == _cache && _shown == position)
                await cache.GetAsync(_sequence[position.Index + 1].Path);
        }
        catch (Exception) { return; } // Cancelled by a newer seek.
        if (cache == _cache && _shown == position) _canvas.Invalidate();
    }

    public void Dispose()
    {
        Pause();
        _cache?.Dispose();
        _cache = null;
    }

    private void Tick(object? sender, object e)
    {
        double elapsed = Math.Min(_clock.Elapsed.TotalSeconds, 0.25);
        _clock.Restart();
        double time = Time + elapsed;
        bool ended = time >= Duration;
        if (ended) time = _settings.Loop ? 0 : Duration;

        var position = _timeline.At(time);
        LoadAround(position.Index);
        // Wait for slow images instead of skipping them.
        if (!IsReady(position.Index) || (position.Blend > 0 && !IsReady(position.Index + 1))) return;
        Time = time;
        if (position != _shown)
        {
            _shown = position;
            _canvas.Invalidate();
        }
        if (ended && !_settings.Loop) Pause();
        StateChanged?.Invoke();
    }

    private bool IsReady(int index) => _cache?.IsReady(_sequence[index].Path) == true;

    private void LoadAround(int index)
    {
        if (_cache is null || _sequence.Count == 0 || index == _windowIndex) return;
        _windowIndex = index;
        var window = new List<int> { index };
        for (int i = 1; i <= Ahead; i++)
            if (index + i < _sequence.Count) window.Add(index + i);
            else if (_settings.Loop) window.Add((index + i) % _sequence.Count);
        if (index > 0) window.Add(index - 1);
        window.Add(_shown.Index); // Still on screen until the new image is ready.
        _cache.SetWindow(window.Distinct().Select(i => _sequence[i].Path).ToList());
    }

    private void Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (_cache is null || _shown.Index >= _sequence.Count) return;
        var ds = args.DrawingSession;
        var (w, h) = _settings.FrameSize;
        float scale = (float)Math.Min(sender.ActualWidth / w, sender.ActualHeight / h);
        if (scale <= 0) return;
        ds.Transform = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(
            (float)(sender.ActualWidth - w * scale) / 2, (float)(sender.ActualHeight - h * scale) / 2);

        // Like the export, an unreadable image keeps showing the one before it.
        int index = _shown.Index;
        var current = _cache.TryGet(_sequence[index].Path);
        if (current is null && IsReady(index) && index > 0 && _cache.TryGet(_sequence[index - 1].Path) is { } before)
            (current, index) = (before, index - 1);
        var next = _shown.Blend > 0 ? _cache.TryGet(_sequence[_shown.Index + 1].Path) : null;
        if (next is not null && _shown.Blend >= 0.5f) index = _shown.Index + 1;
        FrameRenderer.Draw(ds, w, h, _settings, current, next, _shown.Blend,
            _sequence[index].GetDate(_settings.DateSource).Date, _strings.Culture);
    }
}
