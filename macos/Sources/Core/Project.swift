import Foundation

/// A folder or single photo that was added to a project.
struct PhotoSource: Codable, Equatable, Sendable {
    var path: String, isFolder: Bool, includeSubfolders: Bool
    enum CodingKeys: String, CodingKey { case path = "Path", isFolder = "IsFolder", includeSubfolders = "IncludeSubfolders" }
}

/// `replaced` counts the DNG photos in the project that made way for the JPEG of the same photo.
struct AddResult { var added: [ImageItem] = [], unreadable = 0, unavailable: [String] = [], replaced = 0 }

/// A saved timelapse: its photos, reference images and settings. Photos that have been compared get locked as soon as
/// newer ones arrive, so that adding photos never changes what was selected before.
final class Project: Codable, @unchecked Sendable {
    let id: UUID
    var name = ""
    let created: Date
    var modified = Date()
    var batch = 0
    var sources: [PhotoSource] = []
    var images: [ImageItem] = []
    var references: [ImageItem] = []
    var settings = TimelapseSettings()

    init(name: String = "", settings: TimelapseSettings = .init()) { (id, created, self.name, self.settings) = (UUID(), Date(), name, settings) }

    /// A project from a backup gets a new identity: the original may still be on this computer.
    init(restoring p: Project) {
        (id, created, name, batch, images, references, settings) = (UUID(), p.created, p.name, p.batch, p.images, p.references, p.settings)
    }

