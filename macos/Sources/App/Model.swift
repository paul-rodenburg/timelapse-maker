import AppKit
import SwiftUI
import UniformTypeIdentifiers

/// Something to tell the user, with what can be done about it.
struct AppMessage: Equatable {
    enum Kind { case info, success, error }
    var kind = Kind.info
    var text: String
    /// A video or project file the message is about.
    var exported: URL?
    var offersRelink = false
}

/// Photos and folders that were chosen for new timelines. The user still has to say how.
struct NewTimelines: Identifiable { let id = UUID(), sources: [PhotoSource], intoProject: Bool }

/// Whether the open project is on disk with all its changes. None is for a project without photos, which is not kept.
enum SaveState: CaseIterable { case none, saving, saved, failed }

/// Long work that blocks the window, shown in a sheet that can cancel it.
@MainActor
final class Job: ObservableObject, Identifiable {
    let title: String, token = Token()
    @Published var fraction: Double?
    @Published var detail = ""
    @Published private(set) var stopping = false
    private let started = Date()

    init(_ title: String) { self.title = title }

    /// The sheet stays until the work has really stopped and cleaned up.
    func cancel() { stopping = true; token.cancel() }

    func report(_ value: Double) {
        guard fraction == nil || value - fraction! >= 0.002 || value >= 1 else { return }
        fraction = value
        let elapsed = -started.timeIntervalSinceNow
        detail = L.percent(value)
        if value > 0.03 && elapsed > 2 { detail += " · " + L.format(L.timeLeft, clock(max(1, elapsed * (1 - value) / value))) }
    }

    func report(_ done: Int, _ total: Int) {
        guard total > 0, Double(done) / Double(total) >= fraction ?? 0 else { return }
        fraction = Double(done) / Double(total)
        detail = L.format(L.itemCount, done, total)
    }
}

func clock(_ seconds: Double) -> String {
    let s = Int(seconds.rounded())
    return s >= 3600 ? String(format: "%d:%02d:%02d", s / 3600, s / 60 % 60, s % 60) : String(format: "%d:%02d", s / 60, s % 60)
}

/// The open project and everything that happens to it.
@MainActor
final class Model: ObservableObject {
    enum Page: Hashable { case new, projects, overview(UUID), project(UUID), designer }

    let store = AppData.projects
    let player = PreviewPlayer()

    @Published var app = AppData.loadSettings() { didSet { appChanged(oldValue) } }
    @Published var page = Page.new { didSet { if page != oldValue { fullScreen = false; pageChanged(oldValue) } } }
    @Published private(set) var project: Project?
    /// The settings of the timeline that is showing.
    @Published var settings = TimelapseSettings() { didSet { if settings != oldValue { settingsChanged(oldValue) } } }

    @Published private(set) var sequence: [ImageItem] = []
    @Published private(set) var leftOut: [ImageItem] = []
    @Published private(set) var references: [ImageItem] = []
    /// Changes when the lists of photos have to be shown again.
    @Published private(set) var revision = 0
    @Published var showsLeftOut = false
    @Published var selection: [ImageItem] = []

    @Published private(set) var adding = false
    @Published private(set) var alignPending = false
    @Published private(set) var busyText: String?
    @Published private(set) var busyFraction = 0.0
    @Published var message: AppMessage?
    @Published var job: Job?
    @Published private(set) var projects: [ProjectSummary] = []
    @Published private(set) var saveState = SaveState.none
    /// Changes when undo or redo brought back earlier settings.
    @Published private(set) var restored = 0
    @Published var renaming: ProjectSummary?
    @Published var deleting: ProjectSummary?
    @Published var renamingTimeline: ProjectTimeline?
    @Published var merging: TimelineMerge?
    @Published var choosing: NewTimelines?
    @Published var fullScreen = false
    @AppStorage("options") var showsOptions = true
    @Published var updateReady = false

    /// Set by the application.
    weak var window: NSWindow?
    weak var designer: DesignerModel?
    var openSettings: () -> Void = {}
    var showUpdate: () -> Void = {}
    var languageChanged: () -> Void = {}
    /// Called when work that kept the app from quitting has ended.
    var jobEnded: () -> Void = {}

    @Published private var history = History(ProjectState(Project()))
    @Published private var working = false // Photos are being unlocked or looked up; undo has to wait.
    @Published private var duplicating = false
    private var attaching = false, dirty = false, newFingerprints = false, comparing = false, opened = false
    private var addToken = Token(), compareToken = Token(), alignToken = Token()
    private var saveTimer: Timer?, alignTimer: Timer?
    private lazy var watcher = FolderWatcher { [weak self] in self?.photosAppeared() }

    init() { refreshProjects() }

