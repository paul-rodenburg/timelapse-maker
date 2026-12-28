import SwiftUI

/// Loads the most recently requested thumbnails first, and remembers a limited number of them so that filtering and
/// sorting do not load everything again.
@MainActor
final class Thumbnails {
    final class Request {
        fileprivate let path: String
        fileprivate var done: ((NSImage) -> Void)?
        fileprivate init(_ path: String, _ done: @escaping (NSImage) -> Void) { (self.path, self.done) = (path, done) }
        @MainActor func cancel() { done = nil }
    }

    static let shared = Thumbnails()
    private static let height = 168.0 // Twice the displayed height, for Retina screens.
    private static let maxCached = 400, maxActive = 6
    private var cache: [String: NSImage] = [:], order: [String] = [], pending: [Request] = [], active = 0

    func cached(_ path: String) -> NSImage? { cache[path] }

    func request(_ path: String, _ done: @escaping (NSImage) -> Void) -> Request {
        let request = Request(path, done)
        pending.append(request)
        run()
        return request
    }

    private func run() {
        while active < Self.maxActive, let next = pending.popLast() {
            guard next.done != nil else { continue }
            if let image = cache[next.path] { next.done?(image); continue }
            active += 1
            let path = next.path, height = Self.height
            Task {
                // When the file disappeared or is damaged, the date and tooltip remain.
                let image = try? await background { () -> CGImage in
                    let full = try ImageLoader.decode(path) { _, h in height / h }
                    let scale = min(1, height / Double(full.height)), w = max(1, Int(Double(full.width) * scale)), h = max(1, Int(Double(full.height) * scale))
                    guard scale < 1, let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: .srgb,
                                                       bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return full }
                    c.interpolationQuality = .high
                    c.draw(full, in: CGRect(x: 0, y: 0, width: w, height: h))
                    return c.makeImage() ?? full
                }
                active -= 1
                if let image {
                    let picture = NSImage(cgImage: image, size: NSSize(width: image.width / 2, height: image.height / 2))
                    if cache.updateValue(picture, forKey: path) == nil { order.append(path) }
                    if order.count > Self.maxCached { cache[order.removeFirst()] = nil }
                    next.done?(picture)
                }
                run()
            }
        }
    }
}

/// A thumbnail that fills its frame.
struct Thumbnail: View {
    let path: String?
    @State private var image: NSImage?
    @State private var request: Thumbnails.Request?

    var body: some View {
        Rectangle().fill(.quaternary)
            .overlay {
                if let image { Image(nsImage: image).resizable().scaledToFill() } else { Image(systemName: "photo").foregroundStyle(.tertiary) }
            }
            .clipped()
            .onAppear(perform: load)
            .onChange(of: path) { image = nil; load() }
            .onDisappear { request?.cancel() }
            .accessibilityHidden(true)
    }

    private func load() {
        request?.cancel()
        guard let path, image == nil else { return }
        if let cached = Thumbnails.shared.cached(path) { image = cached } else { request = Thumbnails.shared.request(path) { image = $0 } }
    }
}
