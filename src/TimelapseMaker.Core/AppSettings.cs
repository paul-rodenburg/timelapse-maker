using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TimelapseMaker.Core;

/// <summary>Settings of the app as a whole, including what a new project starts with.</summary>
public sealed partial class AppSettings : ObservableObject
{
    [ObservableProperty] public partial AppLanguage Language { get; set; }
    [ObservableProperty] public partial AppTheme Theme { get; set; }
    [ObservableProperty] public partial bool IncludeSubfolders { get; set; }
    [ObservableProperty] public partial bool CheckForNewOnOpen { get; set; } = true;
    [ObservableProperty] public partial bool WatchFolders { get; set; } = true;
    [ObservableProperty] public partial string? ExportFolder { get; set; }
    [ObservableProperty] public partial bool AskExportLocation { get; set; } = true;
    [ObservableProperty] public partial bool AutomaticUpdates { get; set; } = true;
    [ObservableProperty] public partial bool Prereleases { get; set; }

    /// <summary>Settings for new projects.</summary>
    public TimelapseSettings Defaults { get; set; } = new();

    public string ToJson() => JsonSerializer.Serialize(this, CoreJson.Options);

    public static AppSettings FromJson(string json)
    {
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(json, CoreJson.Options) ?? new();
            CoreJson.RepairEnums(s, new AppSettings());
            s.Defaults ??= new();
            s.Defaults.Repair();
            return s;
        }
        catch (JsonException) { return new(); }
    }
}
