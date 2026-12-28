import AppKit
import Sparkle
import SwiftUI

struct VersionNote: Identifiable {
    let version: String, markdown: String
    var id: String { version }

    static var current: String { Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0.0" }

    /// The notes of this version and all earlier ones.
    static func history() -> [VersionNote] {
        let pattern = /(?m)^##[ \t]+([0-9]+\.[0-9]+(?:\.[0-9]+)?)[ \t]*\r?$/
        guard let url = Bundle.main.url(forResource: "versions", withExtension: "md"), let body = try? String(contentsOf: url, encoding: .utf8) else { return [] }
        let headings = body.matches(of: pattern)
        return headings.enumerated().compactMap { index, heading in
            let version = String(heading.1)
            guard version.compare(current, options: .numeric) != .orderedDescending else { return nil }
            let end = index + 1 < headings.count ? headings[index + 1].range.lowerBound : body.endIndex
            return VersionNote(version: version, markdown: body[heading.range.upperBound..<end].trimmingCharacters(in: .whitespacesAndNewlines))
        }
    }
}

/// Finds, downloads and installs updates with Sparkle, and shows them in the settings.
@MainActor
final class Updates: NSObject, ObservableObject, SPUUserDriver, SPUUpdaterDelegate {
    nonisolated static let project = URL(string: "https://github.com/paul-rodenburg/timelapse-maker")!
    nonisolated static let api = "https://api.github.com/repos/paul-rodenburg/timelapse-maker/releases"
    nonisolated static let releases = project.appendingPathComponent("releases")

    @Published private(set) var status = L.updatesIdle
    @Published private(set) var button = L.checkForUpdates
    @Published private(set) var working = false
    @Published private(set) var fraction: Double?
    @Published private(set) var automatic = false
    @Published private(set) var note: VersionNote?
    @Published private(set) var supportsInstallation = false
    /// There is something to download or install.
    @Published private(set) var found = false
    @Published private var stop: (() -> Void)?

    private let model: Model
    private var updater: SPUUpdater?
    private var action: (() -> Void)? { didSet { found = action != nil } }
    private var expected: UInt64 = 0, received: UInt64 = 0
    private var pendingInstall = false, startupCheck = false
    private var feed: String?

    init(_ model: Model) { self.model = model }

    var cancellable: Bool { stop != nil }
    func cancel() { stop?() }
    func languageChanged() { if !working && action == nil { ready(L.checkForUpdates, updater == nil ? L.installHint : L.updatesIdle) } }

    func start() {
        guard Bundle.main.object(forInfoDictionaryKey: "SUPublicEDKey") != nil else { status = L.installHint; return }
        status = L.updatesIdle
        button = L.checkForUpdates
        let engine = SPUUpdater(hostBundle: .main, applicationBundle: .main, userDriver: self, delegate: self)
        updater = engine
        do {
            try engine.start()
            supportsInstallation = true
            automatic = engine.automaticallyChecksForUpdates
            if automatic, !engine.sessionInProgress {
                startupCheck = true
                begin(L.checkingUpdates)
                Task {
                    let available = await findFeed()
                    guard available, automatic, !engine.sessionInProgress else {
                        startupCheck = false
                        return ready(L.checkForUpdates, available ? L.updatesIdle : L.noReleases)
                    }
                    engine.checkForUpdatesInBackground()
                }
            }
        } catch { status = error.localizedDescription }
    }

    func setAutomatic(_ enabled: Bool) {
        guard let updater else { return }
        updater.automaticallyChecksForUpdates = enabled
        updater.automaticallyDownloadsUpdates = enabled
        automatic = enabled
        if !enabled && startupCheck { stop?() }
    }

    func advance() {
        guard !working else { return }
        guard !model.isWorking else { status = L.finishFirst; return }
        guard let updater else { return checkDevelopmentBuild() }
        guard supportsInstallation else { return }
        if let action { action() } else if updater.canCheckForUpdates {
            begin(L.checkingUpdates)
            Task {
                guard await findFeed() else { return ready(L.checkForUpdates, L.noReleases) }
                updater.checkForUpdates()
            }
        }
    }

    private func checkDevelopmentBuild() {
        begin(L.checkingUpdates)
        Task {
            do {
                if let latest = try await MacRelease.list(prereleases: model.app.prereleases).first, let build = latest.build {
                    if MacRelease.older(MacRelease.current, build) { note = VersionNote(version: build, markdown: latest.body ?? "") }
                    ready(L.checkForUpdates, "\(L.format(L.latestVersion, build)) \(L.installHint)")
                } else { ready(L.checkForUpdates, L.noReleases) }
            } catch { ready(L.checkForUpdates, L.checkFailed) }
        }
    }

    /// Each macOS release carries its own feed. Windows-only releases have none, so look for the newest that does.
    /// The feed in Info.plist remains the fallback when the list cannot be read.
    private func findFeed() async -> Bool {
        guard let releases = try? await MacRelease.list(prereleases: model.app.prereleases) else { return true }
        feed = releases.first?.feed.absoluteString
        return feed != nil
    }

    func feedURLString(for updater: SPUUpdater) -> String? { feed }

