import Foundation

/// Every text in the app, in English and Dutch. Both are needed for each text, so a translation cannot be forgotten.
/// Arrays follow the order of the matching enum. Texts only the Mac app has are in MacStrings.swift.
enum L {
    static var export: String { t("Export", "Exporteren") }
    static var exportVideos: String { t("Video", "Video") }
    static var exportProjects: String { t("Project files for video editors", "Projectbestanden voor videobewerking") }
    static var exportPremiere: String { t("Premiere Pro, DaVinci Resolve (XML)", "Premiere Pro, DaVinci Resolve (XML)") }
    static var exportFinalCut: String { t("Final Cut Pro, DaVinci Resolve (FCPXML)", "Final Cut Pro, DaVinci Resolve (FCPXML)") }
    static var exportingProject: String { t("Exporting project file", "Projectbestand exporteren") }
    static var exportProjectDone: String { t("The project file has been saved. It uses your photos from their present folder. Date text, the progress bar, auto-align and the background are not included.", "Het projectbestand is opgeslagen. Het gebruikt je foto's uit hun huidige map. Datumtekst, de voortgangsbalk, automatisch uitlijnen en de achtergrond zitten er niet in.") }
    static var exportProjectFailed: String { t("The project file could not be exported.", "Het projectbestand kan niet worden geëxporteerd.") }
    static var language: String { t("Language", "Taal") }
    static var noMatchTitle: String { t("No images match", "Geen passende afbeeldingen") }
    static var noMatchText: String { t("Lower the similarity threshold or widen the date range.", "Verlaag de gelijkenisdrempel of kies een ruimere periode.") }
    static var play: String { t("Play", "Afspelen") }
    static var pause: String { t("Pause", "Pauzeren") }
    static var previous: String { t("Previous image", "Vorige afbeelding") }
    static var next: String { t("Next image", "Volgende afbeelding") }
    static var fullScreen: String { t("Full screen", "Volledig scherm") }
    static var exitFullScreen: String { t("Exit full screen (Esc)", "Volledig scherm sluiten (Esc)") }
    static var position: String { t("Position", "Positie") }
    static var preview: String { t("Timelapse preview", "Voorbeeld van de timelapse") }
    static var images: String { t("Images in the timelapse", "Afbeeldingen in de timelapse") }
    static var useAsReference: String { t("Use as reference image", "Als referentieafbeelding gebruiken") }
    static var exclude: String { t("Leave out of timelapse", "Weglaten uit timelapse") }
    static var showInFolder: String { t("Show in Finder", "Toon in Finder") }
    static var sectionImages: String { t("Images and order", "Afbeeldingen en volgorde") }
    static var order: String { t("Order", "Volgorde") }
    static var orders: [String] { t(["Oldest first (back in time to today)", "Newest first (today to back in time)"], ["Oudste eerst (van vroeger naar nu)", "Nieuwste eerst (van nu naar vroeger)"]) }
    static var dateSource: String { t("Date to use", "Te gebruiken datum") }
    static var dateSources: [String] { t(["Automatic", "Date taken", "File created", "File modified"], ["Automatisch", "Opnamedatum", "Bestand gemaakt", "Bestand gewijzigd"]) }
    static var dateSourceHelp: String { t("Automatic uses the date taken, then a date in the file name, then the oldest file date.", "Automatisch gebruikt de opnamedatum, anders een datum in de bestandsnaam, anders de oudste bestandsdatum.") }
    static var thinning: String { t("Use", "Gebruik") }
    static var thinnings: [String] { t(["All images", "At most one per hour", "At most one per day", "At most one per week", "At most one per month"], ["Alle afbeeldingen", "Maximaal één per uur", "Maximaal één per dag", "Maximaal één per week", "Maximaal één per maand"]) }
    static var fromDate: String { t("From", "Vanaf") }
    static var toDate: String { t("Up to and including", "Tot en met") }
    static var pickDate: String { t("Any date", "Elke datum") }
    static var allDates: String { t("Clear date range", "Periode wissen") }
    static var includeSubfolders: String { t("Include subfolders", "Inclusief submappen") }
    static var sectionSimilar: String { t("Similar images only", "Alleen gelijkende afbeeldingen") }
    static var similarHelp: String { t("Add one or more reference images to keep only photos that look like at least one of them. Works best for the same scene or subject from a similar angle.", "Voeg een of meer referentieafbeeldingen toe om alleen foto's te houden die op minstens één daarvan lijken. Werkt het best bij dezelfde plek of hetzelfde onderwerp vanuit een vergelijkbare hoek.") }
    static var addReference: String { t("Add reference images", "Referentieafbeeldingen toevoegen") }
    static var removeReference: String { t("Remove reference image", "Referentieafbeelding verwijderen") }
    static var removeAllReferences: String { t("Remove all", "Alles verwijderen") }
    static var threshold: String { t("Similarity threshold: {0}%", "Gelijkenisdrempel: {0}%") }
    static var thresholdHelp: String { t("Higher is stricter. Each thumbnail shows its own score.", "Hoger is strenger. Bij elke miniatuur staat de eigen score.") }
    static var matchMode: String { t("Compare by", "Vergelijken op") }
    static var matchModes: [String] { t(["Composition and color", "Composition only", "Color only"], ["Compositie en kleur", "Alleen compositie", "Alleen kleur"]) }
    static var sectionPlayback: String { t("Timelapse", "Timelapse") }
    static var secondsPerImage: String { t("Duration per image (seconds)", "Duur per afbeelding (seconden)") }
    static var transition: String { t("Transition", "Overgang") }
    static var transitions: [String] { t(["None", "Crossfade"], ["Geen", "Vloeiend"]) }
    static var transitionSeconds: String { t("Transition duration (seconds)", "Duur van overgang (seconden)") }
    static var endHold: String { t("Extra time on last image (seconds)", "Extra tijd op laatste afbeelding (seconden)") }
    static var fit: String { t("Image fit", "Beeldvulling") }
    static var fits: [String] { t(["Show the whole image", "Fill the frame (crops edges)", "Whole image on blurred background"], ["Hele afbeelding tonen", "Beeld vullen (snijdt randen af)", "Hele afbeelding op vage achtergrond"]) }
    static var background: String { t("Background color", "Achtergrondkleur") }
    static var backgrounds: [String] { t(["Black", "White", "Gray"], ["Zwart", "Wit", "Grijs"]) }
    static var loop: String { t("Repeat playback", "Afspelen herhalen") }
    static var sectionDate: String { t("Date on image", "Datum op afbeelding") }
    static var showDate: String { t("Show the date on each image", "Datum op elke afbeelding tonen") }
    static var dateFormat: String { t("Date format", "Datumnotatie") }
    static var customFormat: String { t("Custom…", "Aangepast…") }
    static var customFormatHelp: String { t("d = day, M = month, y = year, H = hour, m = minute. Example: dd MMM yyyy HH:mm", "d = dag, M = maand, y = jaar, H = uur, m = minuut. Voorbeeld: dd MMM yyyy HH:mm") }
    static var customFormatInvalid: String { t("This format is not valid; the first format is used instead.", "Deze notatie is ongeldig; de eerste notatie wordt gebruikt.") }
    static var sectionVideo: String { t("Video format", "Videoformaat") }
    static var aspectRatio: String { t("Aspect ratio", "Beeldverhouding") }
    static var aspectRatios: [String] { t(["16:9 landscape", "9:16 portrait", "4:3 landscape", "3:4 portrait", "1:1 square", "21:9 ultrawide"], ["16:9 liggend", "9:16 staand", "4:3 liggend", "3:4 staand", "1:1 vierkant", "21:9 ultrabreed"]) }
    static var resolution: String { t("Resolution", "Resolutie") }
    static var frameRate: String { t("Frame rate", "Beeldsnelheid") }
    static var framesPerSecond: String { t("{0} frames per second", "{0} beelden per seconde") }
    static var quality: String { t("Quality", "Kwaliteit") }
    static var qualities: [String] { t(["Small file", "Normal", "High"], ["Klein bestand", "Normaal", "Hoog"]) }
    static var codecs: [String] { t(["H.264 (plays everywhere)", "H.265 / HEVC (smaller file)"], ["H.264 (speelt overal af)", "H.265 / HEVC (kleiner bestand)"]) }
    static var estimatedSize: String { t("At most about {0} MB", "Hooguit ongeveer {0} MB") }
    static var statusCount: String { t("{0} of {1} images · {2}", "{0} van {1} afbeeldingen · {2}") }
    static var scanning: String { t("Reading images… {0} of {1}", "Afbeeldingen lezen… {0} van {1}") }
    static var comparing: String { t("Comparing images… {0} of {1}", "Afbeeldingen vergelijken… {0} van {1}") }
    static var unreadable: String { t("Files that could not be read and were skipped: {0}", "Bestanden die niet konden worden gelezen en zijn overgeslagen: {0}") }
    static var referenceFailed: String { t("The reference image could not be read.", "De referentieafbeelding kan niet worden gelezen.") }
    static var defaultFileName: String { t("Timelapse", "Timelapse") }
    static var exporting: String { t("Exporting video", "Video exporteren") }
    static var timeLeft: String { t("About {0} left", "Nog ongeveer {0}") }
    static var cancel: String { t("Cancel", "Annuleren") }
    static var exportDone: String { t("The video has been saved.", "De video is opgeslagen.") }
    static var exportSkipped: String { t("Images that could not be read and were skipped: {0}", "Afbeeldingen die niet konden worden gelezen en zijn overgeslagen: {0}") }
    static var exportCancelled: String { t("The export was cancelled.", "Het exporteren is geannuleerd.") }
    static var exportFailed: String { t("The video could not be exported.", "De video kan niet worden geëxporteerd.") }
    static var encoderMissing: String { t("This Mac cannot encode this combination. Choose H.264 or a lower resolution or frame rate.", "Deze Mac kan deze combinatie niet coderen. Kies H.264 of een lagere resolutie of beeldsnelheid.") }
    static var navNew: String { t("New timelapse", "Nieuwe timelapse") }
    static var navProjects: String { t("Projects", "Projecten") }
    static var navSettings: String { t("Settings", "Instellingen") }
    static var newTitle: String { t("New timelapse", "Nieuwe timelapse") }
    static var newText: String { t("Turn your photos into a timelapse, in the order they were taken.", "Maak van je foto's een timelapse, in de volgorde waarin ze zijn gemaakt.") }
    static var newSteps: String { t("1   Add photos     →     2   Choose what matches     →     3   Export", "1   Foto's toevoegen     →     2   Kiezen wat past     →     3   Exporteren") }
    static var dropTitle: String { t("Drop a folder or photos here", "Sleep een map of foto's hierheen") }
    static var dropText: String { t("Every new timelapse is saved as a project, so you can add new photos later.", "Elke nieuwe timelapse wordt als project bewaard, zodat je later nieuwe foto's kunt toevoegen.") }
    static var selectFolder: String { t("Select folder", "Map kiezen") }
    static var selectPhotos: String { t("Select photos", "Foto's kiezen") }
    static var privacy: String { t("Everything stays on your Mac. Your photos are never changed.", "Alles blijft op je Mac. Je foto's worden nooit gewijzigd.") }
    static var recentProjects: String { t("Recent projects", "Recente projecten") }
    static var noProjects: String { t("No projects yet. A new timelapse is saved here automatically.", "Nog geen projecten. Een nieuwe timelapse wordt hier automatisch bewaard.") }
    static var projectCount: String { t("{0} of {1} photos", "{0} van {1} foto's") }
    static var lastOpened: String { t("Last used {0}", "Laatst gebruikt {0}") }
    static var open: String { t("Open", "Openen") }
    static var rename: String { t("Rename", "Naam wijzigen") }
    static var duplicate: String { t("Duplicate", "Dupliceren") }
    static var projectName: String { t("Project name", "Projectnaam") }
    static var save: String { t("Save", "Opslaan") }
    static var delete: String { t("Delete", "Verwijderen") }
    static var deleteTitle: String { t("Delete \"{0}\"?", "\"{0}\" verwijderen?") }
    static var deleteText: String { t("This permanently deletes the project and its selection and settings. Your photos and exported videos stay where they are.", "Hiermee worden het project en de bijbehorende selectie en instellingen definitief verwijderd. Je foto's en geëxporteerde video's blijven staan.") }
    static var projectDamaged: String { t("This project could not be opened.", "Dit project kan niet worden geopend.") }
    static var projectsDamaged: String { t("Projects that could not be read: {0}", "Projecten die niet konden worden gelezen: {0}") }
    static var saveFailed: String { t("The project could not be saved.", "Het project kan niet worden opgeslagen.") }
    static var saving: String { t("Saving…", "Opslaan…") }
    static var saved: String { t("Saved", "Opgeslagen") }
    static var savedHelp: String { t("This project and every change to it are saved automatically.", "Dit project en alle wijzigingen worden automatisch opgeslagen.") }
    static var notSaved: String { t("Not saved", "Niet opgeslagen") }
    static var notSavedHelp: String { t("The latest changes could not be saved. The app keeps trying.", "De laatste wijzigingen konden niet worden opgeslagen. De app blijft het proberen.") }
    static var moreActions: String { t("More actions", "Meer acties") }
    static var checkForNew: String { t("Check for new photos", "Nieuwe foto's zoeken") }
    static var add: String { t("Add", "Toevoegen") }
    static var addFolder: String { t("Add folder", "Map toevoegen") }
    static var addPhotos: String { t("Add photos", "Foto's toevoegen") }
    static var noPhotos: String { t("No photos were found. If they are in subfolders, turn on subfolders in the settings.", "Er zijn geen foto's gevonden. Staan ze in submappen? Zet submappen dan aan bij de instellingen.") }
    static var noNewPhotos: String { t("There are no new photos.", "Er zijn geen nieuwe foto's.") }
    static var addedPhotos: String { t("New photos: {0}. Added to the timelapse: {1}.", "Nieuwe foto's: {0}. Toegevoegd aan de timelapse: {1}.") }

