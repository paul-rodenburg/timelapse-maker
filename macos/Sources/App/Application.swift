import AppKit
import Combine
import SwiftUI

@MainActor
final class Application: NSObject, NSApplicationDelegate, NSWindowDelegate, NSMenuItemValidation {
    private let name = AppData.name
    private let model = Model()
    private let navigation = SettingsNavigation()
    private lazy var updates = Updates(model)
    private lazy var fullScreen = FullScreen(model)
    private var mainWindow: NSWindow?, settingsWindow: NSWindow?
    private var sidebarLock: SidebarLock?
    private var watching: Set<AnyCancellable> = []
    private var waiting: [URL] = [], launched = false

    func applicationWillFinishLaunching(_ notification: Notification) { L.use(model.app.language) }

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSWindow.allowsAutomaticWindowTabbing = false
        model.applyTheme()
        buildMenu()
        model.openSettings = { [weak self] in self?.openSettings() }
        model.showUpdate = { [weak self] in self?.checkForUpdates() }
        model.languageChanged = { [weak self] in
            // The menu may still be open while the setting changes.
            DispatchQueue.main.async {
                self?.buildMenu()
                self?.settingsWindow?.title = L.navSettings
                self?.updates.languageChanged()
            }
        }
        model.jobEnded = { [weak self] in if self?.quitting == true { NSApp.reply(toApplicationShouldTerminate: true) } }
        model.$fullScreen.removeDuplicates().dropFirst().sink { [weak self] show in DispatchQueue.main.async { self?.fullScreen.show(show) } }.store(in: &watching)
        updates.$found.sink { [weak self] in self?.model.updateReady = $0 }.store(in: &watching)

