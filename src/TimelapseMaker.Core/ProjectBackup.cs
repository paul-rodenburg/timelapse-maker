using System.IO.Compression;
using System.Text.Json;

namespace TimelapseMaker.Core;

public sealed record BackupResult(int Photos, int Missing);

/// <summary>What a backup would hold: the photos that can be found, and their size in bytes.</summary>
public sealed record BackupSize(int Photos, long Bytes);

/// <summary>A project together with its photos in one file, to keep safe or to open on another computer.</summary>
public static class ProjectBackup
{
    public const string Extension = ".timelapse";
    private const string ProjectEntry = "project.json", PhotoFolder = "photos/", ReferenceFolder = "References";
    private const int BufferSize = 1 << 20;

    /// <summary>Measures a backup with all photos and one with only those in the timelines. Photos are not compressed further, so this is close.</summary>
    public static async Task<(BackupSize All, BackupSize Selected)> MeasureAsync(Project project)
    {
        List<string> all = Paths(CopyFor(project, onlySelected: false)), selected = Paths(CopyFor(project, onlySelected: true));
        return await Task.Run(() =>
        {
            var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in all)
                if (new FileInfo(path) is { Exists: true } file) sizes[path] = file.Length;
            BackupSize Total(List<string> paths)
            {
                var found = paths.Where(sizes.ContainsKey).ToList();
                return new(found.Count, found.Sum(p => sizes[p]));
            }
            return (Total(all), Total(selected));
        });

        static List<string> Paths(Project p) => p.Items.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A copy, so that the open project can change in the meantime without affecting the backup.</summary>
    private static Project CopyFor(Project project, bool onlySelected)
    {
        var copy = Copy(project);
        if (!onlySelected) return copy;
        // Nothing is marked as missing in the copy, so photos that cannot be found are still counted when saving.
        foreach (var timeline in copy.Timelines)
        {
            var selected = timeline.Sequence().ToHashSet();
            timeline.Images.RemoveAll(i => !selected.Contains(i));
        }
        copy.Automatic?.Images.Clear();
        return copy;
    }

