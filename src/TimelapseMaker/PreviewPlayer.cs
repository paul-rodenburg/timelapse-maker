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
    private ProgressTrack? _progress;
    private FrameCache? _cache;
    private TimelinePosition _shown;
    private int _windowIndex = -1;
    private DateTime _first;
    private ImageItem? _inspected;

    public PreviewPlayer(CanvasControl canvas, TimelapseSettings settings, Strings strings)
    {
        (_canvas, _settings, _strings) = (canvas, settings, strings);
        _timeline = new(0, settings);
        canvas.CreateResources += (_, _) => ResetCache(); // Also raised after the graphics device was lost.
        canvas.Draw += Draw;
    }

    public event Action? StateChanged;

    /// <summary>Raised after a frame was drawn, in frame units, with the area of the picture and the date text.</summary>
    public event Action<CanvasDrawingSession, Rect, string>? FrameDrawn;

    public bool IsPlaying { get; private set; }
    public double Time { get; private set; }
    public double Duration => _timeline.Duration;
    public int Index => _shown.Index;

    /// <summary>Replaces the images, staying on the image that is currently shown when it is still included.</summary>
    public void SetSequence(IReadOnlyList<ImageItem> sequence)
    {
        var current = _shown.Index < _sequence.Count ? _sequence[_shown.Index] : null;
        _sequence = sequence;
        _first = sequence.Count == 0 ? default : sequence.Min(i => i.GetDate(_settings.DateSource).Date);
        ResetTimeline();
        int index = current is null ? 0 : Math.Max(0, sequence.ToList().IndexOf(current));
        if (sequence.Count == 0) Pause();
        _windowIndex = -1;
        SeekToImage(index);
    }

    /// <summary>Applies changed timing settings while keeping the current image.</summary>
    public void UpdateTiming()
    {
        ResetTimeline();
        SeekToImage(_shown.Index);
    }

    private void ResetTimeline()
    {
        _timeline = new(_sequence, _settings);
        ResetProgress();
    }

    /// <summary>Applies changes to the progress bar.</summary>
    public void ResetProgress()
    {
        _progress = _settings.ShowProgress ? new(_sequence, _timeline, _settings, _strings.Culture) : null;
        Redraw();
    }

    public void ResetCache()
    {
        _cache?.Dispose();
        _cache = null;
        if (!_canvas.ReadyToDraw && _canvas.Device is null) return;
        var (w, h) = _settings.FrameSize;
        double scale = LongEdge / Math.Max(w, h);
        _cache = new FrameCache(_canvas.Device, (int)(w * scale), (int)(h * scale), _settings);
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
        if (_inspected is not null) Seek(Time);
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

    /// <summary>Shows one photo that is not in the sequence, until the next seek or playback.</summary>
    public async void Inspect(ImageItem image)
    {
        Pause();
        _inspected = image;
        if (_cache is not { } cache) return;
        _windowIndex = -1;
        cache.SetWindow([image.Path]);
        try { await cache.GetAsync(image.Path); }
        catch (Exception) { return; } // Replaced by a newer choice.
        if (cache == _cache) _canvas.Invalidate();
    }

    /// <summary>Scale from frame units to the canvas, and the offset of the frame on it.</summary>
    public (float Scale, Vector2 Offset) View
    {
        get
        {
            var (w, h) = _settings.FrameSize;
            float scale = (float)Math.Max(0, Math.Min(_canvas.ActualWidth / w, _canvas.ActualHeight / h));
            return (scale, new((float)(_canvas.ActualWidth - w * scale) / 2, (float)(_canvas.ActualHeight - h * scale) / 2));
        }
    }

    public async void Seek(double time)
    {
        _inspected = null;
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
        if (position != _shown || _progress is not null)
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
        if (_cache is null) return;
        var ds = args.DrawingSession;
        var (w, h) = _settings.FrameSize;
        var (scale, offset) = View;
        if (scale <= 0) return;
        ds.Transform = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(offset);
        if (_inspected is not null)
        {
            FrameRenderer.Draw(ds, w, h, _settings, new(_cache.TryGet(_inspected.Path)), default, 0, TextFor(_inspected));
            return;
        }
        if (_shown.Index >= _sequence.Count) return;

        // Like the export, an unreadable image keeps showing the one before it.
        int index = _shown.Index;
        var current = _cache.TryGet(_sequence[index].Path);
        if (current is null && IsReady(index) && index > 0 && _cache.TryGet(_sequence[index - 1].Path) is { } before)
            (current, index) = (before, index - 1);
        var pose = _sequence[index].Pose;
        var next = _shown.Blend > 0 ? _cache.TryGet(_sequence[_shown.Index + 1].Path) : null;
        if (next is not null && _shown.Blend >= 0.5f) index = _shown.Index + 1;
        var text = TextFor(_sequence[index]);
        FrameRenderer.Draw(ds, w, h, _settings, new(current, pose), new(next, next is null ? null : _sequence[_shown.Index + 1].Pose), _shown.Blend, text);
        _progress?.Draw(ds, w, h, _progress.At(Time));
        if (FrameDrawn is { } drawn)
            drawn(ds, FrameRenderer.PictureArea(new(0, 0, w, h), _settings, _shown.Blend >= 0.5f && next is not null ? next : current), text);
    }

    private string TextFor(ImageItem image) =>
        _settings.Stamp.TextFor(image.GetDate(_settings.DateSource).Date, _first, _strings.Culture);
}
