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

    public required string OpenFolder { get; init; }
    public required string Export { get; init; }
    public required string Language { get; init; }
    public required string EmptyTitle { get; init; }
    public required string EmptyText { get; init; }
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
    public required string RestoreExcluded { get; init; } // {0} = count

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
    public required string StampPosition { get; init; }
    public required string[] StampPositions { get; init; }
    public required string StampColor { get; init; }
    public required string[] StampColors { get; init; }
    public required string StampSize { get; init; }
    public required string StampBox { get; init; }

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
    public required string NoImagesInFolder { get; init; }
    public required string FolderFailed { get; init; }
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
        OpenFolder = "Open folder",
        Export = "Export to MP4",
        Language = "Language",
        EmptyTitle = "Turn a folder of photos into a timelapse",
        EmptyText = "Choose a folder, or drop one here. Your photos are never changed.",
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
        RestoreExcluded = "Restore left-out images ({0})",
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
        StampPosition = "Position",
        StampPositions = ["Top left", "Top center", "Top right", "Bottom left", "Bottom center", "Bottom right"],
        StampColor = "Text color", StampColors = ["White", "Black", "Yellow", "Orange"],
        StampSize = "Text size", StampBox = "Background behind the text",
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
        NoImagesInFolder = "There are no images in this folder. Try including subfolders.",
        FolderFailed = "The folder could not be opened.",
        ReferenceFailed = "The reference image could not be read.",
        VideoFile = "MP4 video", DefaultFileName = "Timelapse",
        Exporting = "Exporting video", TimeLeft = "About {0} left", Cancel = "Cancel",
        ExportDone = "The video has been saved.",
        ExportSkipped = "Images that could not be read and were skipped: {0}",
        ExportCancelled = "The export was cancelled.",
        ExportFailed = "The video could not be exported.",
        EncoderMissing = "Windows cannot encode this combination on this computer. Choose H.264 or a lower resolution or frame rate.",
        PlayVideo = "Play video",
    };

    public static readonly Strings Dutch = new()
    {
        Culture = CultureInfo.GetCultureInfo("nl-NL"),
        OpenFolder = "Map openen",
        Export = "Exporteren naar MP4",
        Language = "Taal",
        EmptyTitle = "Maak een timelapse van een map met foto's",
        EmptyText = "Kies een map of sleep er een hierheen. Je foto's worden nooit gewijzigd.",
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
        RestoreExcluded = "Weggelaten afbeeldingen terugzetten ({0})",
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
        StampPosition = "Positie",
        StampPositions = ["Linksboven", "Middenboven", "Rechtsboven", "Linksonder", "Middenonder", "Rechtsonder"],
        StampColor = "Tekstkleur", StampColors = ["Wit", "Zwart", "Geel", "Oranje"],
        StampSize = "Tekstgrootte", StampBox = "Achtergrond achter de tekst",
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
        NoImagesInFolder = "Er staan geen afbeeldingen in deze map. Probeer submappen mee te nemen.",
        FolderFailed = "De map kan niet worden geopend.",
        ReferenceFailed = "De referentieafbeelding kan niet worden gelezen.",
        VideoFile = "MP4-video", DefaultFileName = "Timelapse",
        Exporting = "Video exporteren", TimeLeft = "Nog ongeveer {0}", Cancel = "Annuleren",
        ExportDone = "De video is opgeslagen.",
        ExportSkipped = "Afbeeldingen die niet konden worden gelezen en zijn overgeslagen: {0}",
        ExportCancelled = "Het exporteren is geannuleerd.",
        ExportFailed = "De video kan niet worden geëxporteerd.",
        EncoderMissing = "Windows kan deze combinatie op deze computer niet coderen. Kies H.264 of een lagere resolutie of beeldsnelheid.",
        PlayVideo = "Video afspelen",
    };
}
