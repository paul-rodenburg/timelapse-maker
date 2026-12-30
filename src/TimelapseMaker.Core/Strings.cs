using System.Globalization;

namespace TimelapseMaker.Core;

/// <summary>
/// Every text in the app. All members are required, so the compiler reports a missing translation.
/// Arrays follow the order of the matching enum.
/// </summary>
public sealed class Strings
{
    private Strings() { } // Also keeps the XAML compiler from generating code that creates empty instances.

    public required CultureInfo Culture { get; init; }

    public required string Export { get; init; }
    public required string ExportVideos { get; init; }
    public required string ExportProjects { get; init; }
    public required string ExportPremiere { get; init; }
    public required string ExportFinalCut { get; init; }
    public required string ExportingProject { get; init; }
    public required string ExportProjectDone { get; init; }
    public required string ExportProjectFailed { get; init; }
    public required string Language { get; init; }
    public required string NoMatchTitle { get; init; }
    public required string NoMatchText { get; init; }

    public required string Play { get; init; }
    public required string Pause { get; init; }
    public required string Previous { get; init; }
    public required string Next { get; init; }
    public required string FullScreen { get; init; }
    public required string ExitFullScreen { get; init; }
    public required string Position { get; init; }
    public required string Preview { get; init; }
    public required string Images { get; init; }
    public required string UseAsReference { get; init; }
    public required string Exclude { get; init; }
    public required string ShowInFolder { get; init; }

    public required string SectionImages { get; init; }
    public required string Order { get; init; }
    public required string[] Orders { get; init; }
    public required string DateSource { get; init; }
    public required string[] DateSources { get; init; }
    public required string DateSourceHelp { get; init; }
    public required string Thinning { get; init; }
    public required string[] Thinnings { get; init; }
    public required string FromDate { get; init; }
    public required string ToDate { get; init; }
    public required string PickDate { get; init; }
    public required string AllDates { get; init; }
    public required string IncludeSubfolders { get; init; }

    public required string SectionSimilar { get; init; }
    public required string SimilarHelp { get; init; }
    public required string AddReference { get; init; }
    public required string RemoveReference { get; init; }
    public required string RemoveAllReferences { get; init; }
    public required string Threshold { get; init; } // {0} = percentage
    public required string ThresholdHelp { get; init; }
    public required string MatchMode { get; init; }
    public required string[] MatchModes { get; init; }

    public required string SectionPlayback { get; init; }
    public required string SecondsPerImage { get; init; }
    public required string Transition { get; init; }
    public required string[] Transitions { get; init; }
    public required string TransitionSeconds { get; init; }
    public required string EndHold { get; init; }
    public required string Fit { get; init; }
    public required string[] Fits { get; init; }
    public required string Background { get; init; }
    public required string[] Backgrounds { get; init; }
    public required string Loop { get; init; }

    public required string SectionDate { get; init; }
    public required string ShowDate { get; init; }
    public required string DateFormat { get; init; }
    public required string CustomFormat { get; init; }
    public required string CustomFormatHelp { get; init; }
    public required string CustomFormatInvalid { get; init; }

    public required string SectionVideo { get; init; }
    public required string AspectRatio { get; init; }
    public required string[] AspectRatios { get; init; }
    public required string Resolution { get; init; }
    public required string FrameRate { get; init; }
    public required string FramesPerSecond { get; init; } // {0} = number
    public required string Quality { get; init; }
    public required string[] Qualities { get; init; }
    public required string[] Codecs { get; init; }
    public required string EstimatedSize { get; init; } // {0} = MB

    public required string StatusCount { get; init; } // {0} = used, {1} = found, {2} = length
    public required string Scanning { get; init; } // {0} = done, {1} = total
    public required string Comparing { get; init; } // {0} = done, {1} = total
    public required string Unreadable { get; init; } // {0} = count
    public required string ReferenceFailed { get; init; }

    public required string VideoFile { get; init; }
    public required string ProjectFile { get; init; }
    public required string DefaultFileName { get; init; }
    public required string Exporting { get; init; }
    public required string TimeLeft { get; init; } // {0} = time
    public required string Cancel { get; init; }
    public required string ExportDone { get; init; }
    public required string ExportSkipped { get; init; } // {0} = count
    public required string ExportCancelled { get; init; }
    public required string ExportFailed { get; init; }
    public required string EncoderMissing { get; init; }
    public required string PlayVideo { get; init; }

