import Foundation

/// A project together with its photos in one file, to keep safe or to open on another computer, also with Windows.
enum ProjectBackup {
    struct Result: Sendable { let photos: Int, missing: Int }
    /// What a backup would hold: the photos that can be found, and their size in bytes.
    struct Size: Equatable, Sendable { let photos: Int, bytes: Int64 }
    /// The file is not a backup, or is damaged.
    struct Invalid: Error {}

    static let fileExtension = "timelapse"
    private static let projectEntry = "project.json", photoFolder = "photos/", referenceFolder = "References"

    /// Measures a backup with all photos and one with only those in the timelines. Photos are not compressed further, so this is close.
    @MainActor
    static func measure(_ project: Project) async throws -> (all: Size, selected: Size) {
        let data = try Json.data(project)
        return try await background {
            let all = try copy(data, onlySelected: false), selected = try copy(data, onlySelected: true)
            var sizes: [String: Int64] = [:]
            for item in all.items where sizes[item.path] == nil { sizes[item.path] = ImageScanner.fileInfo(item.path)?.size }
            func total(_ p: Project) -> Size {
                let found = Set(p.items.map(\.path)).compactMap { sizes[$0] }
                return Size(photos: found.count, bytes: found.reduce(0, +))
            }
            return (total(all), total(selected))
        }
    }

    /// A copy, so that the open project can change in the meantime without affecting the backup.
    private static func copy(_ data: Data, onlySelected: Bool) throws -> Project {
        let copy = try JSONDecoder().decode(Project.self, from: data)
        if onlySelected {
            // Nothing is marked as missing in the copy, so photos that cannot be found are still counted when saving.
            for timeline in copy.timelines {
                let selected = Set(timeline.sequence())
                timeline.images.removeAll { !selected.contains($0) }
            }
            copy.automatic?.rest.images = []
        }
        return copy
    }

    /// Writes the backup. Photos that cannot be read are left out of it, and counted. Photos that are not in a timeline
    /// can be left out; reference images always come along.
    @MainActor
    static func save(_ project: Project, to target: URL, onlySelected: Bool = false, progress: Progress? = nil, token: Token = Token()) async throws -> Result {
        let data = try Json.data(project)
        return try await background { try write(copy(data, onlySelected: onlySelected), to: target, progress: progress, token: token) }
    }

    private static func write(_ copy: Project, to target: URL, progress: Progress?, token: Token) throws -> Result {
        let photos = grouped(copy.items)
        var names = Set<String>(), missing = Set<String>()
        let temporary = target.deletingLastPathComponent().appending(path: "\(target.lastPathComponent).\(UUID().uuidString).partial")
        defer { try? FileManager.default.removeItem(at: temporary) }
        let zip = try ZipWriter(temporary)
        for (done, same) in photos.enumerated() {
            try token.check()
            let source = same[0].path
            if let input = FileHandle(forReadingAtPath: source) {
                defer { try? input.close() }
                let name = uniqueName(windowsName((source as NSString).lastPathComponent)) { names.contains($0.lowercased()) }
                names.insert(name.lowercased())
                try zip.add(photoFolder + name, copying: input, token: token)
                for item in same { item.path = name }
            } else if FileManager.default.fileExists(atPath: source) {
                throw CocoaError(.fileReadNoPermission, userInfo: [NSFilePathErrorKey: source])
            } else {
                missing.insert(source)
            }
            progress?(done + 1, photos.count)
        }
        for holder in copy.holders {
            holder.images.removeAll { missing.contains($0.path) }
            holder.references.removeAll { missing.contains($0.path) }
            holder.sources = [] // Folders of this computer.
        }
        try zip.add(projectEntry, compressing: Json.data(copy))
        try zip.finish()
        try token.check()
        try replace(target, with: temporary)
        return Result(photos: names.count, missing: missing.count)
    }

    static func replace(_ target: URL, with new: URL) throws {
        guard rename(new.path, target.path) == 0 else { throw NSError(domain: NSPOSIXErrorDomain, code: Int(errno)) }
    }

    /// Photos per path, in order.
    private static func grouped(_ items: [ImageItem]) -> [[ImageItem]] {
        var at: [String: Int] = [:], result: [[ImageItem]] = []
        for item in items {
            if let i = at[item.path] { result[i].append(item) } else { at[item.path] = result.count; result.append([item]) }
        }
        return result
    }