    /// The timeline that is showing.
    var timeline: ProjectTimeline? { project?.current }
    private weak var shown: ProjectTimeline?
    var manualCount: Int { timeline?.images.count { $0.manual != .none } ?? 0 }
    var alignedCount: Int { sequence.count { $0.pose != nil } }
    var allMissing: Bool { timeline.map { !$0.images.isEmpty && $0.images.allSatisfy(\.missing) } ?? false }
    var hasFolders: Bool { project?.sources.contains(where: \.isFolder) ?? false }
    var canExport: Bool { !sequence.isEmpty && !alignPending && job == nil }
    var isWorking: Bool { job != nil }
    var visible: [ImageItem] { showsLeftOut ? leftOut : sequence }

    // ---- App ----

    private func appChanged(_ old: AppSettings) {
        guard app != old else { return }
        AppData.save(app)
        if app.theme != old.theme { applyTheme() }
        if app.watchFolders != old.watchFolders { updateWatcher() }
        if app.language != old.language {
            L.use(app.language)
            message = nil // It is in the previous language.
            player.languageChanged()
            revision += 1
            languageChanged()
        }
    }

    func applyTheme() { NSApp.appearance = app.theme == .system ? nil : NSAppearance(named: app.theme == .light ? .aqua : .darkAqua) }

    private func pageChanged(_ old: Page) {
        player.pause()
        if page == .new || page == .projects { save(); refreshProjects() }
    }

    func refreshProjects() {
        Task {
            guard let (list, damaged) = try? await background({ [store] in store.list() }) else { return }
            projects = list
            if damaged > 0 && page == .projects { message = AppMessage(kind: .error, text: L.format(L.projectsDamaged, damaged)) }
        }
    }

    // ---- Projects ----

    func sources(_ urls: [URL]) -> [PhotoSource] {
        urls.map { $0.path(percentEncoded: false) }.map { $0.count > 1 && $0.hasSuffix("/") ? String($0.dropLast()) : $0 }.compactMap {
            let folder = ImageScanner.isFolder($0)
            return folder || ImageScanner.isImage($0) ? PhotoSource(path: $0, isFolder: folder, includeSubfolders: app.includeSubfolders) : nil
        }
    }

    /// Opens what was dropped or chosen in Finder: photos start a project, unless one is showing, and a backup is restored.
    /// For new timelines the user first chooses between all photos in one and letting the app find photos that look alike.
    func open(_ urls: [URL], intoProject: Bool = false) {
        guard job == nil else { return }
        if let backup = urls.first(where: { $0.pathExtension.lowercased() == ProjectBackup.fileExtension }) { return restore(backup) }
        let list = sources(urls)
        guard !list.isEmpty else { return }
        if intoProject, project != nil { Task { await add(list) } } else { choosing = NewTimelines(sources: list, intoProject: false) }
    }

    /// Makes the timelines that the user chose photos for. The minimum is how many have to look alike, or nil for one timeline with all photos.
    func start(_ new: NewTimelines, minimum: Int?) {
        choosing = nil
        (app.findSimilar, app.minimumSimilar) = (minimum != nil, minimum ?? app.minimumSimilar)
        guard !new.intoProject || project != nil && !adding && !working else { return }
        if !new.intoProject { create(new.sources) }
        Task {
            if let minimum { await find(new.sources, minimum: minimum) } else if new.intoProject { await addTimeline(new.sources) } else { await add(new.sources) }
        }
    }

    /// Starts a project that is named after the chosen files and folders, and shows it.
    private func create(_ sources: [PhotoSource]) {
        guard let first = sources.first else { return }
        let folder = first.isFolder ? first.path : (first.path as NSString).deletingLastPathComponent
        let name = (folder as NSString).lastPathComponent
        let new = Project(name: uniqueName(name.isEmpty || name == "/" ? L.defaultFileName : name), settings: app.defaults)
        attach(new)
        page = .project(new.id)
    }

    func uniqueName(_ name: String) -> String {
        let taken = Set(store.list().projects.map { $0.name.lowercased() })
        var result = name, n = 2
        while taken.contains(result.lowercased()) { result = "\(name) (\(n))"; n += 1 }
        return result
    }

    func openProject(_ id: UUID, overview: Bool = false) {
        let destination: Page = overview ? .overview(id) : .project(id)
        guard job == nil else { return }
        if project?.id == id { page = destination; return }
        save()
        Task {
            guard let loaded = try? await background({ [store] in try store.load(id) }) else {
                message = AppMessage(kind: .error, text: L.projectDamaged)
                refreshProjects()
                return
            }
            await loaded.refreshMissing()
            attach(loaded)
            page = destination
            await finishOpening(loaded)
        }
    }

    private func finishOpening(_ opened: Project) async {
        if app.checkForNewOnOpen && opened.sources.contains(where: \.isFolder) { await checkForNew(quiet: true) } else { await compare() }
        guard project === opened else { return }
        let missing = opened.missingCount
        if missing > 0 && message == nil { message = AppMessage(text: L.format(L.missingPhotos, missing), offersRelink: true) }
    }

