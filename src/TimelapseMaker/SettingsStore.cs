using TimelapseMaker.Core;

namespace TimelapseMaker;

internal static class SettingsStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimelapseMaker");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    /// <summary>Records why the app crashed in error.log, next to the settings.</summary>
    public static void LogError(Exception error)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, "error.log"), $"{DateTime.Now:s}\n{error}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static TimelapseSettings Load()
    {
        try { return TimelapseSettings.FromJson(File.ReadAllText(FilePath)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    public static void Save(TimelapseSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, settings.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Not worth blocking closing.
    }
}