    /// Puts the photos in a new folder inside the given one, and returns the project. It has not been saved.
    static func restore(_ backup: URL, into parent: URL, progress: Progress? = nil, token: Token = Token()) throws -> Project {
        let zip: ZipReader, project: Project
        do {
            zip = try ZipReader(backup)
            let saved = try JSONDecoder().decode(Project.self, from: zip.data(projectEntry))
            project = Project(copying: saved, created: saved.created) // The original may still be on this computer.
        } catch is ZipReader.Damaged { throw Invalid() } catch is DecodingError { throw Invalid() }

        let files = FileManager.default
        let name = uniqueName(windowsName(project.name.isEmpty ? "Timelapse" : project.name)) { files.fileExists(atPath: parent.appending(path: $0).path) }
        let folder = parent.appending(path: name, directoryHint: .isDirectory)
        try files.createDirectory(at: folder, withIntermediateDirectories: false)
        do {
            // New photos in a folder are added to its timeline, so with several of them each needs its own.
            var home: [ImageItem: URL] = [:], names = Set([referenceFolder.lowercased()] + project.items.map { $0.path.lowercased() })
            for holder in project.holders {
                var place = folder
                holder.sources = []
                if project.holders.count > 1 && !holder.found && holder !== project.automatic?.rest {
                    let name = uniqueName(windowsName(project.title(holder))) { names.contains($0.lowercased()) }
                    names.insert(name.lowercased())
                    place = folder.appending(path: name, directoryHint: .isDirectory)
                    holder.sources = [PhotoSource(path: place.path, isFolder: true, includeSubfolders: false)]
                    try files.createDirectory(at: place, withIntermediateDirectories: true)
                } else if holder === project.automatic?.rest || project.holders.count == 1 {
                    holder.sources = [PhotoSource(path: folder.path, isFolder: true, includeSubfolders: false)]
                }
                for image in holder.images { home[image] = place }
            }
            let photos = grouped(project.items)
            for (done, same) in photos.enumerated() {
                // The names come from a file that anyone can make, so none may lead outside the folder.
                let photo = same[0], name = photo.path
                guard !name.contains(where: { "/\\:\0".contains($0) }), !name.hasPrefix("."), ImageScanner.isImage(name) || name.lowercased().hasSuffix(".jxr"),
                      zip.contains(photoFolder + name) else { throw Invalid() }
                // Apart from the others, or the app would find it later and add it to the timelapse as a new photo.
                var place = folder.appending(path: referenceFolder, directoryHint: .isDirectory)
                if let first = same.lazy.compactMap({ home[$0] }).first { place = first } else {
                    try files.createDirectory(at: place, withIntermediateDirectories: true)
                }
                let target = place.appending(path: name, directoryHint: .notDirectory)
                guard !files.fileExists(atPath: target.path), files.createFile(atPath: target.path, contents: nil) else { throw Invalid() }
                let output = try FileHandle(forWritingTo: target)
                do {
                    defer { try? output.close() }
                    try zip.extract(photoFolder + name, token: token) { try output.write(contentsOf: $0) }
                } catch is ZipReader.Damaged { throw Invalid() }
                // Not every disk can store every date.
                try? files.setAttributes([.creationDate: photo.fileCreated, .modificationDate: photo.fileModified], ofItemAtPath: target.path)
                for item in same { item.path = target.path }
                progress?(done + 1, photos.count)
            }
            if photos.isEmpty { for holder in project.holders { holder.sources = [] } }
            return project
        } catch {
            try? files.removeItem(at: folder) // Made above, so it holds only what this restore put there.
            throw error
        }
    }

    /// A name that Windows accepts too.
    static func windowsName(_ name: String) -> String {
        let safe = String(name.precomposedStringWithCanonicalMapping.map { c in c.asciiValue.map { $0 < 32 } == true || "<>:\"/\\|?*".contains(c) ? "_" : c })
        let trimmed = safe.trimmingCharacters(in: CharacterSet(charactersIn: " ."))
        let reserved = trimmed.split(separator: ".").first.map { $0.lowercased().wholeMatch(of: /con|prn|aux|nul|com\d|lpt\d/) != nil } ?? false
        return trimmed.isEmpty ? "Timelapse" : reserved ? "_" + trimmed : trimmed
    }

    private static func uniqueName(_ name: String, taken: (String) -> Bool) -> String {
        let base = (name as NSString).deletingPathExtension, ext = (name as NSString).pathExtension
        var result = name, n = 2
        while taken(result) { result = ext.isEmpty ? "\(base) (\(n))" : "\(base) (\(n)).\(ext)"; n += 1 }
        return result
    }
}