    private func attach(_ new: Project?) {
        save()
        for token in [addToken, compareToken, alignToken] { token.cancel() }
        saveTimer?.invalidate()
        alignTimer?.invalidate()
        (dirty, newFingerprints, comparing, opened) = (false, false, false, false)
        (adding, working, alignPending, busyText, message, showsLeftOut, selection) = (false, false, false, nil, nil, false, [])
        attaching = true
        project = new
        settings = new?.current.settings ?? TimelapseSettings()
        shown = new?.current
        attaching = false
        player.pause()
        player.set([], settings: settings)
        references = new?.current.references ?? []
        rebuild()
        updateWatcher()
        saveState = new?.isEmpty == false ? .saved : .none
        history.reset(ProjectState(new ?? Project()))
    }

    func rename(_ item: ProjectSummary, to text: String) {
        let name = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty else { return }
        if let project, project.id == item.id {
            objectWillChange.send()
            project.name = name
            markDirty()
            record("name")
            save()
        } else {
            change { [store] in
                let project = try store.load(item.id)
                project.name = name
                try store.save(project, fingerprints: false)
            }
        }
    }

    /// A project without photos is not saved, so there is nothing to copy yet.
    func canDuplicate(_ item: ProjectSummary? = nil) -> Bool {
        guard job == nil, !duplicating else { return false }
        if let item, item.id != project?.id { return true }
        return !adding && project?.isEmpty == false
    }

    /// Makes an independent copy of a project, by default the open one, and opens it.
    func duplicate(_ item: ProjectSummary? = nil) {
        guard canDuplicate(item), let source = item ?? project.map(ProjectSummary.init) else { return }
        player.pause()
        if source.id == project?.id {
            save()
            if dirty { return } // Saving failed, which is already shown.
        }
        duplicating = true
        Task {
            defer { duplicating = false }
            do {
                let copy = try await background { [store] in try store.duplicate(source.id, name: ProjectStore.duplicateName(source.name, used: store.list().projects.map(\.name))) }
                refreshProjects()
                openProject(copy)
            } catch is DecodingError { message = AppMessage(kind: .error, text: L.projectDamaged) } catch {
                message = AppMessage(kind: .error, text: "\(L.saveFailed) \(error.localizedDescription)")
            }
        }
    }

    func delete(_ item: ProjectSummary) {
        if project?.id == item.id {
            dirty = false
            attach(nil)
            if page != .projects { page = .projects }
        }
        change { [store] in try store.delete(item.id) }
    }

    private func change(_ work: @escaping @Sendable () throws -> Void) {
        Task {
            do { try await background(work) } catch { message = AppMessage(kind: .error, text: error.localizedDescription) }
            refreshProjects()
        }
    }

    // ---- Timelines ----

    var hasTimelines: Bool { project.map { $0.timelines.count > 1 } ?? false }

    func show(_ timeline: ProjectTimeline) {
        guard let project, job == nil else { return }
        page = .project(project.id)
        guard project.current != timeline, project.timelines.contains(timeline) else { return }
        project.current = timeline
        history.refresh(capture(project))
        showCurrent()
        rebuild()
        // Which one is showing is saved too, but the user changed nothing.
        dirty = true
        saveSoon(1)
    }

    /// Takes over the settings and reference images of the timeline that the project shows now.
    private func showCurrent() {
        guard let project, project.current != shown else { return }
        shown = project.current
        alignToken.cancel()
        player.pause()
        attaching = true
        settings = project.current.settings
        attaching = false
        restored += 1
        references = project.current.references
        (showsLeftOut, message) = (false, nil)
        player.set([], settings: settings)
    }

    func rename(_ timeline: ProjectTimeline, to text: String) {
        let name = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty else { return }
        objectWillChange.send()
        timeline.name = name
        markDirty()
        record()
    }

    func delete(_ timeline: ProjectTimeline) {
        guard let project, hasTimelines, !adding, !working else { return }
        history.refresh(capture(project)) // So that undo shows what is showing now.
        project.remove(timeline)
        showCurrent()
        updateWatcher()
        rebuild()
        markDirty()
        record()
    }

    var canMerge: Bool { hasTimelines && !adding && !working && job == nil && page != .designer }
    var canEditProject: Bool { !adding && !working && job == nil }

    func beginMerge(into destination: ProjectTimeline, including others: [ProjectTimeline] = []) {
        guard let project, canMerge, project.timelines.contains(destination) else { return }
        player.pause()
        merging = TimelineMerge(project, into: destination, including: others)
    }

    func merge(_ plan: TimelineMerge) {
        guard let project, canMerge, plan.valid(in: project) else { return }
        history.refresh(capture(project))
        guard plan.apply(to: project) else { return }
        merging = nil
        page = .project(project.id)
        showCurrent()
        updateWatcher()
        rebuild()
        markDirty()
        record()
        Task { await compare() }
    }

    func setWatchFolders(_ watch: Bool?) {
        guard let project, canEditProject, watch != project.watchFolders else { return }
        project.watchFolders = watch
        updateWatcher()
        markDirty()
        record()
    }