    /// <summary>Writes the backup. Photos that cannot be read are left out of it, and counted.</summary>
    /// <param name="onlySelected">Leave out photos that are not in a timeline. Reference images always come along.</param>
    public static async Task<BackupResult> SaveAsync(Project project, string path, bool onlySelected = false,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var copy = CopyFor(project, onlySelected);
        var photos = copy.Items.GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var temporary = $"{path}.{Guid.NewGuid():N}.partial";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew))
            await using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                int done = 0;
                foreach (var photo in photos)
                {
                    ct.ThrowIfCancellationRequested();
                    var source = photo.Key;
                    try
                    {
                        await using var input = ImageLoader.Open(source);
                        var name = UniqueName(Path.GetFileName(source), names.Contains);
                        names.Add(name);
                        // Photos are compressed already.
                        await using var output = zip.CreateEntry(PhotoFolder + name, CompressionLevel.NoCompression).Open();
                        await input.CopyToAsync(output, BufferSize, ct);
                        foreach (var item in photo) item.Path = name;
                    }
                    catch (Exception e) when (!File.Exists(source) && e is IOException or UnauthorizedAccessException) { missing.Add(source); }
                    progress?.Report((++done, photos.Count));
                }
                foreach (var holder in copy.Holders)
                {
                    holder.Images.RemoveAll(i => missing.Contains(i.Path));
                    holder.References.RemoveAll(i => missing.Contains(i.Path));
                    holder.Sources.Clear(); // Folders of this computer.
                }
                await using var entry = zip.CreateEntry(ProjectEntry, CompressionLevel.Optimal).Open();
                await JsonSerializer.SerializeAsync(entry, copy, CoreJson.Options, ct);
            }
            File.Move(temporary, path, overwrite: true);
            return new(names.Count, missing.Count);
        }
        finally { File.Delete(temporary); }
    }

    /// <summary>Puts the photos in a new folder inside the given one, and returns the project. It has not been saved.</summary>
    /// <param name="strings">For the names of folders of timelines without a name.</param>
    /// <exception cref="InvalidDataException">The file is not a backup, or is damaged.</exception>
    public static async Task<Project> RestoreAsync(string path, string parentFolder, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default,
        Strings? strings = null)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        using var zip = OpenZip(file);
        var project = await ReadProjectAsync(zip, ct);
        var folder = Path.Combine(parentFolder, UniqueName(FolderName(project.Name), n => Path.Exists(Path.Combine(parentFolder, n))));
        Directory.CreateDirectory(folder);
        try
        {
            // New photos in a folder are added to its timeline, so with several of them each needs its own.
            var photos = project.Items.GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
            var holders = project.Holders.ToList();
            var names = photos.Select(p => p.Key).Append(ReferenceFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var home = new Dictionary<ImageItem, string>();
            foreach (var holder in holders)
            {
                var place = folder;
                holder.Sources.Clear();
                if (holders.Count > 1 && !holder.Found)
                {
                    var name = UniqueName(FolderName(project.Title(holder, strings ?? Strings.For(AppLanguage.System))), names.Contains);
                    names.Add(name);
                    place = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
                    holder.Sources.Add(new(place, IsFolder: true, IncludeSubfolders: false));
                }
                else if (holders.Count == 1 || holder == project.Automatic?.Rest) holder.Sources.Add(new(folder, IsFolder: true, IncludeSubfolders: false));
                foreach (var image in holder.Images) home[image] = place;
            }
            int done = 0;
            foreach (var photo in photos)
            {
                // The names come from a file that anyone can make, so none may lead outside the folder.
                if (photo.Key != Path.GetFileName(photo.Key) || photo.Key.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || !ImageScanner.IsImage(photo.Key) || zip.GetEntry(PhotoFolder + photo.Key) is not { } entry)
                    throw new InvalidDataException($"Unexpected photo: {photo.Key}");
                // Apart from the others, or the app would find it later and add it to the timelapse as a new photo.
                var target = Path.Combine(photo.Select(i => home.GetValueOrDefault(i)).FirstOrDefault(p => p is not null)
                    ?? Directory.CreateDirectory(Path.Combine(folder, ReferenceFolder)).FullName, photo.Key);
                await using (var input = entry.Open())
                await using (var output = new FileStream(target, FileMode.CreateNew))
                    await input.CopyToAsync(output, BufferSize, ct);
                var first = photo.First();
                File.SetCreationTime(target, first.FileCreated);
                File.SetLastWriteTime(target, first.FileModified);
                foreach (var item in photo) item.Path = target;
                progress?.Report((++done, photos.Count));
            }
            if (photos.Count == 0) holders.ForEach(h => h.Sources.Clear());
            return project;
        }
        catch
        {
            Directory.Delete(folder, recursive: true); // Made above, so it holds only what this restore put there.
            throw;
        }
    }

    private static ZipArchive OpenZip(Stream file)
    {
        try { return new(file, ZipArchiveMode.Read); }
        catch (InvalidDataException e) { throw new InvalidDataException("Not a backup.", e); }
    }

    private static async Task<Project> ReadProjectAsync(ZipArchive zip, CancellationToken ct)
    {
        if (zip.GetEntry(ProjectEntry) is not { } entry) throw new InvalidDataException("Not a backup.");
        try
        {
            await using var stream = entry.Open();
            var saved = await JsonSerializer.DeserializeAsync<Project>(stream, CoreJson.Options, ct) ?? throw new InvalidDataException("Empty project.");
            return Project.CopyOf(saved, saved.Name, saved.Created); // A new identity: the original may still be on this computer.
        }
        catch (JsonException e) { throw new InvalidDataException("Damaged project.", e); }
    }

    private static Project Copy(Project project) =>
        JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(project, CoreJson.Options), CoreJson.Options)!;

    private static string FolderName(string name)
    {
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.');
        return safe.Length == 0 ? "Timelapse" : safe;
    }

    private static string UniqueName(string name, Func<string, bool> taken)
    {
        var result = name;
        for (int n = 2; taken(result); n++) result = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
        return result;
    }
}