    // Several timelines in a project
    static var timelineNumber: String { t("Timeline {0}", "Tijdlijn {0}") }
    static var timelineCount: String { t("{0} timelines", "{0} tijdlijnen") }
    static var timeline: String { t("Timeline", "Tijdlijn") }
    static var newTimelinePhotos: String { t("New timeline from photos", "Nieuwe tijdlijn met foto's") }
    static var newTimelineFolder: String { t("New timeline from folder", "Nieuwe tijdlijn met map") }
    static var renameTimeline: String { t("Rename timeline", "Naam van tijdlijn wijzigen") }
    static var merge: String { t("Merge", "Samenvoegen") }
    static var mergeTimelines: String { t("Merge timelines", "Tijdlijnen samenvoegen") }
    static var mergeWith: String { t("Merge with…", "Samenvoegen met…") }
    static var mergeHelp: String { t("Select two or more timelines to replace with one. Expand a timeline to review its settings. You can undo the merge.", "Kies minstens twee tijdlijnen om samen te voegen. Klap een tijdlijn open om de instellingen te bekijken. Je kunt het samenvoegen ongedaan maken.") }
    static var mergeSettings: String { t("Copy all settings from", "Alle instellingen overnemen van") }
    static var mergeName: String { t("Merged timeline name", "Naam van de samengevoegde tijdlijn") }
    static var mergeAlignment: String { t("Auto-align", "Automatisch uitlijnen") }
    static var mergePlayback: String { t("Playback and transitions", "Afspelen en overgangen") }
    static var projectSettings: String { t("Project settings", "Projectinstellingen") }
    static var timelines: String { t("Timelines", "Tijdlijnen") }
    static var watchOptions: [String] { t(["Use app setting", "On", "Off"], ["Appinstelling gebruiken", "Aan", "Uit"]) }
    static var deleteTimeline: String { t("Delete timeline", "Tijdlijn verwijderen") }
    static var modeTitle: String { t("How do you want to choose the photos?", "Hoe wil je de foto's kiezen?") }
    static var continueText: String { t("Continue", "Doorgaan") }
    static var modeManual: String { t("Manual", "Handmatig") }
    static var modeManualText: String { t("Puts all photos in one timeline. You choose what to keep.", "Zet alle foto's in één tijdlijn. Je kiest zelf wat erin blijft.") }
    static var modeAutomatic: String { t("Automatic", "Automatisch") }
    static var modeAutomaticText: String { t("Finds photos that look alike and makes a timeline for each set.", "Zoekt foto's die op elkaar lijken en maakt voor elke groep een tijdlijn.") }
    static var minimumSimilar: String { t("Similar photos needed for a timeline", "Aantal gelijkende foto's voor een tijdlijn") }
    static var minimumSimilarHelp: String { t("Smaller sets are left out.", "Kleinere groepen worden weggelaten.") }
    static var findingSimilar: String { t("Looking for similar photos… {0} of {1}", "Gelijkende foto's zoeken… {0} van {1}") }
    static var timelinesFound: String { t("New timelines: {0}. Photos that are in no timeline: {1}.", "Nieuwe tijdlijnen: {0}. Foto's die in geen tijdlijn zitten: {1}.") }
    static var noneSimilar: String { t("There is no set of at least {0} photos that look alike, so all photos are in one timeline.", "Er is geen groep van minstens {0} foto's die op elkaar lijken. Daarom staan alle foto's in één tijdlijn.") }
    static var noneSimilarAdded: String { t("There is no set of at least {0} photos that look alike, so no timeline was added.", "Er is geen groep van minstens {0} foto's die op elkaar lijken. Daarom is er geen tijdlijn toegevoegd.") }