    func setMinimum(_ value: Int) {
        guard let search = project?.automatic, canEditProject, Grouping.minimums.contains(value), search.minimum != value else { return }
        search.minimum = value
        search.pending = true
        markDirty()
        record("minimum")
    }

    private func updateWatcher() { watcher.watch((project?.watchFolders ?? app.watchFolders) ? project?.sources ?? [] : []) }

    private func photosAppeared() {
        if adding { watcher.restart() } else { Task { await checkForNew(quiet: true) } }
    }

    // ---- Undo ----

    var onProject: Bool {
        switch page {
        case .project, .overview: project != nil
        default: false
        }
    }
    var canUndo: Bool { page == .designer ? designer?.canUndo == true : onProject && history.canUndo && !adding && !working }
    var canRedo: Bool { page == .designer ? designer?.canRedo == true : onProject && history.canRedo && !adding && !working }

    func undo() {
        guard canUndo else { return }
        if page == .designer { designer?.undo() } else { restore { history.undo($0) } }
    }

    func redo() {
        guard canRedo else { return }
        if page == .designer { designer?.redo() } else { restore { history.redo($0) } }
    }

    private func capture(_ project: Project) -> ProjectState { ProjectState(project, previous: history.current) }

    /// Makes what the user just changed a step to undo. Quick changes of the same kind become one step.
    private func record(_ kind: String? = nil) {
        if let project { history.record(capture(project), kind: kind) }
    }

    private func restore(_ step: (ProjectState) -> ProjectState?) {
        guard let project, let state = step(capture(project)) else { return }
        let count = project.items.count, compares = state.restore(project)
        if project.current != shown { player.pause(); showsLeftOut = false; alignToken.cancel() }
        shown = project.current
        attaching = true
        settings = project.current.settings
        attaching = false
        restored += 1
        if project.items.count != count { message = nil } // It is about the photos that came or went.
        if compares { newFingerprints = true } // The file may lack those of photos that came back.
        references = project.current.references
        updateWatcher()
        rebuild()
        player.apply(settings)
        markDirty()
        if compares { Task { await compare() } }
    }

    // ---- Saving ----

    private func markDirty() {
        guard let project else { return }
        dirty = true
        saveState = project.isEmpty ? .none : .saving
        saveSoon(1)
    }

    private func saveSoon(_ seconds: Double) {
        saveTimer?.invalidate()
        saveTimer = Timer.scheduledTimer(withTimeInterval: seconds, repeats: false) { [weak self] _ in MainActor.assumeIsolated { self?.save() } }
    }

    func save() {
        saveTimer?.invalidate()
        guard dirty, let project, !project.isEmpty else { return }
        do {
            try store.save(project, fingerprints: newFingerprints)
            (dirty, newFingerprints) = (false, false)
            let summary = ProjectSummary(project)
            projects = [summary] + projects.filter { $0.id != summary.id }
            if message?.text.hasPrefix(L.saveFailed) == true { message = nil } // Solved.
            saveState = .saved
        } catch {
            if saveState != .failed { message = AppMessage(kind: .error, text: "\(L.saveFailed) \(error.localizedDescription)") }
            saveState = .failed
            saveSoon(10) // Perhaps the drive comes back.
        }
    }

    private func settingsChanged(_ old: TimelapseSettings) {
        guard !attaching, let timeline else { return }
        timeline.settings = settings
        func differs<T: Equatable>(_ path: KeyPath<TimelapseSettings, T>) -> Bool { old[keyPath: path] != settings[keyPath: path] }
        let scores = differs(\.matchMode) || differs(\.useLocation)
        if scores { timeline.scoreOpen() }
        if scores || differs(\.order) || differs(\.dateSource) || differs(\.thinning) || differs(\.similarityThreshold) || differs(\.fromDate) || differs(\.toDate) { rebuild() }
        else if differs(\.autoAlign) { scheduleAlign() }
        player.apply(settings)
        markDirty()
        let changes = settings.changes(from: old)
        record(changes.contains(",") ? nil : changes)
    }

    func saveDefaults() {
        var defaults = settings
        (defaults.fromDate, defaults.toDate) = (nil, nil) // Belongs to these photos only.
        app.defaults = defaults
        message = AppMessage(kind: .success, text: L.defaultsSaved)
    }

    // ---- Photos ----

    /// Adds photos to the timeline that is showing.
    func add(_ sources: [PhotoSource]) async {
        guard let timeline else { return }
        await add(isStep: true) { try await timeline.add(sources, progress: $1, token: $2) }
    }

    private func addTimeline(_ sources: [PhotoSource]) async {
        let new = ProjectTimeline(settings: app.defaults)
        await add(isStep: true) {
            let result = try await new.add(sources, progress: $1, token: $2)
            if !new.images.isEmpty { $0.addTimeline(new) }
            return result
        }
    }

