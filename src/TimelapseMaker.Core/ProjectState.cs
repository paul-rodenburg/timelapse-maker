namespace TimelapseMaker.Core;

/// <summary>Everything in a project that undo can bring back. What the app can work out again, like alignment, is left out.</summary>
public sealed class ProjectState : IEquatable<ProjectState>
{
    /// <summary>A photo with everything about it that changes when the user makes other choices.</summary>
    private readonly record struct Photo(ImageItem Item, ManualChoice Manual, bool Locked, bool Accepted, double? Similarity, int Batch);

    private readonly string _name, _settings;
    private readonly int _batch;
    private readonly PhotoSource[] _sources;
    private readonly ImageItem[] _references;
    private readonly Photo[] _photos;

    private ProjectState(string name, string settings, int batch, PhotoSource[] sources, ImageItem[] references, Photo[] photos) =>
        (_name, _settings, _batch, _sources, _references, _photos) = (name, settings, batch, sources, references, photos);

    /// <param name="previous">An earlier state; what did not change since then is shared to save memory.</param>
    public static ProjectState Capture(Project p, ProjectState? previous = null)
    {
        var photos = p.Images.Select(PhotoOf).ToArray();
        if (previous is not null && photos.AsSpan().SequenceEqual(previous._photos)) photos = previous._photos;
        return new(p.Name, p.Settings.ToJson(), p.Batch, [.. p.Sources], [.. p.References], photos);
    }

    private static Photo PhotoOf(ImageItem i) => new(i, i.Manual, i.Locked, i.Accepted, i.Similarity, i.Batch);

    /// <summary>Puts the project back in this state.</summary>
    /// <returns>Whether other photos or reference images are in use now, so that they have to be compared again.</returns>
    public bool Restore(Project p)
    {
        bool changed = !p.References.SequenceEqual(_references) || !p.Images.SequenceEqual(_photos.Select(i => i.Item));
        var present = p.Images.ToHashSet();
        p.Images.Clear();
        foreach (var photo in _photos)
        {
            var i = photo.Item;
            changed |= i.Locked != photo.Locked;
            (i.Manual, i.Locked, i.Accepted, i.Similarity, i.Batch) = (photo.Manual, photo.Locked, photo.Accepted, photo.Similarity, photo.Batch);
            // Its position was relative to other photos than the ones that are here now.
            if (!present.Contains(i)) (i.AlignChecked, i.Pose) = (false, null);
            changed |= _references.Length > 0 && !i.Locked && i.Similarity is null;
            p.Images.Add(i);
        }
        p.References.Clear();
        p.References.AddRange(_references);
        p.Sources.Clear();
        p.Sources.AddRange(_sources);
        p.Batch = _batch;
        p.Name = _name;
        p.Settings.CopyFrom(TimelapseSettings.FromJson(_settings)); // Last, because it notifies the screen.
        return changed;
    }

    /// <summary>Includes photos that the app found by itself, in so far as they belong to the folders of this state.</summary>
    public ProjectState With(IReadOnlyList<ImageItem> added, int batch)
    {
        var mine = added.Where(i => _sources.Any(s => Covers(s, i.Path))).Select(PhotoOf).ToArray();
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

    public bool Equals(ProjectState? other) => other is not null && _name == other._name && _settings == other._settings
        && _batch == other._batch && _sources.AsSpan().SequenceEqual(other._sources)
        && _references.AsSpan().SequenceEqual(other._references)
        && (ReferenceEquals(_photos, other._photos) || _photos.AsSpan().SequenceEqual(other._photos));

    public override bool Equals(object? obj) => Equals(obj as ProjectState);
    public override int GetHashCode() => HashCode.Combine(_name, _settings, _batch, _photos.Length);
}
