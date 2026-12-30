import Foundation

extension L {
    /// Set when the app starts and when the language setting changes. Read from every thread, but only as a whole value.
    nonisolated(unsafe) static var dutch = false
    static var locale: Locale { dutch ? Locale(identifier: "nl_NL") : Locale(identifier: "en_US") }

    static func use(_ language: AppLanguage) {
        dutch = language == .dutch || (language == .system && Locale.preferredLanguages.first?.hasPrefix("nl") == true)
    }

    static func t<T>(_ english: T, _ dutchText: T) -> T { dutch ? dutchText : english }

    /// Fills in {0}, {1}… Whole numbers get no thousands separator; pass text for anything else.
    static func format(_ template: String, _ args: Any...) -> String {
        var result = "", rest = template[...]
        while let open = rest.firstIndex(of: "{"), let close = rest[open...].firstIndex(of: "}") {
            result += rest[..<open]
            if let n = Int(rest[rest.index(after: open)..<close]), args.indices.contains(n) { result += "\(args[n])" }
            else { result += rest[open...close] }
            rest = rest[rest.index(after: close)...]
        }
        return result + rest
    }

    static func number(_ n: Int) -> String { n.formatted(.number.locale(locale)) }
    static func number(_ v: Double) -> String { v.formatted(.number.precision(.fractionLength(0...1)).locale(locale)) }
    static func percent(_ v: Double) -> String { v.formatted(.percent.precision(.fractionLength(0)).locale(locale)) }
    static func dateTime(_ d: Date) -> String { d.formatted(.dateTime.day().month(.defaultDigits).year().hour().minute().locale(locale)) }
    static func day(_ d: Date) -> String { d.formatted(.dateTime.day().month(.abbreviated).year().locale(locale)) }

    // Menus
    static func about(_ app: String) -> String { t("About \(app)", "Over \(app)") }
    static func hide(_ app: String) -> String { t("Hide \(app)", "Verberg \(app)") }
    static func quit(_ app: String) -> String { t("Quit \(app)", "Stop \(app)") }
    static var hideOthers: String { t("Hide Others", "Verberg andere") }
    static var showAll: String { t("Show All", "Toon alles") }
    static var services: String { t("Services", "Voorzieningen") }
    static var settingsMenu: String { t("Settings…", "Instellingen…") }
    static var updatesMenu: String { t("Check for Updates…", "Zoek naar updates…") }
    static var file: String { t("File", "Archief") }
    static var edit: String { t("Edit", "Wijzig") }
    static var view: String { t("View", "Weergave") }
    static var playback: String { t("Playback", "Afspelen") }
    static var window: String { t("Window", "Venster") }
    static var help: String { t("Help", "Help") }
    static var openPhotos: String { t("New from Photos…", "Nieuw met foto’s…") }
    static var openFolder: String { t("New from Folder…", "Nieuw met map…") }
    static var closeWindow: String { t("Close Window", "Sluit venster") }
    static var undo: String { t("Undo", "Herstel") }
    static var redo: String { t("Redo", "Opnieuw") }
    static var cut: String { t("Cut", "Knip") }
    static var copy: String { t("Copy", "Kopieer") }
    static var paste: String { t("Paste", "Plak") }
    static var selectAll: String { t("Select All", "Selecteer alles") }
    static var toggleSidebar: String { t("Show or Hide Sidebar", "Toon of verberg navigatiekolom") }
    static var toggleOptions: String { t("Show or hide the options", "Toon of verberg de opties") }
    static var enterFullScreen: String { t("Enter Full Screen", "Schermvullende weergave") }
    static var playFullScreen: String { t("Play in Full Screen", "Speel af op volledig scherm") }
    static var minimize: String { t("Minimize", "Minimaliseer") }
    static var zoom: String { t("Zoom", "Vergroot/verklein") }
    static var bringToFront: String { t("Bring All to Front", "Alles op voorgrond") }
    static var sourceCode: String { t("Source Code and Issues", "Broncode en problemen") }

    // Settings and updates
    static var search: String { t("Search", "Zoek") }
    static var noResults: String { t("No Results for “{0}”", "Geen resultaten voor ‘{0}’") }
    static var forward: String { t("Forward", "Vooruit") }
    static var softwareUpdate: String { t("Software update", "Software-update") }
    static var viewNotes: String { t("View…", "Bekijk…") }
    static var versionTitle: String { t("Version", "Versie") }
    static var available: String { t("Available", "Beschikbaar") }
    static var generalText: String { t("Choose a language and how the app looks.", "Kies een taal en hoe de app eruitziet.") }
    static var photosText: String { t("Choose how photos are found and what new projects start with.", "Kies hoe foto’s worden gevonden en waar nieuwe projecten mee beginnen.") }
    static var exportTab: String { t("Export", "Exporteren") }
    static var exportText: String { t("Choose where videos go.", "Kies waar video’s komen.") }
    static var storageText: String { t("Projects are saved automatically. They refer to your photos, without copying them.",
                                       "Projecten worden automatisch bewaard. Ze verwijzen naar je foto’s, zonder ze te kopiëren.") }
    static var updatesText: String { t("Get new versions, read release notes or go back to an earlier version.",
                                       "Ontvang nieuwe versies, lees versieopmerkingen of ga terug naar een eerdere versie.") }
    static var updatesIdle: String { t("Check GitHub for a newer version.", "Zoek op GitHub naar een nieuwere versie.") }
    static var preparingUpdate: String { t("Verifying and preparing the update…", "Update controleren en voorbereiden…") }
    static var installingUpdate: String { t("Installing the update…", "Update installeren…") }
    static var updateInstalled: String { t("The update was installed.", "De update is geïnstalleerd.") }
    static var installsOnQuit: String { t("Version {0} is installed when you quit.", "Versie {0} wordt geïnstalleerd als je de app stopt.") }
    static var latestVersion: String { t("The latest macOS version is {0}.", "De nieuwste macOS-versie is {0}.") }
    static var moveToApplications: String { t("Move Timelapse Maker to the Applications folder first.", "Verplaats Timelapse Maker eerst naar de map Apps.") }
    static var notVerified: String { t("Could not verify this version.", "Kan deze versie niet controleren.") }
    static var systemFont: String { t("System font", "Systeemlettertype") }
    static var openProject: String { t("Recent", "Recent") }
    static var savingFailedFile: String { t("The file could not be written.", "Het bestand kan niet worden geschreven.") }
}