    /// Makes timelines of the photos that look alike.
    private func find(_ sources: [PhotoSource], minimum: Int) async {
        await add(isStep: true, minimum: minimum) { [self] project, progress, token in
            let result = try await project.find(sources, minimum: minimum, settings: app.defaults, progress: progress, looking: { setBusy(L.findingSimilar, 0, 0) },
                                                comparing: report(L.findingSimilar, token), token: token)
            if !project.timelines.contains(where: \.found) { project.stopSearching() }
            return result
        }
    }

    /// Quiet means only reporting when there is something new.
    func checkForNew(quiet: Bool = false) async {
        await add(quiet: quiet) { [self] in try await $0.checkForNew(settings: app.defaults, progress: $1, token: $2) }
    }

    /// A step is something the user chose to add, so undo can take it out again. The minimum is that of a search for new timelines.
    private func add(quiet: Bool = false, isStep: Bool = false, minimum: Int? = nil, _ work: (Project, @escaping Progress, Token) async throws -> AddResult) async {
        guard let project, !adding, !working else { return }
        let first = !opened, wasEmpty = project.isEmpty, wasComparing = comparing
        (opened, adding) = (true, true)
        if !quiet { message = nil }
        alignToken.cancel()
        compareToken.cancel() // Started again below, with the new photos included.
        addToken.cancel()
        addToken = Token()
        let token = addToken
        setBusy(L.scanning, 0, 0)
        guard let result = try? await work(project, report(L.scanning, token), token), !token.isCancelled else {
            if !token.isCancelled { (adding, busyText) = (false, nil) }
            return // Another project was opened.
        }
        (adding, busyText) = (false, nil)
        updateWatcher()
        if quiet && result.added.isEmpty && result.timelines.isEmpty && result.replaced == 0 && result.unavailable.isEmpty && !wasComparing && !first { return scheduleAlign() }
        if !result.unavailable.isEmpty {
            await project.refreshMissing() // The folder may have moved.
            guard project === self.project else { return }
        }
        markDirty()
        let now = capture(project)
        if wasEmpty { history.reset(now) } // A project starts with its first photos.
        else if isStep { history.record(now) }
        else if result.replaced > 0 { history.reset(now) } // The earlier steps are about photos that made way.
        else {
            if !result.timelines.isEmpty { history.reset(now) } // The earlier steps do not know where these photos belong.
            else if !result.added.isEmpty { history.rewrite { $0.with(result.placed) } }
            history.refresh(now)
        }
        showCurrent()
        rebuild()
        await compare()
        guard project === self.project else { return }

        var parts: [String] = []
        let used = Set(project.timelines.flatMap { $0.sequence() })
        if project.isEmpty { parts.append(L.noPhotos) }
        else if let minimum, result.timelines.isEmpty { parts.append(L.format(wasEmpty ? L.noneSimilar : L.noneSimilarAdded, minimum)) }
        else if !result.timelines.isEmpty { parts.append(L.format(L.timelinesFound, result.timelines.count, project.automatic?.rest.images.count { $0.manual != .exclude } ?? 0)) }
        else if result.added.isEmpty { if !quiet { parts.append(L.noNewPhotos) } }
        else if !wasEmpty { parts.append(L.format(L.addedPhotos, result.added.count, Set(result.added).intersection(used).count)) }
        if result.unreadable > 0 && (!quiet || !result.added.isEmpty) { parts.append(L.format(L.unreadable, result.unreadable)) }
        if !result.unavailable.isEmpty { parts.append(L.format(L.folderUnavailable, result.unavailable.joined(separator: ", "))) }
        if !parts.isEmpty {
            message = AppMessage(kind: result.unavailable.isEmpty ? .info : .error, text: parts.joined(separator: " "), offersRelink: project.missingCount > 0)
        }
    }

    func addReferences(_ paths: [String]) async {
        guard let project, let timeline else { return }
        var failed = false
        for path in paths where !timeline.references.contains(where: { $0.path == path }) {
            var item = timeline.images.first { $0.path == path }
            if item == nil { item = try? await background { ImageScanner.read(path) } }
            if let item { timeline.references.append(item) } else { failed = true }
        }
        guard project === self.project else { return }
        if failed { message = AppMessage(kind: .error, text: L.referenceFailed) }
        record()
        references = project.current.references
        await compare()
    }

    /// Nil removes all of them.
    func removeReference(_ item: ImageItem?) {
        guard let timeline else { return }
        if let item { timeline.references.removeAll { $0 == item } } else { timeline.references = [] }
        record()
        references = timeline.references
        Task { await compare() }
    }

    /// Judges all photos again, including the ones that were locked in.
    func reanalyze() async {
        guard let project, let timeline, !adding, !working else { return }
        compareToken.cancel()
        working = true
        setBusy(L.comparing, 0, 0)
        await timeline.unlock()
        guard project === self.project else { return }
        working = false
        record()
        newFingerprints = true
        references = project.current.references
        await compare()
    }