    /// Goes back to the newest earlier version after this one failed to start a few times.
    func offerRollback() {
        let alert = NSAlert()
        alert.messageText = L.format(L.startFailed, VersionNote.current)
        alert.addButton(withTitle: L.restoreVersion)
        alert.addButton(withTitle: L.cancel)
        guard alert.runModal() == .alertFirstButtonReturn else { return LaunchRecovery.finish() }
        begin(L.checkingUpdates)
        Task {
            @MainActor func tell(_ title: String, _ text: String = "") {
                ready(L.checkForUpdates, title)
                let alert = NSAlert()
                (alert.messageText, alert.informativeText) = (title, text)
                alert.runModal()
            }
            do {
                guard let release = try await MacRelease.list(prereleases: false).first(where: { MacRelease.older($0.build!, MacRelease.current) }) else { return tell(L.rollbackNone) }
                try await release.install(over: Bundle.main.bundleURL)
                setAutomatic(false)
                try MacRelease.relaunch(Bundle.main.bundleURL)
            } catch { tell(L.rollbackFailed, error.localizedDescription) }
        }
    }

    private func begin(_ message: String) { (status, working, fraction, action) = (message, true, nil, nil) }

    private func ready(_ title: String, _ message: String, action: (() -> Void)? = nil) {
        (status, button, working, fraction, stop) = (message, title, false, nil, nil)
        self.action = action
    }

    private func save(_ item: SUAppcastItem) { note = VersionNote(version: item.displayVersionString, markdown: item.itemDescription ?? "") }

    // ---- Sparkle ----

    func show(_ request: SPUUpdatePermissionRequest, reply: @escaping (SUUpdatePermissionResponse) -> Void) {
        reply(SUUpdatePermissionResponse(automaticUpdateChecks: automatic, automaticUpdateDownloading: NSNumber(value: automatic), sendSystemProfile: false))
    }

    func showUserInitiatedUpdateCheck(cancellation: @escaping () -> Void) {
        startupCheck = false
        begin(L.checkingUpdates)
        stop = cancellation
    }

    func showUpdateFound(with item: SUAppcastItem, state: SPUUserUpdateState, reply: @escaping (SPUUserUpdateChoice) -> Void) {
        save(item)
        let version = item.displayVersionString
        if item.isInformationOnlyUpdate {
            ready(L.checkForUpdates, L.format(L.updateAvailable, version))
            return reply(.dismiss)
        }
        pendingInstall = state.stage == .installing
        if pendingInstall { ready(L.restartNow, L.format(L.updateReadyTitle, version)) { reply(.install) } }
        else if state.stage == .downloaded { ready(L.format(L.updateTo, version), L.updateDownloaded) { reply(.install) } }
        else { ready(L.downloadUpdate, L.format(L.updateAvailable, version)) { reply(.install) } }
    }

    func showUpdateReleaseNotes(with downloadData: SPUDownloadData) {}
    func showUpdateReleaseNotesFailedToDownloadWithError(_ error: Error) {}

    func showUpdateNotFoundWithError(_ error: Error, acknowledgement: @escaping () -> Void) {
        note = nil
        ready(L.checkForUpdates, L.upToDate)
        acknowledgement()
    }

    func showUpdaterError(_ error: Error, acknowledgement: @escaping () -> Void) {
        pendingInstall = false
        ready(L.checkForUpdates, "\(L.updateFailed) \(error.localizedDescription)")
        acknowledgement()
    }

    func showDownloadInitiated(cancellation: @escaping () -> Void) {
        (received, expected) = (0, 0)
        begin(L.format(L.downloadingUpdate, L.percent(0)))
        stop = cancellation
    }

    func showDownloadDidReceiveExpectedContentLength(_ length: UInt64) { expected = length }

    func showDownloadDidReceiveData(ofLength length: UInt64) {
        received += min(length, UInt64.max - received)
        guard expected > 0 else { return }
        let part = min(1, Double(received) / Double(expected))
        (fraction, status) = (part, L.format(L.downloadingUpdate, L.percent(part)))
    }

    func showDownloadDidStartExtractingUpdate() {
        stop = nil
        begin(L.preparingUpdate)
    }

    func showExtractionReceivedProgress(_ progress: Double) { fraction = progress }

    func showReady(toInstallAndRelaunch reply: @escaping (SPUUserUpdateChoice) -> Void) {
        pendingInstall = true
        ready(L.restartNow, L.format(L.updateReadyTitle, note?.version ?? "")) { reply(.install) }
    }

    func showInstallingUpdate(withApplicationTerminated terminated: Bool, retryTerminatingApplication: @escaping () -> Void) { begin(L.installingUpdate) }

    func showUpdateInstalledAndRelaunched(_ relaunched: Bool, acknowledgement: @escaping () -> Void) {
        pendingInstall = false
        ready(L.checkForUpdates, L.updateInstalled)
        acknowledgement()
    }

    func dismissUpdateInstallation() { if working { ready(L.checkForUpdates, L.updatesIdle) } }

    func updater(_ updater: SPUUpdater, didFindValidUpdate item: SUAppcastItem) { save(item) }

    func updater(_ updater: SPUUpdater, willInstallUpdateOnQuit item: SUAppcastItem, immediateInstallationBlock install: @escaping () -> Void) -> Bool {
        save(item)
        (startupCheck, pendingInstall) = (false, true)
        ready(L.restartNow, L.format(L.installsOnQuit, item.displayVersionString)) { [weak self] in
            self?.begin(L.installingUpdate)
            install()
        }
        return true
    }

    func updater(_ updater: SPUUpdater, didFinishUpdateCycleFor updateCheck: SPUUpdateCheck, error: Error?) {
        startupCheck = false
        if let error = error as NSError? {
            pendingInstall = false
            // Finding nothing newer is reported as an error too.
            ready(L.checkForUpdates, error.domain == SUSparkleErrorDomain && error.code == Int(SUError.noUpdateError.rawValue) ? L.upToDate : "\(L.updateFailed) \(error.localizedDescription)")
        } else if !pendingInstall && action == nil { ready(L.checkForUpdates, L.updatesIdle) }
    }
}
