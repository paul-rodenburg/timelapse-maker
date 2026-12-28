import CoreServices
import Foundation

/// Reports new photos in the folders of a project, once they have been copied completely.
@MainActor
final class FolderWatcher {
    private let found: () -> Void
    private var stream: FSEventStreamRef?
    private var watched: [PhotoSource] = []
    private var quiet: Timer?

    init(found: @escaping () -> Void) { self.found = found }

    /// Watches exactly these folders from now on.
    func watch(_ sources: [PhotoSource]) {
        let folders = sources.filter(\.isFolder)
        if folders == watched { return }
        stop()
        watched = folders
        guard !folders.isEmpty else { return }
        var context = FSEventStreamContext(version: 0, info: Unmanaged.passUnretained(self).toOpaque(), retain: nil, release: nil, copyDescription: nil)
        let callback: FSEventStreamCallback = { _, info, count, paths, flags, _ in
            let list = Unmanaged<CFArray>.fromOpaque(paths).takeUnretainedValue() as? [String] ?? []
            let events = (0..<count).map { (list.indices.contains($0) ? list[$0] : "", Int(flags[$0])) }
            // The stream delivers on the main queue.
            MainActor.assumeIsolated { Unmanaged<FolderWatcher>.fromOpaque(info!).takeUnretainedValue().changed(events) }
        }
        let options = kFSEventStreamCreateFlagFileEvents | kFSEventStreamCreateFlagUseCFTypes | kFSEventStreamCreateFlagWatchRoot
        guard let stream = FSEventStreamCreate(nil, callback, &context, folders.map(\.path) as CFArray, FSEventStreamEventId(kFSEventStreamEventIdSinceNow), 0.5,
                                               FSEventStreamCreateFlags(options)) else { return }
        FSEventStreamSetDispatchQueue(stream, .main)
        FSEventStreamStart(stream)
        self.stream = stream
    }

    private func changed(_ events: [(path: String, flags: Int)]) {
        let relevant = events.contains { path, flags in
            if flags & (kFSEventStreamEventFlagMustScanSubDirs | kFSEventStreamEventFlagRootChanged) != 0 { return true }
            let removed = flags & kFSEventStreamEventFlagItemRemoved != 0 && !FileManager.default.fileExists(atPath: path)
            // A folder that is moved in as a whole raises a single event, for the folder itself.
            return !removed && (flags & kFSEventStreamEventFlagItemIsDir != 0 || ImageScanner.isImage(path))
        }
        if relevant { restart() }
    }

    /// Waits for a quiet moment. Copying raises events all the time, so a pause means that it is done.
    func restart() {
        guard !watched.isEmpty else { return }
        quiet?.invalidate()
        quiet = Timer.scheduledTimer(withTimeInterval: 3, repeats: false) { [weak self] _ in MainActor.assumeIsolated { self?.found() } }
    }

    func stop() {
        watched = []
        quiet?.invalidate()
        guard let stream else { return }
        FSEventStreamStop(stream)
        FSEventStreamInvalidate(stream)
        FSEventStreamRelease(stream)
        self.stream = nil
    }
}