    private func compare() async {
        guard let project else { return }
        alignToken.cancel() // Started again by the rebuild below.
        compareToken.cancel()
        compareToken = Token()
        let token = compareToken
        comparing = true
        do { if try await project.compare(progress: report(L.comparing, token), token: token) > 0 { newFingerprints = true } } catch { if token.isCancelled { return } }
        if token.isCancelled { return } // A newer comparison or another project took over.
        (comparing, busyText) = (false, nil)
        history.refresh(capture(project))
        rebuild()
        markDirty()
    }

    func setManual(_ items: [ImageItem], _ choice: ManualChoice) {
        for item in items { item.manual = choice }
        rebuild()
        markDirty()
        record()
    }

    func clearManual() { setManual(timeline?.images ?? [], .none) }

    /// Moves the selected photos to the other list.
    func moveSelection() { setManual(selection, showsLeftOut ? .include : .exclude) }

    private func rebuild() {
        sequence = timeline?.sequence() ?? []
        leftOut = timeline?.rejected() ?? []
        selection = []
        revision += 1
        player.set(sequence)
        scheduleAlign()
    }

    // ---- Auto-align ----

    private func scheduleAlign() {
        alignToken.cancel()
        alignTimer?.invalidate()
        let pending = settings.autoAlign && Aligner.needsWork(sequence) && project != nil
        if pending {
            alignTimer = Timer.scheduledTimer(withTimeInterval: 0.6, repeats: false) { [weak self] _ in MainActor.assumeIsolated { _ = Task { await self?.align() } } }
        }
        if pending != alignPending { alignPending = pending; player.redraw() }
    }

    private func align() async {
        guard let project, let timeline, !adding, busyText == nil else { return } // Scheduled again when that is done.
        alignToken.cancel()
        alignToken = Token()
        let token = alignToken, source = settings.dateSource
        let images = sequence.sorted { $0.date(source) < $1.date(source) }
        setBusy(L.aligning, 0, 0)
        var problem: String?
        do { try await Aligner.align(images, progress: report(L.aligning, token), token: token) } catch {
            if !token.isCancelled {
                problem = "\(L.alignFailed) \(error.localizedDescription)"
                for image in images { image.alignChecked = true } // Do not try the same thing forever.
            }
        }
        if token.isCancelled {
            // Whatever took over shows its own progress, except when aligning was simply turned off.
            if project === self.project && !adding && busyText == L.aligning { busyText = nil }
            return
        }
        // The positions are relative to these photos only, so others have to be aligned when they join in.
        let done = Set(images)
        for image in timeline.images where !done.contains(image) { (image.alignChecked, image.pose) = (false, nil) }
        (alignPending, busyText) = (false, nil)
        markDirty()
        if let problem { message = AppMessage(kind: .error, text: problem) }
        player.redraw()
    }

    // ---- Missing photos ----

    func findMoved() {
        guard let project, !adding, !working else { return }
        Task {
            await project.refreshMissing()
            guard project === self.project else { return }
            guard project.items.contains(where: \.missing) else { return message = AppMessage(text: L.relinkNothing) }
            guard let folder = await Panels.folder(self), project === self.project, !adding, !working else { return }
            message = nil
            working = true
            let result: Result<Int, Error>
            do { result = .success(try await project.relink(folder.path(percentEncoded: false))) } catch { result = .failure(error) }
            guard project === self.project else { return }
            working = false
            let found: Int
            switch result {
            case .success(let n): found = n
            case .failure(let error): return message = AppMessage(kind: .error, text: error.localizedDescription)
            }
            if found > 0 {
                history.reset(capture(project)) // Earlier steps would bring back the old folders.
                newFingerprints = true // They are stored by path.
                markDirty()
                references = project.current.references
                updateWatcher()
                await compare()
                guard project === self.project else { return }
            }
            let missing = project.missingCount
            var text = found == 0 ? L.relinkNone : L.format(L.relinkDone, found)
            if missing > 0 { text += " " + L.format(L.missingPhotos, missing) }
            message = AppMessage(kind: found == 0 ? .error : .success, text: text, offersRelink: missing > 0)
        }
    }

    // ---- Choosing files ----

    func chooseTimeline(folder: Bool) {
        Task {
            let urls = folder ? await Panels.folder(self).map { [$0] } ?? [] : await Panels.images(self), list = sources(urls)
            if !list.isEmpty && project != nil && job == nil { choosing = NewTimelines(sources: list, intoProject: true) }
        }
    }
    func choosePhotos(new: Bool) { Task { let urls = await Panels.images(self); open(urls, intoProject: !new) } }
    func chooseFolder(new: Bool) { Task { if let url = await Panels.folder(self) { open([url], intoProject: !new) } } }
    func chooseReferences() { Task { let urls = await Panels.images(self); if !urls.isEmpty { await addReferences(urls.map { $0.path(percentEncoded: false) }) } } }

    // ---- Export and backup ----

