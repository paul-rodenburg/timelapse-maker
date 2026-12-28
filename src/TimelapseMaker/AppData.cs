using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>Where the app keeps its settings, projects and error log.</summary>
internal static class AppData
{
    /// <summary>TIMELAPSEMAKER_DATA points the app at another folder, so that tests leave the user's projects alone.</summary>
    public static string Folder { get; } = Environment.GetEnvironmentVariable("TIMELAPSEMAKER_DATA") is { Length: > 0 } other
        ? other
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimelapseMaker");

    /// <summary>A folder with releases to use instead of GitHub. Only for tests, so it needs a test folder for the data too.</summary>
    public static string? TestReleases { get; } = Environment.GetEnvironmentVariable("TIMELAPSEMAKER_DATA") is { Length: > 0 }
        && Environment.GetEnvironmentVariable("TIMELAPSEMAKER_RELEASES") is { Length: > 0 } folder ? folder : null;

    public static string Version { get; } = typeof(AppData).Assembly.GetName().Version!.ToString(3);

    private static readonly string SettingsFile = Path.Combine(Folder, "settings.json");

    public static ProjectStore Projects { get; } = new(Path.Combine(Folder, "Projects"));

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

    public static AppSettings LoadSettings()
    {
        try { return AppSettings.FromJson(File.ReadAllText(SettingsFile)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    public static void SaveSettings(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SettingsFile, settings.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Not worth interrupting the user.
    }
}
