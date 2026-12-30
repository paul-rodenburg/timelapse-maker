namespace TimelapseMaker.Core;

/// <summary>The destination stays selected. One checked timeline supplies all settings.</summary>
public sealed class TimelineMerge
{
    public ProjectTimeline Destination { get; }
    public string Name { get; set; }
    private readonly HashSet<ProjectTimeline> _selected;
    public ProjectTimeline SettingsSource { get; private set; }
    public IReadOnlySet<ProjectTimeline> Selected => _selected;

    public TimelineMerge(Project project, Strings l, ProjectTimeline destination, IEnumerable<ProjectTimeline>? others = null)
    {
        Destination = SettingsSource = destination;
        Name = project.Title(destination, l);
        _selected = [destination, .. others ?? []];
    }

    public void Select(ProjectTimeline timeline, bool include)
    {
        if (include) _selected.Add(timeline);
        else if (timeline != Destination)
        {
            _selected.Remove(timeline);
            if (SettingsSource == timeline) SettingsSource = Destination;
        }
    }

    public void CopySettingsFrom(ProjectTimeline timeline)
    {
        if (_selected.Contains(timeline)) SettingsSource = timeline;
    }

    public bool Valid(Project project) => _selected.Count > 1 && _selected.IsSubsetOf(project.Timelines) && !string.IsNullOrWhiteSpace(Name);

    /// <summary>Build a separate timeline so undo retains the originals, including their alignment.</summary>
    public bool Apply(Project project)
    {
        if (!Valid(project)) return false;
        var inputs = project.Timelines.Where(_selected.Contains).OrderBy(t => t != Destination).ToList();
        var merged = new ProjectTimeline { Name = Name.Trim(), Settings = SettingsSource.Settings.Clone(), Found = inputs.Exists(t => t.Found) };
        bool filtered = inputs.Exists(t => t.HasReferences);
        var paths = StringComparer.OrdinalIgnoreCase;
        merged.Sources = inputs.SelectMany(t => t.Sources).GroupBy(s => s.Path, paths)
            .Select(g => g.FirstOrDefault(s => s.IncludeSubfolders) ?? g.First()).ToList();
        var photos = new Dictionary<string, ImageItem>(paths);
        foreach (var timeline in inputs)
        {
            foreach (var image in timeline.Images)
            {
                if (photos.TryGetValue(image.Path, out var existing))
                {
                    // Prefer an explicit choice, with the destination winning ties.
                    if (existing.Manual == ManualChoice.None) existing.Manual = image.Manual;
                    existing.Features ??= image.Features;
                    continue;
                }
                var copy = image.ForMerge();
                // An unfiltered timeline's photos shouldn't disappear when the other one has references.
                if (filtered && !timeline.HasReferences) (copy.Locked, copy.Accepted) = (true, true);
                photos.Add(copy.Path, copy);
            }
        }
        merged.Insert(photos.Values); // One batch, with the usual preference for JPEG over DNG.
        foreach (var reference in inputs.SelectMany(t => t.References).DistinctBy(i => i.Path, paths))
        {
            var item = photos.GetValueOrDefault(reference.Path) ?? reference.ForMerge();
            item.Features ??= reference.Features;
            merged.References.Add(item);
        }
        merged.ScoreOpen();
        // Removing a found timeline normally excludes its photos from automatic searches. They still belong here.
        if (merged.Found) project.Automatic?.Images.RemoveAll(i => photos.ContainsKey(i.Path));
        project.Timelines[project.Timelines.IndexOf(Destination)] = merged;
        project.Timelines.RemoveAll(_selected.Contains);
        project.Current = merged;
        return true;
    }
}
