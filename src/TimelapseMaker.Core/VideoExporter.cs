using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Graphics.Canvas;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

namespace TimelapseMaker.Core;

/// <summary>Raised when Windows has no encoder for the chosen codec, resolution and frame rate.</summary>
public sealed class EncoderUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public static class VideoExporter
{
    private const int PrefetchCount = 6;

    /// <summary>Writes the timelapse to an MP4 file.</summary>
    /// <returns>The number of images that could not be read and were skipped over.</returns>
    public static async Task<int> ExportAsync(IReadOnlyList<ImageItem> images, TimelapseSettings settings,
        CultureInfo culture, string outputPath, IProgress<double>? progress = null, CancellationToken ct = default,
        bool allowHardware = true)
    {
        if (images.Count == 0) throw new ArgumentException("There are no images to export.", nameof(images));
        ct.ThrowIfCancellationRequested();

        // Write next to the target and move at the end, so a failed export never destroys an existing video.
        string partial = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath))!,
            $"{Path.GetFileNameWithoutExtension(outputPath)}.{Guid.NewGuid():N}.partial");
        try
        {
            int failed;
            try
            {
                if (!allowHardware) throw new EncoderUnavailableException("Hardware encoding is turned off.");
                failed = await Task.Run(() => EncodeAsync(images, settings, culture, partial, true, progress, ct), ct);
            }
            catch (EncoderUnavailableException)
            {
                // Graphics drivers differ in the sizes they support; Windows' own encoder may still manage.
                failed = await Task.Run(() => EncodeAsync(images, settings, culture, partial, false, progress, ct), ct);
            }
            File.Move(partial, outputPath, overwrite: true);
            return failed;
        }
        finally
        {
            try { File.Delete(partial); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<int> EncodeAsync(IReadOnlyList<ImageItem> images, TimelapseSettings s,
        CultureInfo culture, string path, bool hardware, IProgress<double>? progress, CancellationToken ct)
    {
        var (width, height) = s.FrameSize;
        int fps = s.Fps;
        var timeline = new Timeline(images, s);
        int frameCount = timeline.FrameCount(fps);

        using var device = new CanvasDevice();
        using var source = new FrameSource(device, images, s, culture, timeline);

        var input = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Nv12, (uint)width, (uint)height);
        input.FrameRate.Numerator = (uint)fps;
        input.FrameRate.Denominator = 1;
        TagColors(input);
        var stream = new MediaStreamSource(new VideoStreamDescriptor(input))
        {
            BufferTime = TimeSpan.Zero,
            CanSeek = false,
            Duration = Time(frameCount),
        };

        int frame = 0;
        Exception? error = null;
        TimeSpan Time(int f) => TimeSpan.FromTicks(f * TimeSpan.TicksPerSecond / fps);

        stream.SampleRequested += async (_, args) =>
        {
            var request = args.Request;
            var deferral = request.GetDeferral();
            try
            {
                if (error is null && !ct.IsCancellationRequested && frame < frameCount)
                {
                    var pixels = await source.RenderAsync(frame / (double)fps);
                    var sample = MediaStreamSample.CreateFromBuffer(pixels.AsBuffer(), Time(frame));
                    sample.Duration = Time(frame + 1) - Time(frame);
                    sample.KeyFrame = true;
                    request.Sample = sample;
                    frame++;
                    progress?.Report(frame / (double)frameCount);
                }
            }
            catch (Exception e) { error = e; } // No sample ends the stream; rethrown below.
            finally { deferral.Complete(); }
        };

        var video = s.Codec == VideoCodec.Hevc ? VideoEncodingProperties.CreateHevc() : VideoEncodingProperties.CreateH264();
        video.Width = (uint)width;
        video.Height = (uint)height;
        video.Bitrate = s.Bitrate;
        video.FrameRate.Numerator = (uint)fps;
        video.FrameRate.Denominator = 1;
        video.PixelAspectRatio.Numerator = video.PixelAspectRatio.Denominator = 1;
        TagColors(video);
        var profile = new MediaEncodingProfile
        {
            Container = new ContainerEncodingProperties { Subtype = MediaEncodingSubtypes.Mpeg4 },
            Video = video,
        };

        await using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
        using var output = file.AsRandomAccessStream();
        try
        {
            var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = hardware, AlwaysReencode = true };
            var prepared = await transcoder.PrepareMediaStreamSourceTranscodeAsync(stream, output, profile);
            if (!prepared.CanTranscode)
                throw new EncoderUnavailableException(prepared.FailureReason.ToString());
            await prepared.TranscodeAsync().AsTask(ct);
        }
        catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch (Exception) when (error is not null) { }
        catch (System.Runtime.InteropServices.COMException e) when ((uint)e.HResult >> 16 == 0xC00D)
        {
            throw new EncoderUnavailableException(e.Message, e); // 0xC00Dxxxx: Media Foundation
        }

        ct.ThrowIfCancellationRequested();
        if (error is not null) throw new InvalidOperationException(error.Message, error);
        if (frame < frameCount) throw new InvalidOperationException($"Encoder stopped at frame {frame} of {frameCount}.");
        return source.FailedImages;
    }

    /// <summary>
    /// States that the video is BT.709 limited range, matching <see cref="Nv12"/>. Left to itself, Windows converts
    /// with the BT.601 matrix while players assume BT.709 for HD, which visibly shifts colors.
    /// </summary>
    private static void TagColors(VideoEncodingProperties p)
    {
        p.Properties[new Guid("3e23d450-2c75-4d25-a00e-b91670d12327")] = 1u; // MF_MT_YUV_MATRIX: BT709
        p.Properties[new Guid("dbfbe4d7-0740-4ee0-8192-850ab0e21935")] = 2u; // MF_MT_VIDEO_PRIMARIES: BT709
        p.Properties[new Guid("5fb0fce9-be5c-4935-a811-ec838f8eed93")] = 5u; // MF_MT_TRANSFER_FUNCTION: 709
        p.Properties[new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11")] = 2u; // MF_MT_VIDEO_NOMINAL_RANGE: 16-235
    }

    /// <summary>Renders frames in order to NV12 pixels, reusing the result while the picture does not change.</summary>
    private sealed class FrameSource(CanvasDevice device, IReadOnlyList<ImageItem> images, TimelapseSettings s,
        CultureInfo culture, Timeline timeline) : IDisposable
    {
        private readonly FrameCache _cache = new(device, s.FrameSize.Width, s.FrameSize.Height, s);
        private readonly CanvasRenderTarget _target = new(device, s.FrameSize.Width, s.FrameSize.Height, 96);
        private readonly DateTime _first = images.Min(i => i.GetDate(s.DateSource).Date);
        // Taken now, because the project may be aligned again while the export runs.
        private readonly AlignPose?[] _poses = images.Select(i => i.Pose).ToArray();
        private readonly ProgressTrack? _progress = s.ShowProgress ? new(images, timeline, s, culture) : null;
        private readonly HashSet<int> _failed = [];
        private (TimelinePosition, double)? _last;
        private byte[] _pixels = [];
        private int _lastGood = -1;

        public int FailedImages => _failed.Count;

        public async Task<byte[]> RenderAsync(double seconds)
        {
            var position = timeline.At(seconds);
            double progress = _progress?.At(seconds) ?? 0;
            if ((position, progress) == _last) return _pixels;

            int index = position.Index;
            var window = Enumerable.Range(index, Math.Min(PrefetchCount, images.Count - index)).ToList();
            if (_lastGood >= 0 && _lastGood < index) window.Add(_lastGood);
            _cache.SetWindow(window.ConvertAll(i => images[i].Path));

            // An unreadable image repeats the previous one instead of flashing to black.
            var current = await _cache.GetAsync(images[index].Path);
            if (current is not null) _lastGood = index;
            else
            {
                _failed.Add(index);
                if (_lastGood >= 0) current = await _cache.GetAsync(images[_lastGood].Path);
            }
            CanvasBitmap? next = null;
            if (position.Blend > 0) next = await _cache.GetAsync(images[index + 1].Path);

            var dated = position.Blend >= 0.5f && next is not null ? images[index + 1]
                : _lastGood >= 0 ? images[_lastGood] : images[index];
            using (var ds = _target.CreateDrawingSession())
            {
                FrameRenderer.Draw(ds, s.FrameSize.Width, s.FrameSize.Height, s,
                    new(current, _poses[_lastGood >= 0 ? _lastGood : index]), new(next, next is null ? null : _poses[index + 1]), position.Blend,
                    s.Stamp.TextFor(dated.GetDate(s.DateSource).Date, _first, culture));
                _progress?.Draw(ds, s.FrameSize.Width, s.FrameSize.Height, progress);
            }
            _pixels = Nv12.FromBgra(_target.GetPixelBytes(), s.FrameSize.Width, s.FrameSize.Height);
            _last = (position, progress);
            return _pixels;
        }

        public void Dispose()
        {
            _cache.Dispose();
            _target.Dispose();
        }
    }
}