    // Navigation, projects, text designer and app settings; {0}, {1}… are filled in by the app.
    public required string NavNew { get; init; }
    public required string NavProjects { get; init; }
    public required string NavSettings { get; init; }
    public required string NewTitle { get; init; }
    public required string NewText { get; init; }
    public required string NewSteps { get; init; }
    public required string DropTitle { get; init; }
    public required string DropText { get; init; }
    public required string SelectFolder { get; init; }
    public required string SelectPhotos { get; init; }
    public required string Privacy { get; init; }
    public required string RecentProjects { get; init; }
    public required string ProjectsText { get; init; }
    public required string NoProjects { get; init; }
    public required string TimelineNumber { get; init; } // {0} = number
    public required string TimelineCount { get; init; }
    public required string Timeline { get; init; }
    public required string NewTimelinePhotos { get; init; }
    public required string NewTimelineFolder { get; init; }
    public required string RenameTimeline { get; init; }
    public required string Merge { get; init; }
    public required string MergeTimelines { get; init; }
    public required string MergeWith { get; init; }
    public required string MergeHelp { get; init; }
    public required string MergeSettings { get; init; }
    public required string MergeName { get; init; }
    public required string MergeAlignment { get; init; }
    public required string MergePlayback { get; init; }
    public required string ProjectSettings { get; init; }
    public required string Timelines { get; init; }
    public required string[] WatchOptions { get; init; }
    public required string DeleteTimeline { get; init; }
    public required string ModeTitle { get; init; }
    public required string ContinueText { get; init; }
    public required string ModeManual { get; init; }
    public required string ModeManualText { get; init; }
    public required string ModeAutomatic { get; init; }
    public required string ModeAutomaticText { get; init; }
    public required string MinimumSimilar { get; init; }
    public required string MinimumSimilarHelp { get; init; }
    public required string FindingSimilar { get; init; } // {0} = done, {1} = total
    public required string TimelinesFound { get; init; } // {0} = timelines, {1} = photos
    public required string NoneSimilar { get; init; } // {0} = minimum
    public required string NoneSimilarAdded { get; init; } // {0} = minimum
    public required string ProjectCount { get; init; }
    public required string LastOpened { get; init; }
    public required string Open { get; init; }
    public required string Rename { get; init; }
    public required string Duplicate { get; init; }
    public required string ProjectName { get; init; }
    public required string Save { get; init; }
    public required string Delete { get; init; }
    public required string DeleteTitle { get; init; }
    public required string DeleteText { get; init; }
    public required string ProjectDamaged { get; init; }
    public required string ProjectsDamaged { get; init; }
    public required string SaveFailed { get; init; }
    public required string Saving { get; init; }
    public required string Saved { get; init; }
    public required string SavedHelp { get; init; }
    public required string NotSaved { get; init; }
    public required string NotSavedHelp { get; init; }
    public required string Undo { get; init; }
    public required string Redo { get; init; }
    public required string MoreActions { get; init; }
    public required string CheckForNew { get; init; }
    public required string Add { get; init; }
    public required string AddFolder { get; init; }
    public required string AddPhotos { get; init; }
    public required string NoPhotos { get; init; }
    public required string NoNewPhotos { get; init; }
    public required string AddedPhotos { get; init; }
    public required string FolderUnavailable { get; init; }
    public required string MissingPhotos { get; init; }
    public required string AllMissingTitle { get; init; }
    public required string AllMissingText { get; init; }
    public required string New { get; init; }
    public required string EmptyProjectTitle { get; init; }
    public required string EmptyProjectText { get; init; }
    public required string InTimelapse { get; init; }
    public required string LeftOut { get; init; }
    public required string Include { get; init; }
    public required string UndoManual { get; init; }
    public required string Locked { get; init; }
    public required string Reanalyze { get; init; }
    public required string ReanalyzeText { get; init; }
    public required string UseLocation { get; init; }
    public required string UseLocationHelp { get; init; }
    public required string SaveDefaults { get; init; }
    public required string DefaultsSaved { get; init; }
    public required string DesignText { get; init; }
    public required string DesignerTitle { get; init; }
    public required string DesignerHelp { get; init; }
    public required string DesignerCanvas { get; init; }
    public required string Done { get; init; }
    public required string Reset { get; init; }
    public required string Style { get; init; }
    public required string StyleClassic { get; init; }
    public required string StyleClean { get; init; }
    public required string StyleCamera { get; init; }
    public required string StyleBold { get; init; }
    public required string Text { get; init; }
    public required string TextHelp { get; init; }
    public required string InsertDate { get; init; }
    public required string InsertDay { get; init; }
    public required string Uppercase { get; init; }
    public required string Placement { get; init; }
    public required string TopLeft { get; init; }
    public required string TopCenter { get; init; }
    public required string TopRight { get; init; }
    public required string MiddleLeft { get; init; }
    public required string Center { get; init; }
    public required string MiddleRight { get; init; }
    public required string BottomLeft { get; init; }
    public required string BottomCenter { get; init; }
    public required string BottomRight { get; init; }
    public required string Rotation { get; init; }
    public required string Font { get; init; }
    public required string Size { get; init; }
    public required string Bold { get; init; }
    public required string Italic { get; init; }
    public required string LetterSpacing { get; init; }
    public required string TextColor { get; init; }
    public required string Box { get; init; }
    public required string BoxColor { get; init; }
    public required string BoxPadding { get; init; }
    public required string BoxRadius { get; init; }
    public required string Outline { get; init; }
    public required string OutlineColor { get; init; }
    public required string OutlineWidth { get; init; }
    public required string Shadow { get; init; }
    public required string ShadowStrength { get; init; }
    public required string General { get; init; }
    public required string LanguageText { get; init; }
    public required string SystemLanguage { get; init; }
    public required string Theme { get; init; }
    public required string ThemeText { get; init; }
    public required string[] Themes { get; init; }
    public required string PhotosAndProjects { get; init; }
    public required string SubfoldersText { get; init; }
    public required string CheckOnOpen { get; init; }
    public required string CheckOnOpenText { get; init; }
    public required string NewProjectSettings { get; init; }
    public required string NewProjectSettingsText { get; init; }
    public required string ExportFolder { get; init; }
    public required string ExportFolderDefault { get; init; }
    public required string Change { get; init; }
    public required string Storage { get; init; }
    public required string StorageLocation { get; init; }
    public required string OpenLocation { get; init; }
    public required string About { get; init; }
    public required string Version { get; init; }

    public required string MoreOptions { get; init; }
    public required string Align { get; init; }
    public required string AlignHelp { get; init; }
    public required string Aligning { get; init; }
    public required string AlignResult { get; init; }
    public required string AlignAll { get; init; }
    public required string AlignFailed { get; init; }
    public required string AlignZoom { get; init; }
    public required string AlignEdges { get; init; }
    public required string[] AlignEdgeChoices { get; init; }
    public required string DateTiming { get; init; }
    public required string DateTimingHelp { get; init; }
    public required string LongestGap { get; init; }
    public required string SectionProgress { get; init; }
    public required string ShowProgress { get; init; }
    public required string ProgressLook { get; init; }
    public required string[] ProgressLooks { get; init; }
    public required string ProgressPlace { get; init; }
    public required string[] ProgressPlaces { get; init; }
    public required string ProgressFollows { get; init; }
    public required string[] ProgressFollowChoices { get; init; }
    public required string ProgressDates { get; init; }
    public required string ProgressThickness { get; init; }
    public required string ProgressWidth { get; init; }
    public required string ProgressMargin { get; init; }
    public required string ProgressColor { get; init; }
    public required string ProgressTrackColor { get; init; }
    public required string Backup { get; init; }
    public required string BackupRestore { get; init; }
    public required string BackupFile { get; init; }
    public required string BackingUp { get; init; }
    public required string BackupChoice { get; init; }
    public required string BackupAll { get; init; }
    public required string BackupSelected { get; init; }
    public required string BackupSize { get; init; } // {0} = number of photos, {1} = size with unit
    public required string BackupChoiceHelp { get; init; }
    public required string BackupContinue { get; init; }
    public required string Restoring { get; init; }
    public required string ItemCount { get; init; }
    public required string BackupDone { get; init; }
    public required string BackupMissing { get; init; }
    public required string BackupFailed { get; init; }
    public required string RestoreTitle { get; init; }
    public required string RestoreText { get; init; }
    public required string RestoreFailed { get; init; }
    public required string RestoreInvalid { get; init; }
    public required string Relink { get; init; }
    public required string RelinkDone { get; init; }
    public required string RelinkNone { get; init; }
    public required string RelinkNothing { get; init; }
    public required string Watch { get; init; }
    public required string WatchText { get; init; }
    public required string AskExport { get; init; }
    public required string AskExportText { get; init; }
    public required string Updates { get; init; }
    public required string Installed { get; init; }
    public required string ViewReleaseNotes { get; init; }
    public required string CheckForUpdates { get; init; }
    public required string AutoUpdates { get; init; }
    public required string AutoUpdatesText { get; init; }
    public required string Prereleases { get; init; }
    public required string PrereleasesText { get; init; }
    public required string EarlierVersions { get; init; }
    public required string EarlierVersionsText { get; init; }
    public required string ChooseVersion { get; init; }
    public required string ReleaseNotes { get; init; }
    public required string NoReleaseNotes { get; init; }
    public required string Checked { get; init; }
    public required string InstallHint { get; init; }
    public required string CheckingUpdates { get; init; }
    public required string UpToDate { get; init; }
    public required string UpdateAvailable { get; init; }
    public required string UpdateTo { get; init; }
    public required string DownloadUpdate { get; init; }
    public required string Later { get; init; }
    public required string DownloadingUpdate { get; init; }
    public required string UpdateDownloaded { get; init; }
    public required string UpdateFailed { get; init; }
    public required string UpdateReady { get; init; }
    public required string UpdateReadyTitle { get; init; }
    public required string RestartNow { get; init; }
    public required string NoReleases { get; init; }
    public required string DownloadFailed { get; init; }
    public required string CheckFailed { get; init; }
    public required string FinishFirst { get; init; }
    public required string Stopped { get; init; }
    public required string VersionReady { get; init; }
    public required string VersionFailed { get; init; }
    public required string VersionsFailed { get; init; }
    public required string NoVersions { get; init; }
    public required string RestoreHint { get; init; }
    public required string RestoreVersion { get; init; }
    public required string ViewOnGitHub { get; init; }
    public required string PrereleaseLabel { get; init; }
    public required string NotRestorable { get; init; }
    public required string Back { get; init; }
    public required string StartFailed { get; init; }
    public required string RollbackNone { get; init; }
    public required string RollbackFailed { get; init; }
    public required string Close { get; init; }

