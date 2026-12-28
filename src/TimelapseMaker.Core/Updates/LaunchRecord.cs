using System.Text.Json;

namespace TimelapseMaker.Core;

/// <summary>Remembers launches that did not get as far as showing a window, to detect a broken update.</summary>
public sealed record LaunchRecord(string Version, string? Previous, int Failures)
{
    public static LaunchRecord Next(LaunchRecord? last, string version) =>
        last is null ? new(version, null, 1)
        : last.Version == version ? last with { Failures = last.Failures + 1 }
        : new(version, System.Version.Parse(last.Version) < System.Version.Parse(version) ? last.Version : null, 1);

    // This launch counts as a failure until it succeeds, so two earlier attempts must have failed.
    public bool OfferRollback => Failures > 2 && Previous is not null;

    public static LaunchRecord Begin(string path, string version)
    {
        LaunchRecord? last = null;
        try { if (File.Exists(path)) last = JsonSerializer.Deserialize<LaunchRecord>(File.ReadAllText(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        if (last is not null && !System.Version.TryParse(last.Version, out _)) last = null;
        var next = Next(last, version);
        next.Save(path);
        return next;
    }

    public void Healthy(string path)
    {
        if (Failures > 0) (this with { Failures = 0 }).Save(path);
    }

    private void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
