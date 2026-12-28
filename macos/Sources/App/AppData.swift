import Foundation

/// Where the app keeps its files.
enum AppData {
    static let name = "Timelapse Maker"
    /// Set TIMELAPSEMAKER_DATA to use another folder, for example while testing.
    static let folder: URL = {
        if let other = ProcessInfo.processInfo.environment["TIMELAPSEMAKER_DATA"], !other.isEmpty { return URL(filePath: other, directoryHint: .isDirectory) }
        return URL.applicationSupportDirectory.appending(path: "com.paul-rodenburg.timelapse-maker", directoryHint: .isDirectory)
    }()
    static let projects = ProjectStore(root: folder.appending(path: "Projects", directoryHint: .isDirectory))
    private static let settingsFile = folder.appending(path: "settings.json")

    static func loadSettings() -> AppSettings { (try? Data(contentsOf: settingsFile)).map(AppSettings.from) ?? AppSettings() }

    static func save(_ settings: AppSettings) {
        // Not worth interrupting the user when this fails.
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try? Json.data(settings).write(to: settingsFile, options: .atomic)
    }
}