    private enum Key: String, CodingKey {
        case id = "Id", name = "Name", created = "Created", modified = "Modified", batch = "Batch", sources = "Sources", images = "Images"
        case references = "References", settings = "Settings"
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: Key.self)
        id = try c.decode(UUID.self, forKey: .id)
        name = try c.decodeIfPresent(String.self, forKey: .name) ?? ""
        created = try c.decodeIfPresent(NetDate.self, forKey: .created)?.date ?? Date()
        modified = try c.decodeIfPresent(NetDate.self, forKey: .modified)?.date ?? Date()
        batch = try c.decodeIfPresent(Int.self, forKey: .batch) ?? 0
        sources = try c.decode([PhotoSource].self, forKey: .sources)
        images = try c.decode([ImageItem].self, forKey: .images)
        references = try c.decode([ImageItem].self, forKey: .references)
        settings = try c.decode(TimelapseSettings.self, forKey: .settings)
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: Key.self)
        try c.encode(id, forKey: .id)
        try c.encode(name, forKey: .name)
        try c.encode(NetDate(created), forKey: .created)
        try c.encode(NetDate(modified), forKey: .modified)
        try c.encode(batch, forKey: .batch)
        try c.encode(sources, forKey: .sources)
        try c.encode(images, forKey: .images)
        try c.encode(references, forKey: .references)
        try c.encode(settings, forKey: .settings)
    }

    var hasReferences: Bool { !references.isEmpty }
    var lockedCount: Int { images.count { $0.locked } }

    func sequence() -> [ImageItem] { SequenceBuilder.build(images, settings, filter: hasReferences) }

    /// Photos that are left out because of their score or because the user removed them, best score first.
    func rejected() -> [ImageItem] {
        images.filter { !$0.missing && !SequenceBuilder.accepts($0, settings, filter: hasReferences) }.sorted { ($0.similarity ?? 0) > ($1.similarity ?? 0) }
    }

    /// A photo is new when it came with the latest of several imports.
    func isNew(_ image: ImageItem) -> Bool { batch > 1 && image.batch == batch }

    /// Adds photos and folders. Photos that are already in the project are not read again.
    @MainActor
    func add(_ added: [PhotoSource], progress: Progress? = nil, token: Token = Token()) async throws -> AddResult {
        let known = Set(images.map(\.path))
        let normal = Set(images.filter { !$0.missing && !ImageLoader.isRaw($0.path) }.map { Self.shotPath($0.path) })
        let (read, unavailable) = try await background { () -> ((images: [ImageItem], unreadable: Int), [String]) in
            var found = Set<String>(), files: [String] = [], unavailable: [String] = []
            for source in added {
                var list = [source.path]
                if source.isFolder {
                    do { list = try ImageScanner.list(source.path, recursive: source.includeSubfolders, token: token) } catch {
                        try token.check()
                        unavailable.append(source.path)
                        continue
                    }
                }
                for path in list where !known.contains(path) && found.insert(path).inserted { files.append(path) }
            }
            files.removeAll { ImageLoader.isRaw($0) && normal.contains(Self.shotPath($0)) } // No need to read these.
            return (try ImageScanner.readAll(files, progress: progress, token: token), unavailable)
        }
        try token.check()
        // Nothing in the project changes before this point, so cancelling leaves it as it was.
        for source in added where !unavailable.contains(source.path) {
            sources.removeAll { $0.path == source.path }
            sources.append(source)
        }
        var fresh = read.images
        let replaced = preferNormalPhotos(&fresh)
        if !fresh.isEmpty {
            lock()
            batch += 1
            for image in fresh { image.batch = batch }
            images += fresh
        }
        // Photos that took the place of a DNG are new to the project too, but keep what was decided about the DNG.
        return AddResult(added: fresh, unreadable: read.unreadable, unavailable: unavailable, replaced: replaced)
    }

    /// The path without extension, the same for the DNG and JPEG of one photo.
    private static func shotPath(_ path: String) -> String { (path as NSString).deletingPathExtension.lowercased() }

    private struct Shot: Hashable {
        let name: String, taken: Date
        init?(_ i: ImageItem) {
            guard let date = i.dateTaken else { return nil }
            (name, taken) = ((i.name as NSString).deletingPathExtension.lowercased(), date)
        }
    }

    /// Cameras often save a photo both as DNG and as JPEG. The JPEG already has the colors the camera intended, so it
    /// always wins, also when the DNG came first. A JPEG that cannot be read is not in the lists, so its DNG stays.
    /// Returns the number of DNG photos that were in the project and made way.
    private func preferNormalPhotos(_ added: inout [ImageItem]) -> Int {
        var byPath: [String: ImageItem] = [:], byShot: [Shot: ImageItem] = [:]
        for image in images.filter({ !$0.missing }) + added where !ImageLoader.isRaw(image.path) {
            let path = Self.shotPath(image.path)
            if byPath[path] == nil { byPath[path] = image }
            if let shot = Shot(image), byShot[shot] == nil { byShot[shot] = image }
        }
        // Next to each other the name is enough. In separate folders the time must be the same too, as cameras reuse names.
        func normal(_ i: ImageItem) -> ImageItem? {
            ImageLoader.isRaw(i.path) ? byPath[Self.shotPath(i.path)] ?? Shot(i).flatMap { byShot[$0] } : nil
        }
        added.removeAll { normal($0) != nil }
        var replaced = 0
        for n in images.indices.reversed() {
            let raw = images[n]
            guard let image = normal(raw) else { continue }
            replaced += 1
            if image.manual == .none { image.manual = raw.manual }
            if let i = added.firstIndex(of: image) {
                added.remove(at: i)
                // It is the same photo, so what was decided about it stays.
                (image.batch, image.similarity, image.accepted, image.locked) = (raw.batch, raw.similarity, raw.accepted, raw.locked)
                images[n] = image
            } else { images.remove(at: n) }
        }
        return replaced
    }

    /// Looks for photos that have appeared in the folders of this project since the last time.
    @MainActor
    func checkForNew(progress: Progress? = nil, token: Token = Token()) async throws -> AddResult {
        try await add(sources.filter(\.isFolder), progress: progress, token: token)
    }

    /// Compares the photos that are not locked with the reference images. Returns how many fingerprints had to be computed.
    @MainActor @discardableResult
    func compare(progress: Progress? = nil, token: Token = Token()) async throws -> Int {
        let open = images.filter { !$0.locked }
        guard hasReferences else {
            for image in open { image.similarity = nil }
            return 0
        }
        // A reference is often one of the photos as well; share the work.
        let known = Dictionary((images + references).compactMap { i in i.features.map { (i.path, $0) } }, uniquingKeysWith: { a, _ in a })
        let needed = references + open.filter { !$0.missing }
        for item in needed where item.features == nil { item.features = known[item.path] }
        var seen = Set<String>()
        let paths = needed.filter { $0.features == nil && seen.insert($0.path).inserted }.map(\.path)
        let computed = try await background { try SimilarityScorer.features(paths, progress: progress, token: token) }
        try token.check()
        let byPath = Dictionary(uniqueKeysWithValues: zip(paths, computed))
        for item in needed where item.features == nil { item.features = byPath[item.path] ?? nil }
        scoreOpen()
        return paths.count
    }

    /// Scores photos that are not locked again, for example after another match mode was chosen.
    func scoreOpen() { SimilarityScorer.score(images.filter { !$0.locked }, references, settings.matchMode, useLocation: settings.useLocation) }

    /// Makes the current selection final for every photo that has been compared.
    func lock() {
        guard hasReferences else { return } // Without references nothing has been selected yet.
        for image in images where !image.locked {
            guard let similarity = image.similarity else { continue }
            image.accepted = similarity * 100 >= settings.similarityThreshold
            image.locked = true
        }
    }

    /// Releases all photos so that they are judged again. Choices the user made by hand remain. Fingerprints are kept
    /// unless the file has changed.
    @MainActor
    func unlock() async {
        let all = images + references
        let fresh = (try? await background { () -> [ObjectIdentifier: ImageItem] in
            var fresh: [ObjectIdentifier: ImageItem] = [:]
            for i in all {
                guard let info = ImageScanner.fileInfo(i.path), info.size != i.fileSize || abs(info.modified.timeIntervalSince(i.fileModified)) > 0.001 else { continue }
                fresh[ObjectIdentifier(i)] = ImageScanner.read(i.path)
            }
            return fresh
        }) ?? [:]
        func renew(_ i: ImageItem) -> ImageItem {
            guard let new = fresh[ObjectIdentifier(i)] else { return i }
            (new.manual, new.batch) = (i.manual, i.batch)
            return new
        }
        images = images.map(renew)
        references = references.map(renew)
        for image in images { image.locked = false }
    }

    /// Finds missing photos in another folder, by name and size, for example after they were moved.
    /// Returns the number of photos and reference images that were found.
    @MainActor
    func relink(_ folder: String) async throws -> Int {
        await refreshMissing()
        let missing = Array(Set(images + references)).filter(\.missing)
        guard !missing.isEmpty else { return 0 }
        let taken = Set(images.filter { !$0.missing }.map(\.path)), sources = sources
        let (found, moved) = try await background { () -> ([(ImageItem, String)], [String: String]) in
            let byName = Dictionary(grouping: try ImageScanner.list(folder, recursive: true)) { ($0 as NSString).lastPathComponent.lowercased() }
            var used = taken, found: [(ImageItem, String)] = []
            // The same photo can be both in the timelapse and a reference.
            for (path, same) in Dictionary(grouping: missing, by: \.path) {
                let candidates = (byName[(path as NSString).lastPathComponent.lowercased()] ?? []).filter {
                    !used.contains($0) && ImageScanner.fileInfo($0)?.size == same[0].fileSize
                }
                // Cameras reuse names, so prefer the file whose folders are the same as before.
                guard let match = candidates.max(by: { Self.sharedEnd($0, path) < Self.sharedEnd($1, path) }) else { continue }
                used.insert(match)
                found += same.map { ($0, match) }
            }
            var moved: [String: String] = [:]
            for source in sources where source.isFolder && !ImageScanner.isFolder(source.path) {
                // Everything after the source folder is the same in both places, so the rest is its new location.
                let root = source.path.hasSuffix("/") ? source.path : source.path + "/"
                var votes: [String: Int] = [:]
                for (item, now) in found where item.path.hasPrefix(root) {
                    let tail = "/" + item.path.dropFirst(root.count)
                    if now.hasSuffix(tail) { votes[String(now.dropLast(tail.count)), default: 0] += 1 }
                }
                moved[source.path] = votes.max { $0.value < $1.value }?.key
            }
            return (found, moved)
        }
        for (item, path) in found { (item.path, item.missing) = (path, false) }
        for (old, new) in moved {
            guard let i = self.sources.firstIndex(where: { $0.path == old }) else { continue }
            if self.sources.contains(where: { $0.path == new }) { self.sources.remove(at: i) } else { self.sources[i].path = new }
        }
        // Photos that were added one by one.
        self.sources.removeAll { !$0.isFolder && !FileManager.default.fileExists(atPath: $0.path) }
        return found.count
    }

    private static func sharedEnd(_ a: String, _ b: String) -> Int { zip(a.lowercased().reversed(), b.lowercased().reversed()).prefix { $0 == $1 }.count }

    @MainActor
    func refreshMissing() async {
        let all = images + references, paths = all.map(\.path)
        guard let missing = try? await background({ paths.map { !FileManager.default.fileExists(atPath: $0) } }) else { return }
        for (item, gone) in zip(all, missing) { item.missing = gone }
    }
}