        let recovery = LaunchRecovery.begin()
        showMainWindow()
        NSApp.activate()
        updates.start()
        launched = true
        let paths = CommandLine.arguments.dropFirst().filter { !$0.hasPrefix("-") && FileManager.default.fileExists(atPath: $0) }
        let urls = waiting + paths.map { URL(filePath: $0) }
        waiting = []
        if !urls.isEmpty { model.open(urls) }
        if recovery { updates.offerRollback() }
    }

    // ---- Windows ----

    private func showMainWindow() {
        if let mainWindow { mainWindow.makeKeyAndOrderFront(nil); return }
        let size = NSSize(width: 1240, height: 800)
        let window = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                              backing: .buffered, defer: false)
        window.title = name
        window.toolbarStyle = .unified
        window.contentViewController = NSHostingController(rootView: WorkspaceView(model: model))
        window.contentMinSize = NSSize(width: 900, height: 600)
        // Assigning the controller shrinks the window to its smallest size.
        window.setContentSize(size)
        window.delegate = self
        window.isReleasedWhenClosed = false
        window.center()
        window.setFrameAutosaveName("Workspace")
        model.window = window
        mainWindow = window
        window.makeKeyAndOrderFront(nil)
    }

    @objc private func openSettings() { showSettings(tab: nil) }

    private func showSettings(tab: SettingsTab?) {
        if let tab { navigation.tab = tab }
        if settingsWindow == nil {
            let size = NSSize(width: 740, height: 620)
            let window = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                                  backing: .buffered, defer: false)
            window.title = L.navSettings
            window.toolbarStyle = .unified
            let controller = NSHostingController(rootView: HostedSettings(navigation: navigation, model: model, updates: updates))
            // SwiftUI would otherwise replace the size limits below.
            controller.sizingOptions = []
            window.contentViewController = controller
            window.contentMinSize = NSSize(width: 700, height: 480)
            window.setContentSize(size)
            window.isReleasedWhenClosed = false
            window.center()
            window.layoutIfNeeded()
            sidebarLock = SidebarLock(window)
            settingsWindow = window
        }
        settingsWindow?.makeKeyAndOrderFront(nil)
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        guard launched else { waiting += urls; return }
        showMainWindow()
        model.open(urls)
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows visible: Bool) -> Bool {
        if !visible { showMainWindow() }
        return true
    }

    func applicationSupportsSecureRestorableState(_ app: NSApplication) -> Bool { true }

    // Like in Windows, closing the window ends the app. A running export first cleans up its unfinished file.
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }

    /// The sheet with the progress would otherwise block quitting until the work is done.
    func windowWillBeginSheet(_ notification: Notification) {
        DispatchQueue.main.async { [self] in if model.job != nil { mainWindow?.attachedSheet?.preventsApplicationTerminationWhenModal = false } }
    }

    func windowShouldClose(_ window: NSWindow) -> Bool {
        guard window === mainWindow else { return true }
        NSApp.terminate(nil)
        return false
    }

    private var quitting = false
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        model.save()
        guard let job = model.job else { return .terminateNow }
        quitting = true
        job.cancel()
        return .terminateLater
    }

    func applicationWillTerminate(_ notification: Notification) {
        model.save()
        LaunchRecovery.finish()
    }

    // ---- Menus ----

    @objc private func checkForUpdates() { showSettings(tab: .updates); updates.advance() }
    @objc private func showNotes() { showSettings(tab: .updates); navigation.notes = true }
    @objc private func openRepository() { NSWorkspace.shared.open(Updates.project) }
    @objc private func newTimelapse() { showMainWindow(); model.page = .new }
    @objc private func showProjects() { showMainWindow(); model.page = .projects }
    @objc private func openPhotos() { showMainWindow(); model.choosePhotos(new: true) }
    @objc private func openFolder() { showMainWindow(); model.chooseFolder(new: true) }
    @objc private func addPhotos() { model.choosePhotos(new: false) }
    @objc private func addFolder() { model.chooseFolder(new: false) }
    @objc private func newTimelinePhotos() { model.chooseTimeline(folder: false) }
    @objc private func newTimelineFolder() { model.chooseTimeline(folder: true) }
    @objc private func checkForNew() { Task { await model.checkForNew() } }
    @objc private func findMoved() { model.findMoved() }
    @objc private func renameProject() { model.renaming = model.project.map(ProjectSummary.init) }
    @objc private func duplicateProject() { model.duplicate() }
    @objc private func undoStep() { if typing?.canUndo == true { NSApp.sendAction(Selector(("undo:")), to: nil, from: self) } else if mainIsFree { model.undo() } }
    @objc private func redoStep() { if typing?.canRedo == true { NSApp.sendAction(Selector(("redo:")), to: nil, from: self) } else if mainIsFree { model.redo() } }
    @objc private func backUp() { model.backUp() }
    @objc private func restoreBackup() { showMainWindow(); model.chooseBackup() }
    @objc private func exportTimelapse(_ item: NSMenuItem) { model.export(ExportFormat.allCases[item.tag]) }
    @objc private func toggleOptions() { model.showsOptions.toggle(); model.objectWillChange.send() }
    @objc private func togglePlay() { model.player.togglePlay() }
    @objc private func previous() { model.player.step(-1) }
    @objc private func next() { model.player.step(1) }
    @objc private func toggleLoop() { model.settings.loop.toggle() }
    @objc private func playFullScreen() { model.fullScreen.toggle() }
    @objc private func toggleSidebar() { NSApp.sendAction(#selector(NSSplitViewController.toggleSidebar(_:)), to: nil, from: self) }

    /// The undo of the text that is being typed, which goes before that of the project.
    private var typing: UndoManager? { (NSApp.keyWindow?.firstResponder as? NSTextView).flatMap { $0.isEditable ? $0.undoManager : nil } }
    private var mainIsFree: Bool { model.job == nil && !model.fullScreen && settingsWindow?.isKeyWindow != true && mainWindow?.attachedSheet == nil }

    func validateMenuItem(_ item: NSMenuItem) -> Bool {
        let usable = model.job == nil && mainWindow?.attachedSheet == nil
        let free = usable && !model.fullScreen // The player covers everything else.
        let onProject = if case .project = model.page { model.project != nil } else { false }
        switch item.action {
        case #selector(newTimelapse), #selector(showProjects), #selector(openPhotos), #selector(openFolder), #selector(restoreBackup): return free
        case #selector(addPhotos), #selector(addFolder): return free && onProject && !model.adding
        case #selector(newTimelinePhotos), #selector(newTimelineFolder), #selector(findMoved): return free && model.onProject && !model.adding
        case #selector(checkForNew): return free && model.onProject && !model.adding && model.hasFolders
        case #selector(renameProject), #selector(backUp): return free && model.onProject
        case #selector(duplicateProject): return free && model.onProject && model.canDuplicate()
        case #selector(undoStep): return typing?.canUndo == true || mainIsFree && model.canUndo
        case #selector(redoStep): return typing?.canRedo == true || mainIsFree && model.canRedo
        case #selector(exportTimelapse): return free && onProject && model.canExport
        case #selector(toggleOptions): return onProject
        case #selector(togglePlay):
            item.title = model.player.isPlaying ? L.pause : L.play
            return usable && onProject && !model.sequence.isEmpty
        case #selector(toggleLoop):
            item.state = model.settings.loop ? .on : .off
            return onProject
        case #selector(previous), #selector(next), #selector(playFullScreen): return usable && onProject && !model.sequence.isEmpty
        case #selector(toggleSidebar): return NSApp.keyWindow === mainWindow
        default: return true
        }
    }

    /// The formats to export to, for the menu bar and the button in the toolbar.
    func addExports(to menu: NSMenu) {
        for (title, formats) in [(L.exportVideos, ExportFormat.videos), (L.exportProjects, ExportFormat.projects)] {
            menu.addItem(.sectionHeader(title: title))
            for format in formats {
                let item = menu.addItem(withTitle: format.title + "…", action: #selector(exportTimelapse), keyEquivalent: "")
                item.target = self
                item.tag = ExportFormat.allCases.firstIndex(of: format)!
            }
        }
    }

    private func buildMenu() {
        let bar = NSMenu()
        NSApp.mainMenu = bar
        func menu(_ title: String) -> NSMenu {
            let parent = NSMenuItem(), menu = NSMenu(title: title)
            parent.submenu = menu
            bar.addItem(parent)
            return menu
        }
        func add(_ menu: NSMenu, _ title: String, _ action: Selector, _ key: String = "", _ modifiers: NSEvent.ModifierFlags = .command, mine: Bool = true) {
            let item = menu.addItem(withTitle: title, action: action, keyEquivalent: key)
            if !key.isEmpty { item.keyEquivalentModifierMask = modifiers }
            item.target = mine ? self : nil
        }

        let application = menu(name)
        add(application, L.about(name), #selector(NSApplication.orderFrontStandardAboutPanel(_:)), mine: false)
        application.addItem(.separator())
        add(application, L.settingsMenu, #selector(openSettings), ",")
        add(application, L.updatesMenu, #selector(checkForUpdates))
        application.addItem(.separator())
        let services = NSMenu(title: L.services)
        application.addItem(withTitle: L.services, action: nil, keyEquivalent: "").submenu = services
        NSApp.servicesMenu = services
        application.addItem(.separator())
        add(application, L.hide(name), #selector(NSApplication.hide(_:)), "h", mine: false)
        add(application, L.hideOthers, #selector(NSApplication.hideOtherApplications(_:)), "h", [.command, .option], mine: false)
        add(application, L.showAll, #selector(NSApplication.unhideAllApplications(_:)), mine: false)
        application.addItem(.separator())
        add(application, L.quit(name), #selector(NSApplication.terminate(_:)), "q", mine: false)

        let file = menu(L.file)
        add(file, L.navNew, #selector(newTimelapse), "n")
        add(file, L.openPhotos, #selector(openPhotos), "o")
        add(file, L.openFolder, #selector(openFolder), "o", [.command, .shift])
        add(file, L.navProjects, #selector(showProjects), "p", [.command, .shift])
        file.addItem(.separator())
        add(file, L.addPhotos + "…", #selector(addPhotos), "i")
        add(file, L.addFolder + "…", #selector(addFolder), "i", [.command, .shift])
        add(file, L.newTimelinePhotos + "…", #selector(newTimelinePhotos))
        add(file, L.newTimelineFolder + "…", #selector(newTimelineFolder))
        add(file, L.checkForNew, #selector(checkForNew), "r")
        add(file, L.relink, #selector(findMoved))
        file.addItem(.separator())
        add(file, L.rename + "…", #selector(renameProject), String(UnicodeScalar(NSF2FunctionKey)!), [])
        add(file, L.duplicate, #selector(duplicateProject))
        add(file, L.backup, #selector(backUp))
        add(file, L.backupRestore + "…", #selector(restoreBackup))
        file.addItem(.separator())
        let export = NSMenu(title: L.export)
        file.addItem(withTitle: L.export, action: nil, keyEquivalent: "").submenu = export
        addExports(to: export)
        export.items.first { $0.action != nil }?.keyEquivalent = "e"
        file.addItem(.separator())
        add(file, L.closeWindow, #selector(NSWindow.performClose(_:)), "w", mine: false)

        let edit = menu(L.edit)
        add(edit, L.undo, #selector(undoStep), "z")
        add(edit, L.redo, #selector(redoStep), "z", [.command, .shift])
        edit.addItem(.separator())
        add(edit, L.cut, #selector(NSText.cut(_:)), "x", mine: false)
        add(edit, L.copy, #selector(NSText.copy(_:)), "c", mine: false)
        add(edit, L.paste, #selector(NSText.paste(_:)), "v", mine: false)
        add(edit, L.selectAll, #selector(NSText.selectAll(_:)), "a", mine: false)

        let view = menu(L.view)
        add(view, L.toggleSidebar, #selector(toggleSidebar), "s", [.command, .control])
        add(view, L.toggleOptions, #selector(toggleOptions), "i", [.command, .option])
        view.addItem(.separator())
        add(view, L.enterFullScreen, #selector(NSWindow.toggleFullScreen(_:)), "f", [.command, .control], mine: false)

        let playback = menu(L.playback)
        add(playback, L.play, #selector(togglePlay), "\r")
        add(playback, L.previous, #selector(previous), "[")
        add(playback, L.next, #selector(next), "]")
        playback.addItem(.separator())
        add(playback, L.loop, #selector(toggleLoop), "l")
        add(playback, L.playFullScreen, #selector(playFullScreen), "f", [.command, .shift])

        let window = menu(L.window)
        NSApp.windowsMenu = window
        add(window, L.minimize, #selector(NSWindow.performMiniaturize(_:)), "m", mine: false)
        add(window, L.zoom, #selector(NSWindow.performZoom(_:)), mine: false)
        window.addItem(.separator())
        add(window, L.bringToFront, #selector(NSApplication.arrangeInFront(_:)), mine: false)

        let help = menu(L.help)
        NSApp.helpMenu = help
        add(help, L.releaseNotes, #selector(showNotes))
        add(help, L.sourceCode, #selector(openRepository))
    }
}

@main
struct TimelapseMakerApp {
    @MainActor static func main() {
        let app = NSApplication.shared
        let delegate = Application()
        app.delegate = delegate
        app.setActivationPolicy(.regular)
        withExtendedLifetime(delegate) { app.run() }
    }
}
