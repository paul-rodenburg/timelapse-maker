import Foundation

/// Undo and redo for something of which the complete state can be captured.
struct History<State: Equatable> {
    private static var limit: Int { 100 }
    private static var mergeTime: Double { 1 } // Seconds.

    private var undoList: [State] = [], redoList: [State] = []
    /// The latest state that was recorded.
    private(set) var current: State
    private var lastKind: String?, lastTime = 0.0

    init(_ current: State) { self.current = current }

    var canUndo: Bool { !undoList.isEmpty }
    var canRedo: Bool { !redoList.isEmpty }

    mutating func reset(_ now: State) { self = History(now) }

    /// Takes over changes that are not the user's, so that they do not become a step of their own.
    mutating func refresh(_ now: State) { current = now }

    /// Records a change by the user. Changes of the same kind in quick succession, like moving a slider, become one step.
    mutating func record(_ now: State, kind: String? = nil, time: Double = ProcessInfo.processInfo.systemUptime) {
        guard now != current else { return }
        let merge = kind != nil && kind == lastKind && time - lastTime < Self.mergeTime && canUndo
        if !merge { Self.push(&undoList, current) }
        redoList = []
        (current, lastKind, lastTime) = (now, kind, time)
        if merge && undoList.last == now {
            undoList.removeLast() // Back where it started.
            lastKind = nil
        }
    }

    /// Goes one step back and returns the state to restore, or nil when there is none. Redo returns to the present state.
    mutating func undo(_ now: State) -> State? {
        guard let state = undoList.popLast() else { return nil }
        Self.push(&redoList, now)
        (current, lastKind) = (state, nil)
        return state
    }

    mutating func redo(_ now: State) -> State? {
        guard let state = redoList.popLast() else { return nil }
        Self.push(&undoList, now)
        (current, lastKind) = (state, nil)
        return state
    }

    /// Applies something that happened outside the user's own changes to every step.
    mutating func rewrite(_ change: (State) -> State) { (undoList, redoList) = (undoList.map(change), redoList.map(change)) }

    private static func push(_ list: inout [State], _ state: State) {
        list.append(state)
        if list.count > limit { list.removeFirst() }
    }
}

/// Everything in a timeline that undo can bring back. What the app can work out again, like alignment, is left out.
private struct TimelineState: Equatable {
    /// A photo with everything about it that changes when the user makes other choices.
    private struct Photo: Equatable {
        let item: ImageItem, manual: ManualChoice, locked: Bool, accepted: Bool, similarity: Double?, batch: Int
        init(_ i: ImageItem) { (item, manual, locked, accepted, similarity, batch) = (i, i.manual, i.locked, i.accepted, i.similarity, i.batch) }
    }

    private let name: String, settings: TimelapseSettings, sources: [PhotoSource], references: [ImageItem]
    private var batch: Int, photos: [Photo]

    /// What did not change since the previous state is shared with it, to save memory.
    init(_ p: ProjectTimeline, previous: TimelineState? = nil) {
        (name, settings, sources, references, batch) = (p.name, p.settings, p.sources, p.references, p.batch)
        let photos = p.images.map(Photo.init)
        self.photos = previous?.photos == photos ? previous!.photos : photos
    }

    /// Puts the timeline back in this state. Returns whether other photos or reference images are in use now, so that they
    /// have to be compared again.
    func restore(_ p: ProjectTimeline) -> Bool {
        var changed = p.references != references || p.images != photos.map(\.item)
        let present = Set(p.images)
        for photo in photos {
            let i = photo.item
            if i.locked != photo.locked { changed = true }
            (i.manual, i.locked, i.accepted, i.similarity, i.batch) = (photo.manual, photo.locked, photo.accepted, photo.similarity, photo.batch)
            // Its position was relative to other photos than the ones that are here now.
            if !present.contains(i) { (i.alignChecked, i.pose) = (false, nil) }
            if !references.isEmpty && !i.locked && i.similarity == nil { changed = true }
        }
        (p.images, p.references, p.sources, p.batch, p.name, p.settings) = (photos.map(\.item), references, sources, batch, name, settings)
        return changed
    }

    /// Includes photos that the app found by itself, in so far as they belong to the folders of this state.
    func with(_ added: [ImageItem], batch: Int, always: Bool) -> TimelineState {
        let mine = added.filter { i in always || sources.contains { Self.covers($0, i.path) } }
        guard !mine.isEmpty else { return self }
        var new = self
        new.batch = batch
        new.photos += mine.map(Photo.init)
        return new
    }

    private static func covers(_ source: PhotoSource, _ path: String) -> Bool {
        guard source.isFolder else { return source.path == path }
        let folder = source.path.hasSuffix("/") ? source.path : source.path + "/"
        guard path.hasPrefix(folder) else { return false }
        return source.includeSubfolders || !path.dropFirst(folder.count).contains("/")
    }
}

/// Everything in a project that undo can bring back.
struct ProjectState: Equatable {
    private struct Part: Equatable {
        let timeline: ProjectTimeline
        var state: TimelineState
    }

    private let watchFolders: Bool?
    private let name: String, current: ProjectTimeline, automatic: AutomaticSearch?, minimum: Int?
    private var parts: [Part] // The timelines, and then the photos that are in none.

    /// What did not change since the previous state is shared with it, to save memory.
    init(_ p: Project, previous: ProjectState? = nil) {
        watchFolders = p.watchFolders
        (name, current, automatic, minimum) = (p.name, p.current, p.automatic, p.automatic?.minimum)
        parts = p.holders.map { t in Part(timeline: t, state: TimelineState(t, previous: previous?.parts.first { $0.timeline == t }?.state)) }
    }

    /// Showing another timeline is not a change.
    static func == (a: ProjectState, b: ProjectState) -> Bool { a.name == b.name && a.watchFolders == b.watchFolders && a.automatic === b.automatic && a.minimum == b.minimum && a.parts == b.parts }

    /// Puts the project back in this state and shows the timeline that changed. Returns whether photos have to be compared again.
    func restore(_ p: Project) -> Bool {
        let now = ProjectState(p), before = p.current, timelines = parts.map(\.timeline).filter { $0 != automatic?.rest }
        var changed = false
        for part in parts { if part.state.restore(part.timeline) { changed = true } }
        (p.name, p.automatic) = (name, automatic)
        p.watchFolders = watchFolders
        if let minimum, let automatic, minimum != automatic.minimum {
            automatic.minimum = minimum
            automatic.pending = true
        }
        if timelines != p.timelines {
            // Bringing back a timeline shows it; otherwise the project shows what it did then, if that is still there.
            let returned = timelines.first { !p.timelines.contains($0) }
            p.timelines = timelines
            p.current = returned ?? (timelines.contains(before) ? before : current)
        } else if let part = parts.first(where: { part in part.timeline != automatic?.rest && now.parts.first { $0.timeline == part.timeline } != part }) {
            p.current = part.timeline
        }
        return changed
    }

    /// Includes photos that the app found by itself, in so far as they belong to the folders of this state.
    func with(_ placed: [(timeline: ProjectTimeline, images: [ImageItem])]) -> ProjectState {
        var new = self
        for (timeline, images) in placed {
            guard let i = parts.firstIndex(where: { $0.timeline == timeline }) else { continue }
            new.parts[i].state = parts[i].state.with(images, batch: timeline.batch, always: timeline.found)
        }
        return new
    }
}
