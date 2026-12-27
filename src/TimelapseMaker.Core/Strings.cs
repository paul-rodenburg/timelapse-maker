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
    public required string Codec { get; init; }
    public required string[] Codecs { get; init; }
    public required string EstimatedSize { get; init; } // {0} = MB

    public required string StatusCount { get; init; } // {0} = used, {1} = found, {2} = length
    public required string Scanning { get; init; } // {0} = done, {1} = total
    public required string Comparing { get; init; } // {0} = done, {1} = total
    public required string Unreadable { get; init; } // {0} = count
    public required string ReferenceFailed { get; init; }

    public required string VideoFile { get; init; }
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
    public required string ProjectCount { get; init; }
    public required string LastOpened { get; init; }
    public required string Open { get; init; }
    public required string Rename { get; init; }
    public required string ProjectName { get; init; }
    public required string Save { get; init; }
    public required string Delete { get; init; }
    public required string DeleteTitle { get; init; }
    public required string DeleteText { get; init; }
    public required string ProjectDamaged { get; init; }
    public required string ProjectsDamaged { get; init; }
    public required string SaveFailed { get; init; }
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
        Export = "Export to MP4",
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
        Codec = "Compression", Codecs = ["H.264 (plays everywhere)", "H.265 / HEVC (smaller file)"],
        EstimatedSize = "At most about {0} MB",
        StatusCount = "{0} of {1} images · {2}",
        Scanning = "Reading images… {0} of {1}",
        Comparing = "Comparing images… {0} of {1}",
        Unreadable = "Files that could not be read and were skipped: {0}",
        ReferenceFailed = "The reference image could not be read.",
        VideoFile = "MP4 video", DefaultFileName = "Timelapse",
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
        ProjectCount = "{0} of {1} photos",
        LastOpened = "Last used {0}",
        Open = "Open",
        Rename = "Rename",
        ProjectName = "Project name",
        Save = "Save",
        Delete = "Delete",
        DeleteTitle = "Delete \"{0}\"?",
        DeleteText = "This permanently deletes the project and its selection and settings. Your photos and exported videos stay where they are.",
        ProjectDamaged = "This project could not be opened.",
        ProjectsDamaged = "Projects that could not be read: {0}",
        SaveFailed = "The project could not be saved.",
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
    };

    public static readonly Strings Dutch = new()
    {
        Culture = CultureInfo.GetCultureInfo("nl-NL"),
        Export = "Exporteren naar MP4",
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
        Codec = "Compressie", Codecs = ["H.264 (speelt overal af)", "H.265 / HEVC (kleiner bestand)"],
        EstimatedSize = "Hooguit ongeveer {0} MB",
        StatusCount = "{0} van {1} afbeeldingen · {2}",
        Scanning = "Afbeeldingen lezen… {0} van {1}",
        Comparing = "Afbeeldingen vergelijken… {0} van {1}",
        Unreadable = "Bestanden die niet konden worden gelezen en zijn overgeslagen: {0}",
        ReferenceFailed = "De referentieafbeelding kan niet worden gelezen.",
        VideoFile = "MP4-video", DefaultFileName = "Timelapse",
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
        ProjectCount = "{0} van {1} foto's",
        LastOpened = "Laatst gebruikt {0}",
        Open = "Openen",
        Rename = "Naam wijzigen",
        ProjectName = "Projectnaam",
        Save = "Opslaan",
        Delete = "Verwijderen",
        DeleteTitle = "\"{0}\" verwijderen?",
        DeleteText = "Hiermee worden het project en de bijbehorende selectie en instellingen definitief verwijderd. Je foto's en geëxporteerde video's blijven staan.",
        ProjectDamaged = "Dit project kan niet worden geopend.",
        ProjectsDamaged = "Projecten die niet konden worden gelezen: {0}",
        SaveFailed = "Het project kan niet worden opgeslagen.",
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
    };
}