    func export(_ format: ExportFormat) {
        guard canExport, let project else { return }
        player.pause()
        Task {
            guard let target = await exportTarget(project, format), job == nil else { return }
            message = nil
            let work = ExportJob(sequence, settings.with(format == .hevc ? .hevc : .h264), locale: L.locale), job = Job(format.isVideo ? L.exporting : L.exportingProject)
            job.fraction = 0
            let awake = ProcessInfo.processInfo.beginActivity(options: [.userInitiated, .idleSystemSleepDisabled], reason: L.exporting)
            let outcome = await run(job) {
                let progress: @Sendable (Double) -> Void = { p in DispatchQueue.main.async { job.report(p) } }
                return format.isVideo ? try VideoExporter.export(work, to: target, progress: progress, token: job.token)
                    : try EditorProject.export(work, format, to: target, progress: progress, token: job.token)
            }
            ProcessInfo.processInfo.endActivity(awake)
            switch outcome {
            case .success(let skipped):
                var text = format.isVideo ? L.exportDone : L.exportProjectDone
                if skipped > 0 { text += " " + L.format(L.exportSkipped, skipped) }
                message = AppMessage(kind: .success, text: "\(text) \(target.path(percentEncoded: false))", exported: target)
            case .failure(_ as CancellationError): message = AppMessage(text: L.exportCancelled)
            case .failure(_ as EncoderUnavailable): message = AppMessage(kind: .error, text: L.encoderMissing)
            case .failure(let error): message = AppMessage(kind: .error, text: "\(format.isVideo ? L.exportFailed : L.exportProjectFailed) \(error.localizedDescription)")
            }
        }
    }

    /// Asks for a file, or makes up a new name in the export folder when the user prefers that.
    private func exportTarget(_ project: Project, _ format: ExportFormat) async -> URL? {
        let name = Panels.safe(hasTimelines ? "\(project.name) - \(project.title(project.current))" : project.name), folder = app.exportFolder.map { URL(filePath: $0, directoryHint: .isDirectory) } ?? .moviesDirectory
        guard !app.askExportLocation, ImageScanner.isFolder(folder.path(percentEncoded: false)) else {
            return await Panels.save(self, name: name, type: format.isVideo ? .mpeg4Movie : UTType(filenameExtension: format.fileExtension) ?? .xml, folder: folder)
        }
        var url = folder.appending(path: name + "." + format.fileExtension), n = 2
        while FileManager.default.fileExists(atPath: url.path(percentEncoded: false)) { url = folder.appending(path: "\(name) (\(n)).\(format.fileExtension)"); n += 1 }
        return url
    }

    func backUp(_ item: ProjectSummary? = nil) {
        player.pause()
        Task {
            var source = project
            if let item, item.id != project?.id {
                source = try? await background { [store] in try store.load(item.id) }
                if source == nil { message = AppMessage(kind: .error, text: L.projectDamaged) }
            }
            guard let source, job == nil, let size = try? await ProjectBackup.measure(source), job == nil,
                  let onlySelected = await Panels.backupPhotos(self, size, canSelect: source.timelines.contains { !$0.sequence().isEmpty }) else { return }
            let day = Date().formatted(.iso8601.year().month().day())
            guard let target = await Panels.save(self, name: "\(Panels.safe(source.name)) \(day)", type: .timelapse, folder: nil), job == nil else { return }
            let job = Job(L.backingUp)
            self.job = job
            do {
                let result = try await ProjectBackup.save(source, to: target, onlySelected: onlySelected, progress: { done, total in DispatchQueue.main.async { job.report(done, total) } }, token: job.token)
                var text = L.format(L.backupDone, result.photos)
                if result.missing > 0 { text += " " + L.format(L.backupMissing, result.missing) }
                message = AppMessage(kind: .success, text: text)
            } catch {
                if !job.token.isCancelled { message = AppMessage(kind: .error, text: "\(L.backupFailed) \(error.localizedDescription)") }
            }
            end()
        }
    }

    func chooseBackup() { Task { if let url = await Panels.backup(self) { restore(url) } } }

    private func restore(_ backup: URL) {
        Task {
            guard await Panels.ask(self, L.restoreTitle, L.restoreText, L.selectFolder), let folder = await Panels.folder(self), job == nil else { return }
            let job = Job(L.restoring)
            let outcome = await run(job) {
                try ProjectBackup.restore(backup, into: folder, progress: { done, total in DispatchQueue.main.async { job.report(done, total) } }, token: job.token)
            }
            switch outcome {
            case .success(let project):
                project.name = uniqueName(project.name.allSatisfy(\.isWhitespace) ? L.defaultFileName : project.name)
                do {
                    try await background { [store] in try store.save(project) }
                    openProject(project.id)
                } catch { message = AppMessage(kind: .error, text: "\(L.restoreFailed) \(error.localizedDescription)") }
            case .failure(_ as CancellationError): break
            case .failure(_ as ProjectBackup.Invalid): message = AppMessage(kind: .error, text: L.restoreInvalid)
            case .failure(let error): message = AppMessage(kind: .error, text: "\(L.restoreFailed) \(error.localizedDescription)")
            }
        }
    }