    static var folderUnavailable: String { t("These folders could not be read: {0}", "Deze mappen konden niet worden gelezen: {0}") }
    static var missingPhotos: String { t("Photos that cannot be found right now: {0}", "Foto's die nu niet te vinden zijn: {0}") }
    static var allMissingTitle: String { t("The photos cannot be found", "De foto's zijn niet te vinden") }
    static var allMissingText: String { t("They may have been moved, or a drive is not connected.", "Misschien zijn ze verplaatst of is een schijf niet aangesloten.") }
    static var new: String { t("New", "Nieuw") }
    static var emptyProjectTitle: String { t("This project has no photos yet", "Dit project heeft nog geen foto's") }
    static var emptyProjectText: String { t("Add a folder or drop photos here.", "Voeg een map toe of sleep foto's hierheen.") }
    static var inTimelapse: String { t("In timelapse ({0})", "In timelapse ({0})") }
    static var leftOut: String { t("Left out ({0})", "Weggelaten ({0})") }
    static var include: String { t("Put in timelapse", "In timelapse zetten") }
    static var undoManual: String { t("Undo choices made by hand ({0})", "Handmatige keuzes ongedaan maken ({0})") }
    static var locked: String { t("{0} photos are locked in: their selection does not change. The options below only apply to new photos.", "{0} foto's liggen vast: hun selectie verandert niet. De opties hieronder gelden alleen voor nieuwe foto's.") }
    static var reanalyze: String { t("Re-analyze all photos", "Alle foto's opnieuw analyseren") }
    static var reanalyzeText: String { t("All photos are compared with the reference images again, so the selection can change. Choices made by hand stay.", "Alle foto's worden opnieuw met de referentieafbeeldingen vergeleken, dus de selectie kan veranderen. Handmatige keuzes blijven behouden.") }
    static var useLocation: String { t("Use the location in photos", "Locatie in foto's gebruiken") }
    static var useLocationHelp: String { t("Photos taken close to a reference image score higher, so a changing scene is still recognized.", "Foto's die dicht bij een referentieafbeelding zijn gemaakt scoren hoger, zodat een veranderend beeld toch wordt herkend.") }
    static var saveDefaults: String { t("Use these settings for new projects", "Deze instellingen voor nieuwe projecten gebruiken") }
    static var defaultsSaved: String { t("New projects will start with these settings.", "Nieuwe projecten beginnen voortaan met deze instellingen.") }
    static var designText: String { t("Design the text…", "Tekst ontwerpen…") }
    static var designerTitle: String { t("Date text", "Datumtekst") }
    static var designerHelp: String { t("Drag the text to place it. Drag a corner to resize it, or the round handle to rotate it.", "Sleep de tekst naar de gewenste plek. Sleep een hoek om de grootte te wijzigen of het rondje om te draaien.") }
    static var designerCanvas: String { t("Design area. Use the arrow keys to move the text and plus or minus to resize it.", "Ontwerpvlak. Verplaats de tekst met de pijltoetsen en wijzig de grootte met plus of min.") }
    static var done: String { t("Done", "Gereed") }
    static var reset: String { t("Reset", "Herstellen") }
    static var style: String { t("Style", "Stijl") }
    static var styleClassic: String { t("Classic", "Klassiek") }
    static var styleClean: String { t("Clean", "Strak") }
    static var styleCamera: String { t("Camera", "Camera") }
    static var styleBold: String { t("Bold", "Krachtig") }
    static var text: String { t("Text", "Tekst") }
    static var textHelp: String { t("{date} becomes the date and {day} the number of days since the first photo.", "{date} wordt de datum en {day} het aantal dagen sinds de eerste foto.") }
    static var insertDate: String { t("+ Date", "+ Datum") }
    static var insertDay: String { t("+ Day number", "+ Dagnummer") }
    static var uppercase: String { t("Capitals", "Hoofdletters") }
    static var placement: String { t("Placement", "Plaats") }
    static var topLeft: String { t("Top left", "Linksboven") }
    static var topCenter: String { t("Top center", "Middenboven") }
    static var topRight: String { t("Top right", "Rechtsboven") }
    static var middleLeft: String { t("Middle left", "Linksmidden") }
    static var center: String { t("Center", "Midden") }
    static var middleRight: String { t("Middle right", "Rechtsmidden") }
    static var bottomLeft: String { t("Bottom left", "Linksonder") }
    static var bottomCenter: String { t("Bottom center", "Middenonder") }
    static var bottomRight: String { t("Bottom right", "Rechtsonder") }
    static var rotation: String { t("Rotation: {0}°", "Draaiing: {0}°") }
    static var font: String { t("Font", "Lettertype") }
    static var size: String { t("Size: {0}%", "Grootte: {0}%") }
    static var bold: String { t("Bold", "Vet") }
    static var italic: String { t("Italic", "Cursief") }
    static var letterSpacing: String { t("Letter spacing: {0}%", "Letterafstand: {0}%") }
    static var textColor: String { t("Text color", "Tekstkleur") }
    static var box: String { t("Background", "Achtergrond") }
    static var boxColor: String { t("Background color", "Achtergrondkleur") }
    static var boxPadding: String { t("Space around text: {0}%", "Ruimte rond tekst: {0}%") }
    static var boxRadius: String { t("Rounded corners: {0}%", "Afgeronde hoeken: {0}%") }
    static var outline: String { t("Outline", "Omlijning") }
    static var outlineColor: String { t("Outline color", "Kleur van omlijning") }
    static var outlineWidth: String { t("Outline width: {0}%", "Dikte van omlijning: {0}%") }
    static var shadow: String { t("Shadow", "Schaduw") }
    static var shadowStrength: String { t("Shadow strength: {0}%", "Sterkte van schaduw: {0}%") }
    static var general: String { t("General", "Algemeen") }
    static var languageText: String { t("The language of the app and of dates on photos.", "De taal van de app en van datums op foto's.") }
    static var systemLanguage: String { t("macOS language", "Taal van macOS") }
    static var theme: String { t("Theme", "Thema") }
    static var themeText: String { t("Light, dark or the same as macOS.", "Licht, donker of hetzelfde als macOS.") }
    static var themes: [String] { t(["Automatic", "Light", "Dark"], ["Automatisch", "Licht", "Donker"]) }
    static var photosAndProjects: String { t("Photos and projects", "Foto's en projecten") }
    static var subfoldersText: String { t("Also look for photos in nested folders when you add a folder.", "Zoek ook in onderliggende mappen als je een map toevoegt.") }
    static var checkOnOpen: String { t("Check for new photos when opening a project", "Nieuwe foto's zoeken bij openen van project") }
    static var checkOnOpenText: String { t("Only new photos are analyzed. Earlier photos stay locked in.", "Alleen nieuwe foto's worden geanalyseerd. Eerdere foto's blijven vastliggen.") }
    static var newProjectSettings: String { t("Settings for new projects", "Instellingen voor nieuwe projecten") }
    static var newProjectSettingsText: String { t("Set these from an open project, at the bottom of its options.", "Stel deze in vanuit een geopend project, onderaan de opties.") }
    static var exportFolder: String { t("Export folder", "Exportmap") }
    static var exportFolderDefault: String { t("Movies folder", "Map Films") }
    static var change: String { t("Change…", "Wijzigen…") }
    static var storage: String { t("Storage", "Opslag") }
    static var storageLocation: String { t("Saved projects", "Bewaarde projecten") }
    static var openLocation: String { t("Show in Finder", "Toon in Finder") }
    static var about: String { t("About", "Over") }
    static var version: String { t("Version {0}", "Versie {0}") }
    static var playVideo: String { t("Play video", "Video afspelen") }
    static var moreOptions: String { t("More options", "Meer opties") }
    static var align: String { t("Keep the scene in place (auto-align)", "Beeld op zijn plek houden (automatisch uitlijnen)") }
    static var alignHelp: String { t("Shifts, rotates and scales each photo so that buildings and other fixed things stay in the same place.", "Verschuift, draait en schaalt elke foto, zodat gebouwen en andere vaste dingen op dezelfde plek blijven.") }
    static var aligning: String { t("Aligning photos…", "Foto's uitlijnen…") }
    static var alignResult: String { t("Aligned: {0} of {1} photos. The others were taken from a place that is too different.", "Uitgelijnd: {0} van {1} foto's. De andere zijn vanaf een te andere plek gemaakt.") }
    static var alignAll: String { t("All {0} photos are aligned.", "Alle {0} foto's zijn uitgelijnd.") }
    static var alignFailed: String { t("The photos could not be aligned.", "De foto's konden niet worden uitgelijnd.") }
    static var alignZoom: String { t("Zoom in to hide empty edges: {0}%", "Inzoomen om lege randen te verbergen: {0}%") }
    static var alignEdges: String { t("Empty edges", "Lege randen") }
    static var alignEdgeChoices: [String] { t(["Blurred photo", "Background color"], ["Vervaagde foto", "Achtergrondkleur"]) }
    static var dateTiming: String { t("Timing based on real dates", "Tempo op basis van echte datums") }
    static var dateTimingHelp: String { t("A longer break between two photos also lasts longer in the video. The total duration stays about the same.", "Een langere pauze tussen twee foto's duurt ook langer in de video. De totale duur blijft ongeveer gelijk.") }
    static var longestGap: String { t("Longest time for one photo (× normal)", "Langste tijd voor één foto (× normaal)") }
    static var sectionProgress: String { t("Progress bar", "Voortgangsbalk") }
    static var showProgress: String { t("Show a progress bar in the video", "Voortgangsbalk in de video tonen") }
    static var progressLook: String { t("Style", "Stijl") }
    static var progressLooks: [String] { t(["Bar", "Bar with dot", "Timeline with a mark per photo"], ["Balk", "Balk met punt", "Tijdlijn met een streepje per foto"]) }
    static var progressPlace: String { t("Place", "Plaats") }
    static var progressPlaces: [String] { t(["Bottom", "Top"], ["Onderaan", "Bovenaan"]) }
    static var progressFollows: String { t("Follows", "Volgt") }
    static var progressFollowChoices: [String] { t(["Time in the video", "Dates of the photos"], ["Tijd in de video", "Datums van de foto's"]) }
    static var progressDates: String { t("Show first and last date", "Eerste en laatste datum tonen") }
    static var progressThickness: String { t("Thickness: {0}%", "Dikte: {0}%") }
    static var progressWidth: String { t("Width: {0}%", "Breedte: {0}%") }
    static var progressMargin: String { t("Distance from edge: {0}%", "Afstand tot rand: {0}%") }
    static var progressColor: String { t("Color", "Kleur") }
    static var progressTrackColor: String { t("Background color", "Achtergrondkleur") }
    static var backup: String { t("Back up project…", "Back-up van project maken…") }
    static var backupRestore: String { t("Restore backup", "Back-up terugzetten") }
    static var backingUp: String { t("Making a backup", "Back-up maken") }
    static var backupChoice: String { t("Which photos should be in the backup?", "Welke foto's moeten in de back-up?") }
    static var backupAll: String { t("All photos", "Alle foto's") }
    static var backupSelected: String { t("Only photos in the timelapse", "Alleen foto's in de timelapse") }
    static var backupSize: String { t("{0} photos · about {1}", "{0} foto's · ongeveer {1}") }
    static var backupChoiceHelp: String { t("Reference images are always included. With only the photos in the timelapse, photos that were left out cannot be put back after restoring.", "Referentieafbeeldingen gaan altijd mee. Met alleen de foto's in de timelapse kun je weggelaten foto's na het terugzetten niet meer toevoegen.") }
    static var backupContinue: String { t("Choose where to save", "Opslaglocatie kiezen") }
    static var restoring: String { t("Restoring the backup", "Back-up terugzetten") }
    static var itemCount: String { t("{0} of {1} photos", "{0} van {1} foto's") }
    static var backupDone: String { t("The backup is ready, including {0} photos.", "De back-up is klaar, met {0} foto's.") }
    static var backupMissing: String { t("Photos that could not be found and are not in the backup: {0}.", "Foto's die niet zijn gevonden en niet in de back-up zitten: {0}.") }
    static var backupFailed: String { t("The backup could not be made.", "De back-up kon niet worden gemaakt.") }
    static var restoreTitle: String { t("Where should the photos go?", "Waar moeten de foto's komen?") }
    static var restoreText: String { t("Choose a folder. The photos are placed in a new folder inside it.", "Kies een map. De foto's komen daar in een nieuwe map.") }
    static var restoreFailed: String { t("The backup could not be restored.", "De back-up kon niet worden teruggezet.") }
    static var restoreInvalid: String { t("This file is not a backup of Timelapse Maker, or it is damaged.", "Dit bestand is geen back-up van Timelapse Maker of is beschadigd.") }
    static var relink: String { t("Find moved photos…", "Verplaatste foto's zoeken…") }
    static var relinkDone: String { t("Photos found: {0}.", "Foto's gevonden: {0}.") }
    static var relinkNone: String { t("None of the missing photos are in this folder. Choose the folder the photos are in now.", "Geen van de ontbrekende foto's staat in deze map. Kies de map waar de foto's nu in staan.") }
    static var relinkNothing: String { t("No photos are missing.", "Er ontbreken geen foto's.") }
    static var watch: String { t("Add new photos automatically", "Nieuwe foto's automatisch toevoegen") }
    static var watchText: String { t("Watches the folders of the open project and adds new photos as soon as they appear.", "Houdt de mappen van het geopende project in de gaten en voegt nieuwe foto's toe zodra ze verschijnen.") }
    static var askExport: String { t("Always ask where to export", "Altijd vragen waar de export moet komen") }
    static var askExportText: String { t("When off, exports go straight to the export folder. Existing files are never replaced.", "Als dit uit staat, gaan exports direct naar de exportmap. Bestaande bestanden worden nooit vervangen.") }
    static var updates: String { t("Updates", "Updates") }
    static var viewReleaseNotes: String { t("View release notes", "Versieopmerkingen bekijken") }
    static var checkForUpdates: String { t("Check for updates", "Zoeken naar updates") }
    static var autoUpdates: String { t("Automatic updates", "Automatische updates") }
    static var autoUpdatesText: String { t("Check for and download updates at startup. Restart when ready to install.", "Zoek en download updates bij het opstarten. Start opnieuw wanneer je de update wilt installeren.") }
    static var prereleases: String { t("Include prereleases", "Voorlopige versies meenemen") }
    static var prereleasesText: String { t("Get early versions from GitHub. They can be less stable.", "Ontvang vroege versies van GitHub. Deze kunnen minder stabiel zijn.") }
    static var earlierVersions: String { t("Earlier versions", "Eerdere versies") }
    static var earlierVersionsText: String { t("Go back to a version published on GitHub.", "Ga terug naar een versie die op GitHub is gepubliceerd.") }
    static var chooseVersion: String { t("Choose version…", "Versie kiezen…") }
    static var releaseNotes: String { t("Release notes", "Versieopmerkingen") }
    static var noReleaseNotes: String { t("No release notes were provided.", "Er zijn geen versieopmerkingen opgegeven.") }
    static var installHint: String { t("This is a development build. Install the app from GitHub to enable updates.", "Dit is een ontwikkelversie. Installeer de app van GitHub om updates in te schakelen.") }
    static var checkingUpdates: String { t("Checking for updates…", "Zoeken naar updates…") }
    static var upToDate: String { t("You’re up to date.", "Je hebt de nieuwste versie.") }
    static var updateAvailable: String { t("Version {0} is available.", "Versie {0} is beschikbaar.") }
    static var updateTo: String { t("Update to {0}", "Bijwerken naar {0}") }
    static var downloadUpdate: String { t("Download update", "Update downloaden") }
    static var downloadingUpdate: String { t("Downloading update · {0}", "Update downloaden · {0}") }
    static var updateDownloaded: String { t("Update downloaded.", "Update gedownload.") }
    static var updateFailed: String { t("Couldn’t check for or install updates.", "Zoeken naar updates of installeren is mislukt.") }
    static var updateReady: String { t("Update ready", "Update gereed") }
    static var updateReadyTitle: String { t("Update ready · {0}", "Update gereed · {0}") }
    static var restartNow: String { t("Restart now", "Nu opnieuw starten") }
    static var noReleases: String { t("No macOS updates have been published on GitHub yet.", "Er zijn nog geen macOS-updates op GitHub gepubliceerd.") }
    static var checkFailed: String { t("Couldn’t check GitHub Releases. Check your connection or try again later.", "Kan GitHub Releases niet controleren. Controleer je verbinding of probeer het later opnieuw.") }
    static var finishFirst: String { t("Wait until the app is done with your photos or video.", "Wacht tot de app klaar is met je foto's of video.") }
    static var versionFailed: String { t("Couldn’t get this version from GitHub. Check your internet connection and try again.", "Kan deze versie niet ophalen van GitHub. Controleer je internetverbinding en probeer het opnieuw.") }
    static var versionsFailed: String { t("Couldn’t get the versions from GitHub. Check your internet connection and try again.", "De versies konden niet van GitHub worden opgehaald. Controleer je internetverbinding en probeer het opnieuw.") }
    static var noVersions: String { t("No earlier versions were found on GitHub.", "Geen eerdere versies gevonden op GitHub.") }
    static var restoreHint: String { t("Timelapse Maker downloads this version and restarts. Automatic updates are turned off so it stays installed. Settings and features added later may be unavailable.", "Timelapse Maker downloadt deze versie en start opnieuw. Automatische updates worden uitgezet, zodat deze versie geïnstalleerd blijft. Latere instellingen en functies zijn mogelijk niet beschikbaar.") }
    static var restoreVersion: String { t("Restore", "Terugzetten") }
    static var viewOnGitHub: String { t("View on GitHub", "Bekijken op GitHub") }
    static var prereleaseLabel: String { t("Prerelease", "Voorlopige versie") }
    static var notRestorable: String { t("This version can’t be restored from the app. Download its installer from GitHub.", "Deze versie kan niet vanuit de app worden teruggezet. Download het installatieprogramma van GitHub.") }
    static var back: String { t("Back", "Terug") }
    static var startFailed: String { t("Version {0} did not start correctly. Download and restore an earlier version?", "Versie {0} is niet goed gestart. Een eerdere versie downloaden en terugzetten?") }
    static var rollbackNone: String { t("No compatible earlier stable release was found.", "Geen geschikte eerdere stabiele versie gevonden.") }
    static var rollbackFailed: String { t("Could not restore an earlier version.", "Kan geen eerdere versie terugzetten.") }
    static var close: String { t("Close", "Sluiten") }
}
