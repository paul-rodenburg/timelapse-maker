using System.IO.Compression;
using System.Text.Json;

namespace TimelapseMaker.Core;

public sealed record BackupResult(int Photos, int Missing);

/// <summary>A project together with its photos in one file, to keep safe or to open on another computer.</summary>
public static class ProjectBackup
{
    public const string Extension = ".timelapse";
    private const string ProjectEntry = "project.json", PhotoFolder = "photos/";
    private const int BufferSize = 1 << 20;

    /// <summary>Writes the backup. Photos that cannot be read are left out of it, and counted.</summary>
    public static async Task<BackupResult> SaveAsync(Project project, string path, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        // A copy, so that the open project can change in the meantime without affecting the backup.
        var copy = Copy(project);
        var photos = copy.Images.Concat(copy.References).GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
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
                copy.Images.RemoveAll(i => missing.Contains(i.Path));
                copy.References.RemoveAll(i => missing.Contains(i.Path));
                copy.Sources.Clear(); // Folders of this computer.
                await using var entry = zip.CreateEntry(ProjectEntry, CompressionLevel.Optimal).Open();
                await JsonSerializer.SerializeAsync(entry, copy, CoreJson.Options, ct);
            }
            File.Move(temporary, path, overwrite: true);
            return new(names.Count, missing.Count);
        }
        finally { File.Delete(temporary); }
    }

    /// <summary>Puts the photos in a new folder inside the given one, and returns the project. It has not been saved.</summary>
    /// <exception cref="InvalidDataException">The file is not a backup, or is damaged.</exception>
    public static async Task<Project> RestoreAsync(string path, string parentFolder, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        using var zip = OpenZip(file);
        var project = await ReadProjectAsync(zip, ct);
        var folderName = string.Concat(project.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.');
        if (folderName.Length == 0) folderName = "Timelapse";
        var folder = Path.Combine(parentFolder, UniqueName(folderName, n => Path.Exists(Path.Combine(parentFolder, n))));
        Directory.CreateDirectory(folder);
        try
        {
            var photos = project.Images.Concat(project.References).GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
            int done = 0;
            foreach (var photo in photos)
            {
                // The names come from a file that anyone can make, so none may lead outside the folder.
                if (photo.Key != Path.GetFileName(photo.Key) || photo.Key.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || !ImageScanner.IsImage(photo.Key) || zip.GetEntry(PhotoFolder + photo.Key) is not { } entry)
                    throw new InvalidDataException($"Unexpected photo: {photo.Key}");
                var target = Path.Combine(folder, photo.Key);
                await using (var input = entry.Open())
                await using (var output = new FileStream(target, FileMode.CreateNew))
                    await input.CopyToAsync(output, BufferSize, ct);
                var first = photo.First();
                File.SetCreationTime(target, first.FileCreated);
                File.SetLastWriteTime(target, first.FileModified);
                foreach (var item in photo) item.Path = target;
                progress?.Report((++done, photos.Count));
            }
            if (photos.Count > 0) project.Sources.Add(new(folder, IsFolder: true, IncludeSubfolders: false));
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
            var saved = await JsonSerializer.DeserializeAsync<Project>(stream, CoreJson.Options, ct);
            if (saved?.Settings is null || saved.Images is null || saved.References is null || saved.Sources is null
                || saved.Images.Concat(saved.References).Any(i => string.IsNullOrEmpty(i?.Path)))
                throw new InvalidDataException("Incomplete project.");
            // A new identity: the original may still be on this computer.
            var project = new Project
            {
                Name = saved.Name ?? "", Created = saved.Created, Batch = saved.Batch,
                Images = saved.Images, References = saved.References, Settings = saved.Settings,
            };
            project.Settings.Repair();
            return project;
        }
        catch (JsonException e) { throw new InvalidDataException("Damaged project.", e); }
    }

    private static Project Copy(Project project) =>
        JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(project, CoreJson.Options), CoreJson.Options)!;

    private static string UniqueName(string name, Func<string, bool> taken)
    {
        var result = name;
        for (int n = 2; taken(result); n++) result = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
        return result;
    }
}
