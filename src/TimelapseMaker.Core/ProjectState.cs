namespace TimelapseMaker.Core;

/// <summary>Everything in a project that undo can bring back. What the app can work out again, like alignment, is left out.</summary>
public sealed class ProjectState : IEquatable<ProjectState>
{
    private sealed record Part(ProjectTimeline Timeline, TimelineState State);

    private readonly bool? _watchFolders;
    private readonly string _name;
    private readonly ProjectTimeline _current;
    private readonly AutomaticSearch? _automatic;
    private readonly int _minimum;
    private readonly Part[] _parts; // The timelines, and then the photos that are in none.

    private ProjectState(string name, ProjectTimeline current, AutomaticSearch? automatic, int minimum, bool? watchFolders, Part[] parts) =>
        (_name, _current, _automatic, _minimum, _watchFolders, _parts) = (name, current, automatic, minimum, watchFolders, parts);

    /// <param name="previous">An earlier state; what did not change since then is shared to save memory.</param>
    public static ProjectState Capture(Project p, ProjectState? previous = null) =>
        new(p.Name, p.Current, p.Automatic, p.Automatic?.Minimum ?? 0, p.WatchFolders,
            [.. p.Holders.Select(t => new Part(t, TimelineState.Capture(t, previous?._parts.FirstOrDefault(o => o.Timeline == t)?.State)))]);

    /// <summary>Puts the project back in this state and shows the timeline that changed.</summary>
    /// <returns>Whether other photos or reference images are in use now, so that they have to be compared again.</returns>
    public bool Restore(Project p)
    {
        var now = Capture(p);
        var before = p.Current;
        var timelines = _parts.Select(part => part.Timeline).Where(t => t != _automatic?.Rest).ToList();
        bool changed = false;
        foreach (var part in _parts) changed |= part.State.RestorePhotos(part.Timeline);
        (p.Name, p.Automatic) = (_name, _automatic);
        p.WatchFolders = _watchFolders;
        if (_automatic is not null && _automatic.Minimum != _minimum)
        {
            _automatic.Minimum = _minimum;
            _automatic.Pending = true;
        }
        if (!timelines.SequenceEqual(p.Timelines))
        {
            // Bringing back a timeline shows it; otherwise the project shows what it did then, if that is still there.
            var returned = timelines.Find(t => !p.Timelines.Contains(t));
            p.Timelines = timelines;
            p.Current = returned ?? (timelines.Contains(before) ? before : _current);
        }
        else if (_parts.FirstOrDefault(part => part.Timeline != _automatic?.Rest && !now._parts.Contains(part)) is { } other) p.Current = other.Timeline;
        foreach (var part in _parts) part.State.RestoreSettings(part.Timeline); // Last, because it notifies the screen.
        return changed;
    }

    /// <summary>Includes photos that the app found by itself, in so far as they belong to the folders of this state.</summary>
    public ProjectState With(IReadOnlyList<(ProjectTimeline Timeline, IReadOnlyList<ImageItem> Images)> placed) => new(_name, _current, _automatic, _minimum, _watchFolders,
        Array.ConvertAll(_parts, part => placed.Where(p => p.Timeline == part.Timeline)
            .Aggregate(part, (result, p) => result with { State = result.State.With(p.Images, p.Timeline.Batch, always: p.Timeline.Found) })));

    // Showing another timeline is not a change.
    public bool Equals(ProjectState? other) => other is not null && _name == other._name && _automatic == other._automatic
        && _watchFolders == other._watchFolders && _minimum == other._minimum && _parts.AsSpan().SequenceEqual(other._parts);

    public override bool Equals(object? obj) => Equals(obj as ProjectState);
    public override int GetHashCode() => HashCode.Combine(_name, _minimum, _parts.Length);
}

/// <summary>Everything in one timeline that undo can bring back.</summary>
internal sealed class TimelineState : IEquatable<TimelineState>
{
    /// <summary>A photo with everything about it that changes when the user makes other choices.</summary>
    private readonly record struct Photo(ImageItem Item, ManualChoice Manual, bool Locked, bool Accepted, double? Similarity, int Batch);

    private readonly string _name, _settings;
    private readonly int _batch;
    private readonly PhotoSource[] _sources;
    private readonly ImageItem[] _references;
    private readonly Photo[] _photos;

    private TimelineState(string name, string settings, int batch, PhotoSource[] sources, ImageItem[] references, Photo[] photos) =>
        (_name, _settings, _batch, _sources, _references, _photos) = (name, settings, batch, sources, references, photos);

    public static TimelineState Capture(ProjectTimeline t, TimelineState? previous)
    {
        var photos = t.Images.Select(PhotoOf).ToArray();
        if (previous is not null && photos.AsSpan().SequenceEqual(previous._photos)) photos = previous._photos;
        return new(t.Name, t.Settings.ToJson(), t.Batch, [.. t.Sources], [.. t.References], photos);
    }

    private static Photo PhotoOf(ImageItem i) => new(i, i.Manual, i.Locked, i.Accepted, i.Similarity, i.Batch);

    /// <summary>Puts back everything except the settings.</summary>
    /// <returns>Whether the photos have to be compared again.</returns>
    public bool RestorePhotos(ProjectTimeline t)
    {
        bool changed = !t.References.SequenceEqual(_references) || !t.Images.SequenceEqual(_photos.Select(i => i.Item));
        var present = t.Images.ToHashSet();
        t.Images.Clear();
        foreach (var photo in _photos)
        {
            var i = photo.Item;
            changed |= i.Locked != photo.Locked;
            (i.Manual, i.Locked, i.Accepted, i.Similarity, i.Batch) = (photo.Manual, photo.Locked, photo.Accepted, photo.Similarity, photo.Batch);
            // Its position was relative to other photos than the ones that are here now.
            if (!present.Contains(i)) (i.AlignChecked, i.Pose) = (false, null);
            changed |= _references.Length > 0 && !i.Locked && i.Similarity is null;
            t.Images.Add(i);
        }
        t.References.Clear();
        t.References.AddRange(_references);
        t.Sources.Clear();
        t.Sources.AddRange(_sources);
        (t.Batch, t.Name) = (_batch, _name);
        return changed;
    }

    public void RestoreSettings(ProjectTimeline t) => t.Settings.CopyFrom(TimelapseSettings.FromJson(_settings));

    /// <param name="always">Also include photos outside the folders of this state.</param>
    public TimelineState With(IReadOnlyList<ImageItem> added, int batch, bool always)
    {
        var mine = added.Where(i => always || _sources.Any(s => Covers(s, i.Path))).Select(PhotoOf).ToArray();
        return mine.Length == 0 ? this : new(_name, _settings, batch, _sources, _references, [.. _photos, .. mine]);
    }

    private static bool Covers(PhotoSource source, string path)
    {
        if (!source.IsFolder) return string.Equals(source.Path, path, StringComparison.OrdinalIgnoreCase);
        var folder = Path.TrimEndingDirectorySeparator(source.Path);
        return source.IncludeSubfolders
            ? path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase);
    }

    public bool Equals(TimelineState? other) => other is not null && _name == other._name && _settings == other._settings
        && _batch == other._batch && _sources.AsSpan().SequenceEqual(other._sources)
        && _references.AsSpan().SequenceEqual(other._references)
        && (ReferenceEquals(_photos, other._photos) || _photos.AsSpan().SequenceEqual(other._photos));

    public override bool Equals(object? obj) => Equals(obj as TimelineState);
    public override int GetHashCode() => HashCode.Combine(_name, _settings, _batch, _photos.Length);
}