/// What the list of projects shows.
struct ProjectSummary: Codable, Identifiable, Equatable, Sendable {
    let id: UUID
    var name: String, modified: Date, selected: Int, total: Int, cover: String?, from: Date?, to: Date?

    init(_ p: Project) {
        let sequence = p.sequence(), dates = sequence.map { $0.date(p.settings.dateSource) }
        (id, name, modified, selected, total) = (p.id, p.name, p.modified, sequence.count, p.images.count)
        cover = (sequence.last ?? p.images.last)?.path
        (from, to) = (dates.min(), dates.max())
    }

    private enum Key: String, CodingKey {
        case id = "Id", name = "Name", modified = "Modified", selected = "Selected", total = "Total", cover = "Cover", from = "From", to = "To"
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: Key.self)
        id = try c.decode(UUID.self, forKey: .id)
        name = try c.decode(String.self, forKey: .name)
        modified = try c.decode(NetDate.self, forKey: .modified).date
        selected = try c.decode(Int.self, forKey: .selected)
        total = try c.decode(Int.self, forKey: .total)
        cover = try c.decodeIfPresent(String.self, forKey: .cover)
        from = try c.decodeIfPresent(NetDate.self, forKey: .from)?.date
        to = try c.decodeIfPresent(NetDate.self, forKey: .to)?.date
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: Key.self)
        try c.encode(id, forKey: .id)
        try c.encode(name, forKey: .name)
        try c.encode(NetDate(modified), forKey: .modified)
        try c.encode(selected, forKey: .selected)
        try c.encode(total, forKey: .total)
        try c.encodeIfPresent(cover, forKey: .cover)
        try c.encodeIfPresent(from.map { NetDate($0) }, forKey: .from)
        try c.encodeIfPresent(to.map { NetDate($0) }, forKey: .to)
    }
}