    public string Format(string template, params object[] args) => string.Format(Culture, template, args);

    public static Strings For(AppLanguage language) => language switch
    {
        AppLanguage.English => English,
        AppLanguage.Dutch => Dutch,
        _ => CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "nl"
            || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "nl" ? Dutch : English,
    };

    public static readonly Strings English = new()
    {
        Culture = CultureInfo.GetCultureInfo("en-US"),
        Export = "Export",
        ExportVideos = "Video",
        ExportProjects = "Project files for video editors",
        ExportPremiere = "Premiere Pro, DaVinci Resolve (XML)",
        ExportFinalCut = "Final Cut Pro, DaVinci Resolve (FCPXML)",
        ExportingProject = "Exporting project file",
        ExportProjectDone = "The project file has been saved. It uses your photos from their present folder. Date text, the progress bar, auto-align and the background are not included.",
        ExportProjectFailed = "The project file could not be exported.",
        Language = "Language",
        NoMatchTitle = "No images match",
        NoMatchText = "Lower the similarity threshold or widen the date range.",
        Play = "Play", Pause = "Pause", Previous = "Previous image", Next = "Next image",
        FullScreen = "Full screen (F11)", ExitFullScreen = "Exit full screen (Esc)",
        Position = "Position", Preview = "Timelapse preview", Images = "Images in the timelapse",
        UseAsReference = "Use as reference image", Exclude = "Leave out of timelapse", ShowInFolder = "Show in folder",
        SectionImages = "Images and order",
        Order = "Order",
        Orders = ["Oldest first (back in time to today)", "Newest first (today to back in time)"],
        DateSource = "Date to use",
        DateSources = ["Automatic", "Date taken", "File created", "File modified"],
        DateSourceHelp = "Automatic uses the date taken, then a date in the file name, then the oldest file date.",
        Thinning = "Use",
        Thinnings = ["All images", "At most one per hour", "At most one per day", "At most one per week", "At most one per month"],
        FromDate = "From", ToDate = "Up to and including", PickDate = "Any date", AllDates = "Clear date range",
        IncludeSubfolders = "Include subfolders",
        SectionSimilar = "Similar images only",
        SimilarHelp = "Add one or more reference images to keep only photos that look like at least one of them. Works best for the same scene or subject from a similar angle.",
        AddReference = "Add reference images",
        RemoveReference = "Remove reference image", RemoveAllReferences = "Remove all",
        Threshold = "Similarity threshold: {0}%",
        ThresholdHelp = "Higher is stricter. Each thumbnail shows its own score.",
        MatchMode = "Compare by",
        MatchModes = ["Composition and color", "Composition only", "Color only"],
        SectionPlayback = "Timelapse",
        SecondsPerImage = "Duration per image (seconds)",
        Transition = "Transition", Transitions = ["None", "Crossfade"],
        TransitionSeconds = "Transition duration (seconds)",
        EndHold = "Extra time on last image (seconds)",
        Fit = "Image fit",
        Fits = ["Show the whole image", "Fill the frame (crops edges)", "Whole image on blurred background"],
        Background = "Background color", Backgrounds = ["Black", "White", "Gray"],
        Loop = "Repeat playback",
        SectionDate = "Date on image",
        ShowDate = "Show the date on each image",
        DateFormat = "Date format", CustomFormat = "Custom…",
        CustomFormatHelp = "d = day, M = month, y = year, H = hour, m = minute. Example: dd MMM yyyy HH:mm",
        CustomFormatInvalid = "This format is not valid; the first format is used instead.",
        SectionVideo = "Video format",
        AspectRatio = "Aspect ratio",
        AspectRatios = ["16:9 landscape", "9:16 portrait", "4:3 landscape", "3:4 portrait", "1:1 square", "21:9 ultrawide"],
        Resolution = "Resolution", FrameRate = "Frame rate", FramesPerSecond = "{0} frames per second",
        Quality = "Quality", Qualities = ["Small file", "Normal", "High"],
        Codecs = ["H.264 (plays everywhere)", "H.265 / HEVC (smaller file)"],
        EstimatedSize = "At most about {0} MB",
        StatusCount = "{0} of {1} images · {2}",
        Scanning = "Reading images… {0} of {1}",
        Comparing = "Comparing images… {0} of {1}",
        Unreadable = "Files that could not be read and were skipped: {0}",
        ReferenceFailed = "The reference image could not be read.",
        VideoFile = "MP4 video", ProjectFile = "Project file", DefaultFileName = "Timelapse",
        Exporting = "Exporting video", TimeLeft = "About {0} left", Cancel = "Cancel",
        ExportDone = "The video has been saved.",
        ExportSkipped = "Images that could not be read and were skipped: {0}",
        ExportCancelled = "The export was cancelled.",
        ExportFailed = "The video could not be exported.",
        EncoderMissing = "Windows cannot encode this combination on this computer. Choose H.264 or a lower resolution or frame rate.",
        NavNew = "New timelapse",
        NavProjects = "Projects",
        NavSettings = "Settings",
        NewTitle = "New timelapse",
        NewText = "Turn your photos into a timelapse, in the order they were taken.",
        NewSteps = "1   Add photos     →     2   Choose what matches     →     3   Export",
        DropTitle = "Drop a folder or photos here",
        DropText = "Every new timelapse is saved as a project, so you can add new photos later.",
        SelectFolder = "Select folder",
        SelectPhotos = "Select photos",
        Privacy = "Everything stays on your PC. Your photos are never changed.",
        RecentProjects = "Recent projects",
        ProjectsText = "Open a project to add new photos or change the timelapse.",
        NoProjects = "No projects yet. A new timelapse is saved here automatically.",
        TimelineNumber = "Timeline {0}",
        TimelineCount = "{0} timelines",
        Timeline = "Timeline",
        NewTimelinePhotos = "New timeline from photos",
        NewTimelineFolder = "New timeline from folder",
        RenameTimeline = "Rename timeline",
        Merge = "Merge",
        MergeTimelines = "Merge timelines",
        MergeWith = "Merge with…",
        MergeHelp = "Select two or more timelines to replace with one. Expand a timeline to review its settings. You can undo the merge.",
        MergeSettings = "Copy all settings from",
        MergeName = "Merged timeline name",
        MergeAlignment = "Auto-align",
        MergePlayback = "Playback and transitions",
        ProjectSettings = "Project settings",
        Timelines = "Timelines",
        WatchOptions = ["Use app setting", "On", "Off"],
        DeleteTimeline = "Delete timeline",
        ModeTitle = "How do you want to choose the photos?",
        ContinueText = "Continue",
        ModeManual = "Manual",
        ModeManualText = "Puts all photos in one timeline. You choose what to keep.",
        ModeAutomatic = "Automatic",
        ModeAutomaticText = "Finds photos that look alike and makes a timeline for each set.",
        MinimumSimilar = "Similar photos needed for a timeline",
        MinimumSimilarHelp = "Smaller sets are left out.",
        FindingSimilar = "Looking for similar photos… {0} of {1}",
        TimelinesFound = "New timelines: {0}. Photos that are in no timeline: {1}.",
        NoneSimilar = "There is no set of at least {0} photos that look alike, so all photos are in one timeline.",
        NoneSimilarAdded = "There is no set of at least {0} photos that look alike, so no timeline was added.",
        ProjectCount = "{0} of {1} photos",
        LastOpened = "Last used {0}",
        Open = "Open",
        Rename = "Rename",
        Duplicate = "Duplicate",
        ProjectName = "Project name",
        Save = "Save",
        Delete = "Delete",
        DeleteTitle = "Delete \"{0}\"?",
        DeleteText = "This permanently deletes the project and its selection and settings. Your photos and exported videos stay where they are.",
        ProjectDamaged = "This project could not be opened.",
        ProjectsDamaged = "Projects that could not be read: {0}",
        SaveFailed = "The project could not be saved.",
        Saving = "Saving…",
        Saved = "Saved",
        SavedHelp = "This project and every change to it are saved automatically.",
        NotSaved = "Not saved",
        NotSavedHelp = "The latest changes could not be saved. The app keeps trying.",
        Undo = "Undo",
        Redo = "Redo",
        MoreActions = "More actions",
        CheckForNew = "Check for new photos",
        Add = "Add",
        AddFolder = "Add folder",
        AddPhotos = "Add photos",
        NoPhotos = "No photos were found. If they are in subfolders, turn on subfolders in the settings.",
        NoNewPhotos = "There are no new photos.",
        AddedPhotos = "New photos: {0}. Added to the timelapse: {1}.",
        FolderUnavailable = "These folders could not be read: {0}",
        MissingPhotos = "Photos that cannot be found right now: {0}",
        AllMissingTitle = "The photos cannot be found",
        AllMissingText = "They may have been moved, or a drive is not connected.",
        New = "New",
        EmptyProjectTitle = "This project has no photos yet",
        EmptyProjectText = "Add a folder or drop photos here.",
        InTimelapse = "In timelapse ({0})",
        LeftOut = "Left out ({0})",
        Include = "Put in timelapse",
        UndoManual = "Undo choices made by hand ({0})",
        Locked = "{0} photos are locked in: their selection does not change. The options below only apply to new photos.",
        Reanalyze = "Re-analyze all photos",
        ReanalyzeText = "All photos are compared with the reference images again, so the selection can change. Choices made by hand stay.",
        UseLocation = "Use the location in photos",
        UseLocationHelp = "Photos taken close to a reference image score higher, so a changing scene is still recognized.",
        SaveDefaults = "Use these settings for new projects",
        DefaultsSaved = "New projects will start with these settings.",
        DesignText = "Design the text…",
        DesignerTitle = "Date text",
        DesignerHelp = "Drag the text to place it. Drag a corner to resize it, or the round handle to rotate it.",
        DesignerCanvas = "Design area. Use the arrow keys to move the text and plus or minus to resize it.",
        Done = "Done",
        Reset = "Reset",
        Style = "Style",
        StyleClassic = "Classic",
        StyleClean = "Clean",
        StyleCamera = "Camera",
        StyleBold = "Bold",
        Text = "Text",
        TextHelp = "{date} becomes the date and {day} the number of days since the first photo.",
        InsertDate = "+ Date",
        InsertDay = "+ Day number",
        Uppercase = "Capitals",
        Placement = "Placement",
        TopLeft = "Top left",
        TopCenter = "Top center",
        TopRight = "Top right",
        MiddleLeft = "Middle left",
        Center = "Center",
        MiddleRight = "Middle right",
        BottomLeft = "Bottom left",
        BottomCenter = "Bottom center",
        BottomRight = "Bottom right",
        Rotation = "Rotation: {0}°",
        Font = "Font",
        Size = "Size: {0}%",
        Bold = "Bold",
        Italic = "Italic",
        LetterSpacing = "Letter spacing: {0}%",
        TextColor = "Text color",
        Box = "Background",
        BoxColor = "Background color",
        BoxPadding = "Space around text: {0}%",
        BoxRadius = "Rounded corners: {0}%",
        Outline = "Outline",
        OutlineColor = "Outline color",
        OutlineWidth = "Outline width: {0}%",
        Shadow = "Shadow",
        ShadowStrength = "Shadow strength: {0}%",
        General = "General",
        LanguageText = "The language of the app and of dates on photos.",
        SystemLanguage = "Windows language",
        Theme = "Theme",
        ThemeText = "Light, dark or the same as Windows.",
        Themes = ["Same as Windows", "Light", "Dark"],
        PhotosAndProjects = "Photos and projects",
        SubfoldersText = "Also look for photos in nested folders when you add a folder.",
        CheckOnOpen = "Check for new photos when opening a project",
        CheckOnOpenText = "Only new photos are analyzed. Earlier photos stay locked in.",
        NewProjectSettings = "Settings for new projects",
        NewProjectSettingsText = "Set these from an open project, at the bottom of its options.",
        ExportFolder = "Export folder",
        ExportFolderDefault = "Videos folder",
        Change = "Change…",
        Storage = "Storage",
        StorageLocation = "Saved projects",
        OpenLocation = "Open folder",
        About = "About",
        Version = "Version {0}",
        PlayVideo = "Play video",
        MoreOptions = "More options",
        Align = "Keep the scene in place (auto-align)",
        AlignHelp = "Shifts, rotates and scales each photo so that buildings and other fixed things stay in the same place.",
        Aligning = "Aligning photos…",
        AlignResult = "Aligned: {0} of {1} photos. The others were taken from a place that is too different.",
        AlignAll = "All {0} photos are aligned.",
        AlignFailed = "The photos could not be aligned.",
        AlignZoom = "Zoom in to hide empty edges: {0}%",
        AlignEdges = "Empty edges",
        AlignEdgeChoices = ["Blurred photo", "Background color"],
        DateTiming = "Timing based on real dates",
        DateTimingHelp = "A longer break between two photos also lasts longer in the video. The total duration stays about the same.",
        LongestGap = "Longest time for one photo (× normal)",
        SectionProgress = "Progress bar",
        ShowProgress = "Show a progress bar in the video",
        ProgressLook = "Style",
        ProgressLooks = ["Bar", "Bar with dot", "Timeline with a mark per photo"],
        ProgressPlace = "Place",
        ProgressPlaces = ["Bottom", "Top"],
        ProgressFollows = "Follows",
        ProgressFollowChoices = ["Time in the video", "Dates of the photos"],
        ProgressDates = "Show first and last date",
        ProgressThickness = "Thickness: {0}%",
        ProgressWidth = "Width: {0}%",
        ProgressMargin = "Distance from edge: {0}%",
        ProgressColor = "Color",
        ProgressTrackColor = "Background color",
        Backup = "Back up project…",
        BackupRestore = "Restore backup",
        BackupFile = "Timelapse Maker backup",
        BackingUp = "Making a backup",
        BackupChoice = "Which photos should be in the backup?",
        BackupAll = "All photos",
        BackupSelected = "Only photos in the timelapse",
        BackupSize = "{0} photos · about {1}",
        BackupChoiceHelp = "Reference images are always included. With only the photos in the timelapse, photos that were left out cannot be put back after restoring.",
        BackupContinue = "Choose where to save",
        Restoring = "Restoring the backup",
        ItemCount = "{0} of {1} photos",
        BackupDone = "The backup is ready, including {0} photos.",
        BackupMissing = "Photos that could not be found and are not in the backup: {0}.",
        BackupFailed = "The backup could not be made.",
        RestoreTitle = "Where should the photos go?",
        RestoreText = "Choose a folder. The photos are placed in a new folder inside it.",
        RestoreFailed = "The backup could not be restored.",
        RestoreInvalid = "This file is not a backup of Timelapse Maker, or it is damaged.",
        Relink = "Find moved photos…",
        RelinkDone = "Photos found: {0}.",
        RelinkNone = "None of the missing photos are in this folder. Choose the folder the photos are in now.",
        RelinkNothing = "No photos are missing.",
        Watch = "Add new photos automatically",
        WatchText = "Watches the folders of the open project and adds new photos as soon as they appear.",
        AskExport = "Always ask where to export",
        AskExportText = "When off, exports go straight to the export folder. Existing files are never replaced.",
        Updates = "Updates",
        Installed = "Installed",
        ViewReleaseNotes = "View release notes",
        CheckForUpdates = "Check for updates",
        AutoUpdates = "Automatic updates",
        AutoUpdatesText = "Check for and download updates at startup. Restart when ready to install.",
        Prereleases = "Include prereleases",
        PrereleasesText = "Get early versions from GitHub. They can be less stable.",
        EarlierVersions = "Earlier versions",
        EarlierVersionsText = "Go back to a version published on GitHub.",
        ChooseVersion = "Choose version…",
        ReleaseNotes = "Release notes",
        NoReleaseNotes = "No release notes were provided.",
        Checked = "Checked {0}.",
        InstallHint = "Install Timelapse Maker with its setup program to enable updates.",
        CheckingUpdates = "Checking for updates…",
        UpToDate = "You’re up to date.",
        UpdateAvailable = "Version {0} is available.",
        UpdateTo = "Update to {0}",
        DownloadUpdate = "Download update",
        Later = "Later",
        DownloadingUpdate = "Downloading update · {0}",
        UpdateDownloaded = "Update downloaded.",
        UpdateFailed = "Couldn’t check for or install updates.",
        UpdateReady = "Update ready",
        UpdateReadyTitle = "Update ready · {0}",
        RestartNow = "Restart now",
        NoReleases = "No Windows updates have been published on GitHub yet.",
        DownloadFailed = "Couldn’t download the update. Check your connection and free disk space, then try again.",
        CheckFailed = "Couldn’t check GitHub Releases. Check your connection or try again later.",
        FinishFirst = "Wait until the app is done with your photos or video.",
        Stopped = "Stopped.",
        VersionReady = "Version {0} is ready to restore",
        VersionFailed = "Couldn’t get this version from GitHub. Check your internet connection and try again.",
        VersionsFailed = "Couldn’t get the versions from GitHub. Check your internet connection and try again.",
        NoVersions = "No earlier versions were found on GitHub.",
        RestoreHint = "Timelapse Maker downloads this version and restarts. Automatic updates are turned off so it stays installed. Settings and features added later may be unavailable.",
        RestoreVersion = "Restore",
        ViewOnGitHub = "View on GitHub",
        PrereleaseLabel = "Prerelease",
        NotRestorable = "This version can’t be restored from the app. Download its installer from GitHub.",
        Back = "Back",
        StartFailed = "Version {0} did not start correctly. Download and restore an earlier version?",
        RollbackNone = "No compatible earlier stable release was found.",
        RollbackFailed = "Could not restore an earlier version.",
        Close = "Close",
    };

