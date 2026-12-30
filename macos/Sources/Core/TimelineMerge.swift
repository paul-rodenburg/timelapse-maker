import Foundation

/// The destination stays selected. One checked timeline supplies all settings.
struct TimelineMerge: Identifiable {
    let id = UUID()
    let destination: ProjectTimeline
    var name: String
    private(set) var selected: Set<ProjectTimeline>
    private(set) var settingsSource: ProjectTimeline

    init(_ project: Project, into destination: ProjectTimeline, including others: [ProjectTimeline] = []) {
        self.destination = destination
        settingsSource = destination
        name = project.title(destination)
        selected = Set(others + [destination])
    }

    mutating func select(_ timeline: ProjectTimeline, _ include: Bool) {
        if include { selected.insert(timeline) }
        else if timeline != destination {
            selected.remove(timeline)
            if settingsSource == timeline { settingsSource = destination }
        }
    }

    mutating func copySettings(from timeline: ProjectTimeline) {
        if selected.contains(timeline) { settingsSource = timeline }
    }

    func valid(in project: Project) -> Bool {
        selected.count > 1 && selected.isSubset(of: project.timelines) && !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// Build a separate timeline so undo retains the originals, including their alignment.
    @discardableResult
    func apply(to project: Project) -> Bool {
        guard valid(in: project) else { return false }
        let inputs = [destination] + project.timelines.filter { $0 != destination && selected.contains($0) }
        let merged = ProjectTimeline(name: name.trimmingCharacters(in: .whitespacesAndNewlines), settings: settingsSource.settings)
        merged.found = inputs.contains(where: \.found)
        let filtered = inputs.contains(where: \.hasReferences)
        var photos: [String: ImageItem] = [:], files: [ImageItem] = [], locations: [String: Int] = [:]
        for timeline in inputs {
            for source in timeline.sources {
                if let index = locations[source.path] {
                    if source.includeSubfolders { merged.sources[index] = source }
                } else {
                    locations[source.path] = merged.sources.count
                    merged.sources.append(source)
                }
            }
            for image in timeline.images {
                if let existing = photos[image.path] {
                    // Prefer an explicit choice, with the destination winning ties.
                    if existing.manual == .none { existing.manual = image.manual }
                    if existing.features == nil { existing.features = image.features }
                    continue
                }
                let copy = image.forMerge()
                // An unfiltered timeline's photos shouldn't disappear when the other one has references.
                if filtered && !timeline.hasReferences { (copy.locked, copy.accepted) = (true, true) }
                photos[image.path] = copy
                files.append(copy)
            }
        }
        _ = merged.insert(files) // One batch, with the usual preference for JPEG over DNG.
        var seen = Set<String>()
        for reference in inputs.flatMap(\.references) where seen.insert(reference.path).inserted {
            let item = photos[reference.path] ?? reference.forMerge()
            if item.features == nil { item.features = reference.features }
            merged.references.append(item)
        }
        merged.scoreOpen()
        // Removing a found timeline normally excludes its photos from automatic searches. They still belong here.
        if merged.found { project.automatic?.rest.images.removeAll { photos[$0.path] != nil } }
        project.timelines = project.timelines.compactMap { $0 == destination ? merged : selected.contains($0) ? nil : $0 }
        project.current = merged
        return true
    }
}

private extension ImageItem {
    func forMerge() -> ImageItem {
        let copy = ImageItem(path: path, dateTaken: dateTaken, fileNameDate: fileNameDate, fileCreated: fileCreated,
                             fileModified: fileModified, fileSize: fileSize, location: location)
        (copy.manual, copy.locked, copy.accepted, copy.similarity) = (manual, locked, accepted, similarity)
        (copy.features, copy.missing) = (features, missing)
        return copy
    }
}
