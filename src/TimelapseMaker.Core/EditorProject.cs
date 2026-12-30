using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TimelapseMaker.Core;

/// <summary>What the app can export: a finished video, or a project file for a video editor that uses the original photos.</summary>
public enum ExportFormat { H264, Hevc, Premiere, FinalCut }

/// <summary>
/// Writes a timelapse as a project for video editors. The same as in the macOS app. The photos stay where they are.
/// Order, timing, crossfades and the size of the frame and photos come along. What this app draws itself does not.
/// </summary>
public static class EditorProject
{
    internal sealed record Photo(string Path, int Width, int Height);

    /// <summary>
    /// A photo from one edit point to the next, in frames. The transition lies half on each side of the edit point at its end.
    /// </summary>
    internal readonly record struct Clip(int Photo, int Start, int End, int Transition);

    public static bool IsVideo(this ExportFormat format) => format is ExportFormat.H264 or ExportFormat.Hevc;
    public static string Extension(this ExportFormat format) => format.IsVideo() ? ".mp4" : format == ExportFormat.Premiere ? ".xml" : ".fcpxml";

    /// <returns>The number of photos that could not be read and were left out.</returns>
    public static async Task<int> ExportAsync(IReadOnlyList<ImageItem> images, TimelapseSettings settings, ExportFormat format, string outputPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var timeline = new Timeline(images, settings);
        var paths = images.Select(i => i.Path).ToList(); // They may change in the meantime.
        var photos = new Photo?[paths.Count];
        int done = 0;
        await Parallel.ForEachAsync(Enumerable.Range(0, paths.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
            async (i, _) =>
            {
                try
                {
                    var (width, height) = await ImageLoader.SizeAsync(paths[i]);
                    if (width > 0 && height > 0) photos[i] = new(paths[i], width, height);
                }
                catch (Exception) { } // Codecs report damaged files with many different exception types.
                progress?.Report((double)Interlocked.Increment(ref done) / paths.Count);
            });
        if (Array.TrueForAll(photos, p => p is null)) throw new IOException("None of the photos can be read.");
        var document = Document(format, Path.GetFileNameWithoutExtension(outputPath), photos, timeline, settings);
        var partial = $"{outputPath}.{Guid.NewGuid():N}.partial";
        try
        {
            await Task.Run(() => document.Save(partial), ct);
            File.Move(partial, outputPath, overwrite: true);
        }
        finally { File.Delete(partial); }
        return photos.Count(p => p is null);
    }

    /// <summary>Photos that are not on screen for a whole frame, or could not be read, are left out.</summary>
    internal static List<Clip> Clips(IReadOnlyList<Photo?> photos, Timeline timeline, TimelapseSettings s)
    {
        int total = timeline.FrameCount(s.Fps);
        var clips = new List<Clip>();
        var shown = Enumerable.Range(0, photos.Count).Where(i => photos[i] is not null).ToList();
        // The first frame at which the exported video shows a photo.
        int First(int n) => n == 0 ? 0 : n == shown.Count ? total
            : Math.Min(total, (int)Math.Ceiling((timeline.StartOf(shown[n]) - 1e-6) * s.Fps - 1e-9));
        for (int n = 0; n < shown.Count; n++)
            if (First(n + 1) > First(n)) clips.Add(new(shown[n], First(n), First(n + 1), 0));
        if (s.Transition == Transition.None) return clips;

        // The app ends a crossfade when the next photo starts. Editors want it around the edit point, so that moves back by half.
        int half = (int)(Math.Max(0, s.TransitionSeconds) * s.Fps + 1e-6) / 2;
        for (int n = 0; n + 1 < clips.Count; n++)
        {
            // How long the photo is on screen in the app, before its edit points moved.
            int length = clips[n].End - clips[n].Start - (n == 0 ? 0 : clips[n - 1].Transition / 2);
            int mine = Math.Min(half, length / 2);
            clips[n] = clips[n] with { End = clips[n].End - mine, Transition = mine * 2 };
            clips[n + 1] = clips[n + 1] with { Start = clips[n + 1].Start - mine };
        }
        return clips;
    }

    internal static XDocument Document(ExportFormat format, string name, IReadOnlyList<Photo?> photos, Timeline timeline, TimelapseSettings s)
    {
        var clips = Clips(photos, timeline, s).ConvertAll(c => (Clip: c, Photo: photos[c.Photo]!));
        int total = timeline.FrameCount(s.Fps);
        name = Valid(name);
        var root = format == ExportFormat.FinalCut ? FinalCut(name, clips, total, s) : Premiere(name, clips, total, s);
        return new(new XDeclaration("1.0", "UTF-8", null), new XDocumentType(root.Name.LocalName, null, null, null), root);
    }

    /// <summary>The XML of Final Cut Pro 7, which Premiere Pro and DaVinci Resolve import.</summary>
    private static XElement Premiere(string name, List<(Clip Clip, Photo Photo)> clips, int total, TimelapseSettings s)
    {
        var (width, height) = s.FrameSize;
        XElement Rate() => new("rate", new XElement("timebase", s.Fps), new XElement("ntsc", "FALSE"));
        var track = new XElement("track");
        for (int n = 0; n < clips.Count; n++)
        {
            var (clip, photo) = clips[n];
            var file = Valid(Path.GetFileName(photo.Path));
            int before = n == 0 ? 0 : clips[n - 1].Clip.Transition;
            double across = (double)width / photo.Width, down = (double)height / photo.Height;
            double scale = 100 * (s.FitMode == FitMode.Fill ? Math.Max(across, down) : Math.Min(across, down));
            track.Add(new XElement("clipitem", new XAttribute("id", $"clipitem-{n + 1}"),
                new XElement("name", file),
                new XElement("enabled", "TRUE"),
                new XElement("duration", total),
                Rate(),
                // Under a transition, -1 means that the transition says where the clip starts or ends.
                new XElement("start", before > 0 ? -1 : clip.Start),
                new XElement("end", clip.Transition > 0 ? -1 : clip.End),
                new XElement("in", 0),
                new XElement("out", clip.End - clip.Start + before / 2 + clip.Transition / 2),
                new XElement("stillframe", "TRUE"),
                new XElement("file", new XAttribute("id", $"file-{n + 1}"),
                    new XElement("name", file),
                    new XElement("pathurl", PremiereAddress(photo.Path)),
                    Rate(),
                    new XElement("duration", total),
                    new XElement("media", new XElement("video", new XElement("samplecharacteristics",
                        new XElement("width", photo.Width), new XElement("height", photo.Height))))),
                new XElement("filter", new XElement("effect",
                    new XElement("name", "Basic Motion"), new XElement("effectid", "basic"), new XElement("effectcategory", "motion"),
                    new XElement("effecttype", "motion"), new XElement("mediatype", "video"),
                    new XElement("parameter",
                        new XElement("parameterid", "scale"), new XElement("name", "Scale"), new XElement("valuemin", 0), new XElement("valuemax", 1000),
                        new XElement("value", scale.ToString("F4", CultureInfo.InvariantCulture)))))));
            if (clip.Transition == 0) continue;
            track.Add(new XElement("transitionitem",
                Rate(),
                new XElement("start", clip.End - clip.Transition / 2),
                new XElement("end", clip.End + clip.Transition / 2),
                new XElement("alignment", "center"),
                new XElement("effect",
                    new XElement("name", "Cross Dissolve"), new XElement("effectid", "Cross Dissolve"), new XElement("effectcategory", "Dissolve"),
                    new XElement("effecttype", "transition"), new XElement("mediatype", "video"), new XElement("wipecode", 0),
                    new XElement("wipeaccuracy", 100), new XElement("startratio", 0), new XElement("endratio", 1), new XElement("reverse", "FALSE"))));
        }
        return new("xmeml", new XAttribute("version", "4"),
            new XElement("sequence", new XAttribute("id", "sequence-1"),
                new XElement("name", name),
                new XElement("duration", total),
                Rate(),
                new XElement("media", new XElement("video",
                    new XElement("format", new XElement("samplecharacteristics",
                        Rate(),
                        new XElement("width", width), new XElement("height", height), new XElement("anamorphic", "FALSE"),
                        new XElement("pixelaspectratio", "square"), new XElement("fielddominance", "none"))),
                    track))));
    }

    /// <summary>The XML of the present Final Cut Pro, which DaVinci Resolve imports too.</summary>
    private static XElement FinalCut(string name, List<(Clip Clip, Photo Photo)> clips, int total, TimelapseSettings s)
    {
        string Time(int frames) => $"{frames}/{s.Fps}s";
        var (width, height) = s.FrameSize;
        var formats = new Dictionary<(int, int), string>();
        var resources = new XElement("resources", new XElement("format", new XAttribute("id", "r1"), new XAttribute("frameDuration", $"1/{s.Fps}s"),
            new XAttribute("width", width), new XAttribute("height", height), new XAttribute("colorSpace", "1-1-1 (Rec. 709)")));
        var spine = new XElement("spine");
        for (int n = 0; n < clips.Count; n++)
        {
            var (clip, photo) = clips[n];
            var file = Valid(Path.GetFileName(photo.Path));
            if (!formats.TryGetValue((photo.Width, photo.Height), out var format))
            {
                formats[(photo.Width, photo.Height)] = format = $"f{formats.Count + 1}";
                resources.Add(new XElement("format", new XAttribute("id", format), new XAttribute("name", "FFVideoFormatRateUndefined"),
                    new XAttribute("width", photo.Width), new XAttribute("height", photo.Height)));
            }
            resources.Add(new XElement("asset", new XAttribute("id", $"p{n + 1}"), new XAttribute("name", file), new XAttribute("start", "0s"),
                new XAttribute("duration", "0s"), new XAttribute("hasVideo", "1"), new XAttribute("format", format),
                new XElement("media-rep", new XAttribute("kind", "original-media"), new XAttribute("src", new Uri(photo.Path).AbsoluteUri))));
            spine.Add(new XElement("video", new XAttribute("ref", $"p{n + 1}"), new XAttribute("name", file), new XAttribute("offset", Time(clip.Start)),
                new XAttribute("start", "0s"), new XAttribute("duration", Time(clip.End - clip.Start)),
                new XElement("adjust-conform", new XAttribute("type", s.FitMode == FitMode.Fill ? "fill" : "fit"))));
            if (clip.Transition > 0)
                spine.Add(new XElement("transition", new XAttribute("name", "Cross Dissolve"), new XAttribute("offset", Time(clip.End - clip.Transition / 2)),
                    new XAttribute("duration", Time(clip.Transition))));
        }
        return new("fcpxml", new XAttribute("version", "1.9"),
            resources,
            new XElement("library", new XElement("event", new XAttribute("name", name), new XElement("project", new XAttribute("name", name),
                new XElement("sequence", new XAttribute("format", "r1"), new XAttribute("duration", Time(total)), new XAttribute("tcStart", "0s"),
                    new XAttribute("tcFormat", "NDF"), spine)))));
    }

    /// <summary>The way Premiere Pro itself writes the location of a file: file://localhost/C%3a/Photos/a.jpg.</summary>
    private static string PremiereAddress(string path)
    {
        var address = new Uri(path).AbsoluteUri;
        const string local = "file:///";
        return !address.StartsWith(local, StringComparison.Ordinal) ? address // On another computer.
            : address.Length > 9 && address[9] == ':' ? $"file://localhost/{address[8]}%3a{address[10..]}"
            : $"file://localhost/{address[local.Length..]}";
    }

    /// <summary>XML has no way to write some characters.</summary>
    private static string Valid(string text) => string.Concat(text.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));
}