    public static readonly Strings Dutch = new()
    {
        Culture = CultureInfo.GetCultureInfo("nl-NL"),
        Export = "Exporteren",
        ExportVideos = "Video",
        ExportProjects = "Projectbestanden voor videobewerking",
        ExportPremiere = "Premiere Pro, DaVinci Resolve (XML)",
        ExportFinalCut = "Final Cut Pro, DaVinci Resolve (FCPXML)",
        ExportingProject = "Projectbestand exporteren",
        ExportProjectDone = "Het projectbestand is opgeslagen. Het gebruikt je foto's uit hun huidige map. Datumtekst, de voortgangsbalk, automatisch uitlijnen en de achtergrond zitten er niet in.",
        ExportProjectFailed = "Het projectbestand kan niet worden geëxporteerd.",
        Language = "Taal",
        NoMatchTitle = "Geen passende afbeeldingen",
        NoMatchText = "Verlaag de gelijkenisdrempel of kies een ruimere periode.",
        Play = "Afspelen", Pause = "Pauzeren", Previous = "Vorige afbeelding", Next = "Volgende afbeelding",
        FullScreen = "Volledig scherm (F11)", ExitFullScreen = "Volledig scherm sluiten (Esc)",
        Position = "Positie", Preview = "Voorbeeld van de timelapse", Images = "Afbeeldingen in de timelapse",
        UseAsReference = "Als referentieafbeelding gebruiken", Exclude = "Weglaten uit timelapse", ShowInFolder = "In map weergeven",
        SectionImages = "Afbeeldingen en volgorde",
        Order = "Volgorde",
        Orders = ["Oudste eerst (van vroeger naar nu)", "Nieuwste eerst (van nu naar vroeger)"],
        DateSource = "Te gebruiken datum",
        DateSources = ["Automatisch", "Opnamedatum", "Bestand gemaakt", "Bestand gewijzigd"],
        DateSourceHelp = "Automatisch gebruikt de opnamedatum, anders een datum in de bestandsnaam, anders de oudste bestandsdatum.",
        Thinning = "Gebruik",
        Thinnings = ["Alle afbeeldingen", "Maximaal één per uur", "Maximaal één per dag", "Maximaal één per week", "Maximaal één per maand"],
        FromDate = "Vanaf", ToDate = "Tot en met", PickDate = "Elke datum", AllDates = "Periode wissen",
        IncludeSubfolders = "Inclusief submappen",
        SectionSimilar = "Alleen gelijkende afbeeldingen",
        SimilarHelp = "Voeg een of meer referentieafbeeldingen toe om alleen foto's te houden die op minstens één daarvan lijken. Werkt het best bij dezelfde plek of hetzelfde onderwerp vanuit een vergelijkbare hoek.",
        AddReference = "Referentieafbeeldingen toevoegen",
        RemoveReference = "Referentieafbeelding verwijderen", RemoveAllReferences = "Alles verwijderen",
        Threshold = "Gelijkenisdrempel: {0}%",
        ThresholdHelp = "Hoger is strenger. Bij elke miniatuur staat de eigen score.",
        MatchMode = "Vergelijken op",
        MatchModes = ["Compositie en kleur", "Alleen compositie", "Alleen kleur"],
        SectionPlayback = "Timelapse",
        SecondsPerImage = "Duur per afbeelding (seconden)",
        Transition = "Overgang", Transitions = ["Geen", "Vloeiend"],
        TransitionSeconds = "Duur van overgang (seconden)",
        EndHold = "Extra tijd op laatste afbeelding (seconden)",
        Fit = "Beeldvulling",
        Fits = ["Hele afbeelding tonen", "Beeld vullen (snijdt randen af)", "Hele afbeelding op vage achtergrond"],
        Background = "Achtergrondkleur", Backgrounds = ["Zwart", "Wit", "Grijs"],
        Loop = "Afspelen herhalen",
        SectionDate = "Datum op afbeelding",
        ShowDate = "Datum op elke afbeelding tonen",
        DateFormat = "Datumnotatie", CustomFormat = "Aangepast…",
        CustomFormatHelp = "d = dag, M = maand, y = jaar, H = uur, m = minuut. Voorbeeld: dd MMM yyyy HH:mm",
        CustomFormatInvalid = "Deze notatie is ongeldig; de eerste notatie wordt gebruikt.",
        SectionVideo = "Videoformaat",
        AspectRatio = "Beeldverhouding",
        AspectRatios = ["16:9 liggend", "9:16 staand", "4:3 liggend", "3:4 staand", "1:1 vierkant", "21:9 ultrabreed"],
        Resolution = "Resolutie", FrameRate = "Beeldsnelheid", FramesPerSecond = "{0} beelden per seconde",
        Quality = "Kwaliteit", Qualities = ["Klein bestand", "Normaal", "Hoog"],
        Codecs = ["H.264 (speelt overal af)", "H.265 / HEVC (kleiner bestand)"],
        EstimatedSize = "Hooguit ongeveer {0} MB",
        StatusCount = "{0} van {1} afbeeldingen · {2}",
        Scanning = "Afbeeldingen lezen… {0} van {1}",
        Comparing = "Afbeeldingen vergelijken… {0} van {1}",
        Unreadable = "Bestanden die niet konden worden gelezen en zijn overgeslagen: {0}",
        ReferenceFailed = "De referentieafbeelding kan niet worden gelezen.",
        VideoFile = "MP4-video", ProjectFile = "Projectbestand", DefaultFileName = "Timelapse",
        Exporting = "Video exporteren", TimeLeft = "Nog ongeveer {0}", Cancel = "Annuleren",
        ExportDone = "De video is opgeslagen.",
        ExportSkipped = "Afbeeldingen die niet konden worden gelezen en zijn overgeslagen: {0}",
        ExportCancelled = "Het exporteren is geannuleerd.",
        ExportFailed = "De video kan niet worden geëxporteerd.",
        EncoderMissing = "Windows kan deze combinatie op deze computer niet coderen. Kies H.264 of een lagere resolutie of beeldsnelheid.",
        NavNew = "Nieuwe timelapse",
        NavProjects = "Projecten",
        NavSettings = "Instellingen",
        NewTitle = "Nieuwe timelapse",
        NewText = "Maak van je foto's een timelapse, in de volgorde waarin ze zijn gemaakt.",
        NewSteps = "1   Foto's toevoegen     →     2   Kiezen wat past     →     3   Exporteren",
        DropTitle = "Sleep een map of foto's hierheen",
        DropText = "Elke nieuwe timelapse wordt als project bewaard, zodat je later nieuwe foto's kunt toevoegen.",
        SelectFolder = "Map kiezen",
        SelectPhotos = "Foto's kiezen",
        Privacy = "Alles blijft op je pc. Je foto's worden nooit gewijzigd.",
        RecentProjects = "Recente projecten",
        ProjectsText = "Open een project om nieuwe foto's toe te voegen of de timelapse aan te passen.",
        NoProjects = "Nog geen projecten. Een nieuwe timelapse wordt hier automatisch bewaard.",
        TimelineNumber = "Tijdlijn {0}",
        TimelineCount = "{0} tijdlijnen",
        Timeline = "Tijdlijn",
        NewTimelinePhotos = "Nieuwe tijdlijn met foto's",
        NewTimelineFolder = "Nieuwe tijdlijn met map",
        RenameTimeline = "Naam van tijdlijn wijzigen",
        Merge = "Samenvoegen",
        MergeTimelines = "Tijdlijnen samenvoegen",
        MergeWith = "Samenvoegen met…",
        MergeHelp = "Kies minstens twee tijdlijnen om samen te voegen. Klap een tijdlijn open om de instellingen te bekijken. Je kunt het samenvoegen ongedaan maken.",
        MergeSettings = "Alle instellingen overnemen van",
        MergeName = "Naam van de samengevoegde tijdlijn",
        MergeAlignment = "Automatisch uitlijnen",
        MergePlayback = "Afspelen en overgangen",
        ProjectSettings = "Projectinstellingen",
        Timelines = "Tijdlijnen",
        WatchOptions = ["Appinstelling gebruiken", "Aan", "Uit"],
        DeleteTimeline = "Tijdlijn verwijderen",
        ModeTitle = "Hoe wil je de foto's kiezen?",
        ContinueText = "Doorgaan",
        ModeManual = "Handmatig",
        ModeManualText = "Zet alle foto's in één tijdlijn. Je kiest zelf wat erin blijft.",
        ModeAutomatic = "Automatisch",
        ModeAutomaticText = "Zoekt foto's die op elkaar lijken en maakt voor elke groep een tijdlijn.",
        MinimumSimilar = "Aantal gelijkende foto's voor een tijdlijn",
        MinimumSimilarHelp = "Kleinere groepen worden weggelaten.",
        FindingSimilar = "Gelijkende foto's zoeken… {0} van {1}",
        TimelinesFound = "Nieuwe tijdlijnen: {0}. Foto's die in geen tijdlijn zitten: {1}.",
        NoneSimilar = "Er is geen groep van minstens {0} foto's die op elkaar lijken. Daarom staan alle foto's in één tijdlijn.",
        NoneSimilarAdded = "Er is geen groep van minstens {0} foto's die op elkaar lijken. Daarom is er geen tijdlijn toegevoegd.",
        ProjectCount = "{0} van {1} foto's",
        LastOpened = "Laatst gebruikt {0}",
        Open = "Openen",
        Rename = "Naam wijzigen",
        Duplicate = "Dupliceren",
        ProjectName = "Projectnaam",
        Save = "Opslaan",
        Delete = "Verwijderen",
        DeleteTitle = "\"{0}\" verwijderen?",
        DeleteText = "Hiermee worden het project en de bijbehorende selectie en instellingen definitief verwijderd. Je foto's en geëxporteerde video's blijven staan.",
        ProjectDamaged = "Dit project kan niet worden geopend.",
        ProjectsDamaged = "Projecten die niet konden worden gelezen: {0}",
        SaveFailed = "Het project kan niet worden opgeslagen.",
        Saving = "Opslaan…",
        Saved = "Opgeslagen",
        SavedHelp = "Dit project en alle wijzigingen worden automatisch opgeslagen.",
        NotSaved = "Niet opgeslagen",
        NotSavedHelp = "De laatste wijzigingen konden niet worden opgeslagen. De app blijft het proberen.",
        Undo = "Ongedaan maken",
        Redo = "Opnieuw uitvoeren",
        MoreActions = "Meer acties",
        CheckForNew = "Nieuwe foto's zoeken",
        Add = "Toevoegen",
        AddFolder = "Map toevoegen",
        AddPhotos = "Foto's toevoegen",
        NoPhotos = "Er zijn geen foto's gevonden. Staan ze in submappen? Zet submappen dan aan bij de instellingen.",
        NoNewPhotos = "Er zijn geen nieuwe foto's.",
        AddedPhotos = "Nieuwe foto's: {0}. Toegevoegd aan de timelapse: {1}.",
        FolderUnavailable = "Deze mappen konden niet worden gelezen: {0}",
        MissingPhotos = "Foto's die nu niet te vinden zijn: {0}",
        AllMissingTitle = "De foto's zijn niet te vinden",
        AllMissingText = "Misschien zijn ze verplaatst of is een schijf niet aangesloten.",
        New = "Nieuw",
        EmptyProjectTitle = "Dit project heeft nog geen foto's",
        EmptyProjectText = "Voeg een map toe of sleep foto's hierheen.",
        InTimelapse = "In timelapse ({0})",
        LeftOut = "Weggelaten ({0})",
        Include = "In timelapse zetten",
        UndoManual = "Handmatige keuzes ongedaan maken ({0})",
        Locked = "{0} foto's liggen vast: hun selectie verandert niet. De opties hieronder gelden alleen voor nieuwe foto's.",
        Reanalyze = "Alle foto's opnieuw analyseren",
        ReanalyzeText = "Alle foto's worden opnieuw met de referentieafbeeldingen vergeleken, dus de selectie kan veranderen. Handmatige keuzes blijven behouden.",
        UseLocation = "Locatie in foto's gebruiken",
        UseLocationHelp = "Foto's die dicht bij een referentieafbeelding zijn gemaakt scoren hoger, zodat een veranderend beeld toch wordt herkend.",
        SaveDefaults = "Deze instellingen voor nieuwe projecten gebruiken",
        DefaultsSaved = "Nieuwe projecten beginnen voortaan met deze instellingen.",
        DesignText = "Tekst ontwerpen…",
        DesignerTitle = "Datumtekst",
        DesignerHelp = "Sleep de tekst naar de gewenste plek. Sleep een hoek om de grootte te wijzigen of het rondje om te draaien.",
        DesignerCanvas = "Ontwerpvlak. Verplaats de tekst met de pijltoetsen en wijzig de grootte met plus of min.",
        Done = "Gereed",
        Reset = "Herstellen",
        Style = "Stijl",
        StyleClassic = "Klassiek",
        StyleClean = "Strak",
        StyleCamera = "Camera",
        StyleBold = "Krachtig",
        Text = "Tekst",
        TextHelp = "{date} wordt de datum en {day} het aantal dagen sinds de eerste foto.",
        InsertDate = "+ Datum",
        InsertDay = "+ Dagnummer",
        Uppercase = "Hoofdletters",
        Placement = "Plaats",
        TopLeft = "Linksboven",
        TopCenter = "Middenboven",
        TopRight = "Rechtsboven",
        MiddleLeft = "Linksmidden",
        Center = "Midden",
        MiddleRight = "Rechtsmidden",
        BottomLeft = "Linksonder",
        BottomCenter = "Middenonder",
        BottomRight = "Rechtsonder",
        Rotation = "Draaiing: {0}°",
        Font = "Lettertype",
        Size = "Grootte: {0}%",
        Bold = "Vet",
        Italic = "Cursief",
        LetterSpacing = "Letterafstand: {0}%",
        TextColor = "Tekstkleur",
        Box = "Achtergrond",
        BoxColor = "Achtergrondkleur",
        BoxPadding = "Ruimte rond tekst: {0}%",
        BoxRadius = "Afgeronde hoeken: {0}%",
        Outline = "Omlijning",
        OutlineColor = "Kleur van omlijning",
        OutlineWidth = "Dikte van omlijning: {0}%",
        Shadow = "Schaduw",
        ShadowStrength = "Sterkte van schaduw: {0}%",
        General = "Algemeen",
        LanguageText = "De taal van de app en van datums op foto's.",
        SystemLanguage = "Windows-taal",
        Theme = "Thema",
        ThemeText = "Licht, donker of hetzelfde als Windows.",
        Themes = ["Zelfde als Windows", "Licht", "Donker"],
        PhotosAndProjects = "Foto's en projecten",
        SubfoldersText = "Zoek ook in onderliggende mappen als je een map toevoegt.",
        CheckOnOpen = "Nieuwe foto's zoeken bij openen van project",
        CheckOnOpenText = "Alleen nieuwe foto's worden geanalyseerd. Eerdere foto's blijven vastliggen.",
        NewProjectSettings = "Instellingen voor nieuwe projecten",
        NewProjectSettingsText = "Stel deze in vanuit een geopend project, onderaan de opties.",
        ExportFolder = "Exportmap",
        ExportFolderDefault = "Map Video's",
        Change = "Wijzigen…",
        Storage = "Opslag",
        StorageLocation = "Bewaarde projecten",
        OpenLocation = "Map openen",
        About = "Over",
        Version = "Versie {0}",
        PlayVideo = "Video afspelen",
        MoreOptions = "Meer opties",
        Align = "Beeld op zijn plek houden (automatisch uitlijnen)",
        AlignHelp = "Verschuift, draait en schaalt elke foto, zodat gebouwen en andere vaste dingen op dezelfde plek blijven.",
        Aligning = "Foto's uitlijnen…",
        AlignResult = "Uitgelijnd: {0} van {1} foto's. De andere zijn vanaf een te andere plek gemaakt.",
        AlignAll = "Alle {0} foto's zijn uitgelijnd.",
        AlignFailed = "De foto's konden niet worden uitgelijnd.",
        AlignZoom = "Inzoomen om lege randen te verbergen: {0}%",
        AlignEdges = "Lege randen",
        AlignEdgeChoices = ["Vervaagde foto", "Achtergrondkleur"],
        DateTiming = "Tempo op basis van echte datums",
        DateTimingHelp = "Een langere pauze tussen twee foto's duurt ook langer in de video. De totale duur blijft ongeveer gelijk.",
        LongestGap = "Langste tijd voor één foto (× normaal)",
        SectionProgress = "Voortgangsbalk",
        ShowProgress = "Voortgangsbalk in de video tonen",
        ProgressLook = "Stijl",
        ProgressLooks = ["Balk", "Balk met punt", "Tijdlijn met een streepje per foto"],
        ProgressPlace = "Plaats",
        ProgressPlaces = ["Onderaan", "Bovenaan"],
        ProgressFollows = "Volgt",
        ProgressFollowChoices = ["Tijd in de video", "Datums van de foto's"],
        ProgressDates = "Eerste en laatste datum tonen",
        ProgressThickness = "Dikte: {0}%",
        ProgressWidth = "Breedte: {0}%",
        ProgressMargin = "Afstand tot rand: {0}%",
        ProgressColor = "Kleur",
        ProgressTrackColor = "Achtergrondkleur",
        Backup = "Back-up van project maken…",
        BackupRestore = "Back-up terugzetten",
        BackupFile = "Back-up van Timelapse Maker",
        BackingUp = "Back-up maken",
        BackupChoice = "Welke foto's moeten in de back-up?",
        BackupAll = "Alle foto's",
        BackupSelected = "Alleen foto's in de timelapse",
        BackupSize = "{0} foto's · ongeveer {1}",
        BackupChoiceHelp = "Referentieafbeeldingen gaan altijd mee. Met alleen de foto's in de timelapse kun je weggelaten foto's na het terugzetten niet meer toevoegen.",
        BackupContinue = "Opslaglocatie kiezen",
        Restoring = "Back-up terugzetten",
        ItemCount = "{0} van {1} foto's",
        BackupDone = "De back-up is klaar, met {0} foto's.",
        BackupMissing = "Foto's die niet zijn gevonden en niet in de back-up zitten: {0}.",
        BackupFailed = "De back-up kon niet worden gemaakt.",
        RestoreTitle = "Waar moeten de foto's komen?",
        RestoreText = "Kies een map. De foto's komen daar in een nieuwe map.",
        RestoreFailed = "De back-up kon niet worden teruggezet.",
        RestoreInvalid = "Dit bestand is geen back-up van Timelapse Maker of is beschadigd.",
        Relink = "Verplaatste foto's zoeken…",
        RelinkDone = "Foto's gevonden: {0}.",
        RelinkNone = "Geen van de ontbrekende foto's staat in deze map. Kies de map waar de foto's nu in staan.",
        RelinkNothing = "Er ontbreken geen foto's.",
        Watch = "Nieuwe foto's automatisch toevoegen",
        WatchText = "Houdt de mappen van het geopende project in de gaten en voegt nieuwe foto's toe zodra ze verschijnen.",
        AskExport = "Altijd vragen waar de export moet komen",
        AskExportText = "Als dit uit staat, gaan exports direct naar de exportmap. Bestaande bestanden worden nooit vervangen.",
        Updates = "Updates",
        Installed = "Geïnstalleerd",
        ViewReleaseNotes = "Versieopmerkingen bekijken",
        CheckForUpdates = "Zoeken naar updates",
        AutoUpdates = "Automatische updates",
        AutoUpdatesText = "Zoek en download updates bij het opstarten. Start opnieuw wanneer je de update wilt installeren.",
        Prereleases = "Voorlopige versies meenemen",
        PrereleasesText = "Ontvang vroege versies van GitHub. Deze kunnen minder stabiel zijn.",
        EarlierVersions = "Eerdere versies",
        EarlierVersionsText = "Ga terug naar een versie die op GitHub is gepubliceerd.",
        ChooseVersion = "Versie kiezen…",
        ReleaseNotes = "Versieopmerkingen",
        NoReleaseNotes = "Er zijn geen versieopmerkingen opgegeven.",
        Checked = "Gecontroleerd op {0}.",
        InstallHint = "Installeer Timelapse Maker met het installatieprogramma om updates in te schakelen.",
        CheckingUpdates = "Zoeken naar updates…",
        UpToDate = "Je hebt de nieuwste versie.",
        UpdateAvailable = "Versie {0} is beschikbaar.",
        UpdateTo = "Bijwerken naar {0}",
        DownloadUpdate = "Update downloaden",
        Later = "Later",
        DownloadingUpdate = "Update downloaden · {0}",
        UpdateDownloaded = "Update gedownload.",
        UpdateFailed = "Zoeken naar updates of installeren is mislukt.",
        UpdateReady = "Update gereed",
        UpdateReadyTitle = "Update gereed · {0}",
        RestartNow = "Nu opnieuw starten",
        NoReleases = "Er zijn nog geen Windows-updates op GitHub gepubliceerd.",
        DownloadFailed = "Kan de update niet downloaden. Controleer je verbinding en vrije schijfruimte en probeer het opnieuw.",
        CheckFailed = "Kan GitHub Releases niet controleren. Controleer je verbinding of probeer het later opnieuw.",
        FinishFirst = "Wacht tot de app klaar is met je foto's of video.",
        Stopped = "Gestopt.",
        VersionReady = "Versie {0} is klaar om terug te zetten",
        VersionFailed = "Kan deze versie niet ophalen van GitHub. Controleer je internetverbinding en probeer het opnieuw.",
        VersionsFailed = "De versies konden niet van GitHub worden opgehaald. Controleer je internetverbinding en probeer het opnieuw.",
        NoVersions = "Geen eerdere versies gevonden op GitHub.",
        RestoreHint = "Timelapse Maker downloadt deze versie en start opnieuw. Automatische updates worden uitgezet, zodat deze versie geïnstalleerd blijft. Latere instellingen en functies zijn mogelijk niet beschikbaar.",
        RestoreVersion = "Terugzetten",
        ViewOnGitHub = "Bekijken op GitHub",
        PrereleaseLabel = "Voorlopige versie",
        NotRestorable = "Deze versie kan niet vanuit de app worden teruggezet. Download het installatieprogramma van GitHub.",
        Back = "Terug",
        StartFailed = "Versie {0} is niet goed gestart. Een eerdere versie downloaden en terugzetten?",
        RollbackNone = "Geen geschikte eerdere stabiele versie gevonden.",
        RollbackFailed = "Kan geen eerdere versie terugzetten.",
        Close = "Sluiten",
    };
}