/// Stores each project in its own folder: a readable project.json and the fingerprints next to it.
struct ProjectStore: Sendable {
    private static let projectFile = "project.json", fingerprintFile = "fingerprints.bin", summaryFile = "summary.json"
    private static let magic: Int32 = 0x504C_5446 // "FTLP"

    let root: URL

    func folder(_ id: UUID) -> URL { root.appending(path: id.uuidString.replacingOccurrences(of: "-", with: "").lowercased(), directoryHint: .isDirectory) }

    /// Lists all projects, most recently used first. Damaged ones are counted, not deleted.
    func list() -> (projects: [ProjectSummary], damaged: Int) {
        var list: [ProjectSummary] = [], damaged = 0
        for entry in (try? FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)) ?? [] {
            guard let id = Self.id(entry.lastPathComponent), FileManager.default.fileExists(atPath: entry.appending(path: Self.projectFile).path) else { continue }
            if let data = try? Data(contentsOf: entry.appending(path: Self.summaryFile)), let summary = try? JSONDecoder().decode(ProjectSummary.self, from: data), summary.id == id {
                list.append(summary)
            } else if let project = try? read(id) { list.append(ProjectSummary(project)) } else { damaged += 1 }
        }
        return (list.sorted { $0.modified > $1.modified }, damaged)
    }

    private static func id(_ name: String) -> UUID? {
        guard name.count == 32 else { return nil }
        var text = name
        for at in [20, 16, 12, 8] { text.insert("-", at: text.index(text.startIndex, offsetBy: at)) }
        return UUID(uuidString: text)
    }

    /// Opens a project. Its selection is locked from then on.
    func load(_ id: UUID) throws -> Project {
        let project = try read(id)
        readFingerprints(project)
        project.lock()
        return project
    }

    private func read(_ id: UUID) throws -> Project {
        let project = try JSONDecoder().decode(Project.self, from: Data(contentsOf: folder(id).appending(path: Self.projectFile)))
        guard project.id == id else { throw AppError("Another project.") }
        return project
    }

    /// Pass false when no fingerprint was added, to skip the largest file.
    func save(_ project: Project, fingerprints: Bool = true) throws {
        let folder = folder(project.id)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        project.modified = Date()
        // Fingerprints first: project.json must never promise more than there is.
        if fingerprints { try Self.fingerprints(project).write(to: folder.appending(path: Self.fingerprintFile), options: .atomic) }
        try Json.data(project).write(to: folder.appending(path: Self.projectFile), options: .atomic)
        try Json.data(ProjectSummary(project)).write(to: folder.appending(path: Self.summaryFile), options: .atomic)
    }

    /// Saves a copy that is independent of the original; both use the same photo files. Returns the identity of the copy.
    func duplicate(_ id: UUID, name: String) throws -> UUID {
        let original = try read(id), copy = Project(name: name, settings: original.settings)
        readFingerprints(original)
        (copy.batch, copy.sources, copy.images, copy.references) = (original.batch, original.sources, original.images, original.references)
        try save(copy)
        return copy.id
    }

    /// The name with the next free number, so a copy of "Garden" or "Garden (2)" becomes "Garden (3)".
    static func duplicateName(_ name: String, used: [String]) -> String {
        let taken = Set(used.map { $0.lowercased() })
        // Up to three digits, because "(2024)" is more likely a year than a copy.
        let match = name.wholeMatch(of: /(.+) \(([1-9][0-9]{0,2})\)/)
        let start = match.map { String($0.1) } ?? name
        var n = match.flatMap { Int($0.2) }.map { $0 + 1 } ?? 2
        while taken.contains("\(start) (\(n))".lowercased()) { n += 1 }
        return "\(start) (\(n))"
    }

    func delete(_ id: UUID) throws {
        // Only the project's own files: never anything a user may have put next to them.
        let folder = folder(id), files = FileManager.default
        for name in [Self.projectFile, Self.summaryFile, Self.fingerprintFile] {
            let file = folder.appending(path: name)
            if files.fileExists(atPath: file.path) { try files.removeItem(at: file) }
        }
        if try files.contentsOfDirectory(atPath: folder.path).isEmpty { try files.removeItem(at: folder) }
    }

    private static func fingerprints(_ project: Project) -> Data {
        var seen = Set<String>()
        let items = (project.images + project.references).filter { $0.features != nil && seen.insert($0.path).inserted }
        var data = Data(capacity: items.count * (ImageFeatures.byteCount + 100) + 12)
        for value in [magic, ImageFeatures.formatVersion, Int32(items.count)] { withUnsafeBytes(of: value.littleEndian) { data.append(contentsOf: $0) } }
        for item in items {
            let path = Array(item.path.utf8)
            var length = path.count // Seven bits at a time, as .NET writes text.
            while length >= 0x80 { data.append(UInt8(length & 0x7F | 0x80)); length >>= 7 }
            data.append(UInt8(length))
            data.append(contentsOf: path)
            data.append(item.features!.data)
        }
        return data
    }

    /// Fingerprints that cannot be read are computed again when needed.
    private func readFingerprints(_ project: Project) {
        guard let data = try? Data(contentsOf: folder(project.id).appending(path: Self.fingerprintFile), options: .mappedIfSafe), data.count >= 12 else { return }
        func int(_ at: Int) -> Int32 { data[at..<at + 4].reversed().reduce(0) { $0 << 8 | Int32(bitPattern: UInt32($1)) } }
        guard int(0) == Self.magic, int(4) == ImageFeatures.formatVersion else { return }
        let items = Dictionary(grouping: project.images + project.references, by: \.path)
        var at = 12
        for _ in 0..<max(0, int(8)) {
            var length = 0, shift = 0
            while at < data.count, shift < 28 {
                let byte = Int(data[at])
                at += 1
                length |= (byte & 0x7F) << shift
                shift += 7
                if byte < 0x80 { break }
            }
            guard at + length + ImageFeatures.byteCount <= data.count else { return }
            let path = String(decoding: data[at..<at + length], as: UTF8.self)
            at += length
            if let same = items[path] {
                let features = ImageFeatures(data: data.subdata(in: at..<at + ImageFeatures.byteCount))
                for item in same { item.features = features }
            }
            at += ImageFeatures.byteCount
        }
    }
}