    private func run<T: Sendable>(_ job: Job, _ work: @escaping @Sendable () throws -> T) async -> Result<T, Error> {
        self.job = job
        defer { end() }
        do { return .success(try await background(work)) } catch { return .failure(error) }
    }

    private func end() {
        job = nil
        jobEnded()
    }

    // ---- Busy ----

    private func report(_ template: String, _ token: Token) -> Progress {
        // Reports arrive later than the work itself, so ignore those of work that is over.
        let last = Counter()
        return { done, total in
            let n = last.add()
            if total > 200 && n % 5 != 0 { return } // Enough for a smooth bar.
            DispatchQueue.main.async { MainActor.assumeIsolated { [weak self] in if !token.isCancelled && done < total && self?.busyText != nil { self?.setBusy(template, done, total) } } }
        }
    }

    private func setBusy(_ template: String, _ done: Int, _ total: Int) {
        busyText = L.format(template, done, total)
        busyFraction = total == 0 ? 0 : Double(done) / Double(total)
    }
}

extension UTType { static let timelapse = UTType(exportedAs: "com.paul-rodenburg.timelapse-maker.backup", conformingTo: .data) }

/// Native file panels and questions, as sheets on the main window.
@MainActor
enum Panels {
    private static func show(_ panel: NSSavePanel, _ model: Model) async -> Bool {
        guard let window = model.window, window.isVisible, window.attachedSheet == nil else { return panel.runModal() == .OK }
        return await panel.beginSheetModal(for: window) == .OK
    }

    static func folder(_ model: Model) async -> URL? {
        let panel = NSOpenPanel()
        (panel.canChooseDirectories, panel.canChooseFiles, panel.canCreateDirectories) = (true, false, true)
        return await show(panel, model) ? panel.url : nil
    }

    static func images(_ model: Model) async -> [URL] {
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = true
        panel.allowedContentTypes = ImageScanner.types
        return await show(panel, model) ? panel.urls : []
    }

    static func backup(_ model: Model) async -> URL? {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.timelapse]
        return await show(panel, model) ? panel.url : nil
    }

    static func save(_ model: Model, name: String, type: UTType, folder: URL?) async -> URL? {
        let panel = NSSavePanel()
        panel.nameFieldStringValue = name
        panel.allowedContentTypes = [type]
        panel.canCreateDirectories = true
        if let folder { panel.directoryURL = folder }
        return await show(panel, model) ? panel.url : nil
    }

    /// Lets the user choose between all photos (false) and only those in the timelapse (true); nil when cancelled.
    static func backupPhotos(_ model: Model, _ size: (all: ProjectBackup.Size, selected: ProjectBackup.Size), canSelect: Bool) async -> Bool? {
        final class Target: NSObject { @objc func pick() {} } // Buttons with the same action switch each other off.
        let target = Target(), stack = NSStackView()
        (stack.orientation, stack.alignment, stack.spacing) = (.vertical, .leading, 3)
        func option(_ title: String, _ size: ProjectBackup.Size) -> NSButton {
            let detail = L.format(L.backupSize, L.number(size.photos), size.bytes.formatted(.byteCount(style: .file).locale(L.locale)))
            let button = NSButton(radioButtonWithTitle: title, target: target, action: #selector(Target.pick)), label = NSTextField(labelWithString: detail)
            button.setAccessibilityLabel("\(title), \(detail)")
            (label.font, label.textColor) = (.systemFont(ofSize: NSFont.smallSystemFontSize), .secondaryLabelColor)
            label.setAccessibilityElement(false)
            stack.addArrangedSubview(button)
            let row = NSStackView(views: [label])
            row.edgeInsets.left = 20 // Below the title instead of the button.
            stack.addArrangedSubview(row)
            stack.setCustomSpacing(12, after: row)
            return button
        }
        let all = option(L.backupAll, size.all), selected = option(L.backupSelected, size.selected)
        all.state = .on
        selected.isEnabled = canSelect
        stack.frame.size = NSSize(width: max(stack.fittingSize.width, 228), height: stack.fittingSize.height) // The width of an alert.
        guard await ask(model, L.backupChoice, L.backupChoiceHelp, L.backupContinue, stack) else { return nil }
        return withExtendedLifetime(target) { selected.state == .on }
    }

    static func ask(_ model: Model, _ title: String, _ text: String, _ action: String, _ accessory: NSView? = nil) async -> Bool {
        let alert = NSAlert()
        alert.accessoryView = accessory
        (alert.messageText, alert.informativeText) = (title, text)
        alert.addButton(withTitle: action)
        alert.addButton(withTitle: L.cancel)
        guard let window = model.window, window.isVisible, window.attachedSheet == nil else { return alert.runModal() == .alertFirstButtonReturn }
        return await alert.beginSheetModal(for: window) == .alertFirstButtonReturn
    }

    static func safe(_ name: String) -> String { String(name.map { "/:\0".contains($0) ? "_" : $0 }) }
}
