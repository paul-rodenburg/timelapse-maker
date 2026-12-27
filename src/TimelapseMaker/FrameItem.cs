using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>An image as shown in the filmstrip or the list of references.</summary>
public sealed partial class FrameItem(ImageItem image, Strings strings, DateSource dateSource, bool isNew = false) : ObservableObject
{
    public ImageItem Image { get; } = image;

    public string DateText { get; } = image.GetDate(dateSource).Date.ToString("g", strings.Culture);

    public string ScoreText { get; } = image.Similarity is { } s ? s.ToString("P0", strings.Culture) : "";

    public string Description => ScoreText == "" ? $"{Image.Name}\n{DateText}" : $"{Image.Name}\n{DateText}\n{ScoreText}";

    public string NewText { get; } = strings.New;
    public Microsoft.UI.Xaml.Visibility NewVisibility { get; } = isNew ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public string RemoveText { get; } = strings.RemoveReference;

    /// <summary>Loads when first read, so only for images that are actually displayed.</summary>
    public ImageSource? Thumbnail => ThumbnailLoader.GetOrRequest(this);

    private bool _requested;

    /// <summary>
    /// Loads the most recently requested thumbnails first, and remembers a limited number of them so that filtering
    /// and sorting do not load everything again. Runs on the UI thread, apart from the decoding.
    /// </summary>
    private static class ThumbnailLoader
    {
        private const double Height = 168; // Twice the displayed height, for high-DPI screens.
        private const int MaxCached = 400, MaxActive = 6;
        private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> CacheOrder = [];
        private static readonly Stack<FrameItem> Pending = [];
        private static int _active;

        public static ImageSource? GetOrRequest(FrameItem item)
        {
            if (Cache.TryGetValue(item.Image.Path, out var cached)) return cached;
            if (!item._requested)
            {
                item._requested = true;
                Pending.Push(item);
                if (_active < MaxActive) _ = RunAsync();
            }
            return null;
        }

        private static async Task RunAsync()
        {
            _active++;
            await Task.Yield(); // Never raise a change while the property is still being read.
            while (Pending.TryPop(out var item))
            {
                if (!Cache.ContainsKey(item.Image.Path)) await LoadAsync(item.Image.Path);
                item._requested = false;
                if (Cache.ContainsKey(item.Image.Path)) item.OnPropertyChanged(nameof(Thumbnail));
            }
            _active--;
        }

        private static async Task LoadAsync(string path)
        {
            try
            {
                var image = await Task.Run(async () =>
                {
                    var full = await ImageLoader.DecodeAsync(path, (_, h) => Height / h);
                    double scale = Math.Min(1, Height / full.Height);
                    return ImageLoader.Resize(full, Math.Max(1, (int)(full.Width * scale)), Math.Max(1, (int)(full.Height * scale)));
                });
                var bitmap = new WriteableBitmap(image.Width, image.Height);
                image.Pixels.CopyTo(bitmap.PixelBuffer);
                bitmap.Invalidate();
                if (Cache.TryAdd(path, bitmap)) CacheOrder.Enqueue(path);
                if (CacheOrder.Count > MaxCached) Cache.Remove(CacheOrder.Dequeue()); // Stays alive while displayed.
            }
            catch (Exception) { } // The file disappeared or is damaged: the date and tooltip remain.
        }
    }
}
