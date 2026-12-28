import CoreImage
import CoreImage.CIFilterBuiltins
import Metal

/// A photo to draw, with how to align it.
struct Picture {
    var image: CIImage?, pose: AlignPose?
    init(_ image: CIImage? = nil, _ pose: AlignPose? = nil) { (self.image, self.pose) = (image, pose) }
}

/// Draws one timelapse frame. Used for both preview and export, so what you see is what you get. Keeps the last text,
/// which stays the same for many frames; use one renderer per thread.
final class FrameRenderer {
    static let device = MTLCreateSystemDefaultDevice()
    /// Mixes colors as they are stored, not as light, like the Windows app and nearly every other video editor.
    static let context: CIContext = {
        let options: [CIContextOption: Any] = [.workingColorSpace: CGColorSpace.srgb, .outputColorSpace: CGColorSpace.srgb, .cacheIntermediates: false]
        return device.map { CIContext(mtlDevice: $0, options: options) } ?? CIContext(options: options)
    }()

    private struct StampKey: Equatable { let frame: CGSize, picture: CGRect, style: StampStyle, text: String }
    private var stamp: (key: StampKey, image: CIImage)?

    /// The picture in frame coordinates, for a CIContext: measured from the bottom left. `size` may be smaller than that of
    /// the video, as everything is relative to it.
    func draw(_ size: CGSize, _ s: TimelapseSettings, _ current: Picture, next: Picture = Picture(), blend: Double = 0, text: String? = nil,
              progress: (track: ProgressTrack, value: Double)? = nil) -> CIImage {
        var result = Self.photo(size, s, current)
        if next.image != nil && blend > 0 {
            let mix = CIFilter.dissolveTransition()
            (mix.inputImage, mix.targetImage, mix.time) = (result, Self.photo(size, s, next), Float(blend))
            result = mix.outputImage ?? result
        }
        if s.showDate, let text, !text.allSatisfy(\.isWhitespace) {
            let shown = blend >= 0.5 && next.image != nil ? next.image : current.image
            let key = StampKey(frame: size, picture: Self.pictureArea(size, s, shown?.extent.size), style: s.stamp, text: text)
            if stamp?.key != key {
                let new = Stamp(frame: size, picture: key.picture, style: s.stamp, text: text)
                stamp = Self.overlay(size, new.area, new.draw).map { (key, $0) }
            }
            if let stamp { result = stamp.image.composited(over: result) }
        }
        if let progress, let bar = Self.overlay(size, progress.track.area(size), { progress.track.draw($0, size, progress.value) }) { result = bar.composited(over: result) }
        return result.cropped(to: CGRect(origin: .zero, size: size))
    }

    /// A drawing on a part of the frame. The y axis points down while drawing.
    private static func overlay(_ size: CGSize, _ part: CGRect, _ draw: (CGContext) -> Void) -> CIImage? {
        let area = part.integral.intersection(CGRect(origin: .zero, size: size))
        guard !area.isEmpty, let c = CGContext(data: nil, width: Int(area.width), height: Int(area.height), bitsPerComponent: 8, bytesPerRow: 0, space: .srgb,
                                               bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue) else { return nil }
        c.translateBy(x: -area.minX, y: area.maxY)
        c.scaleBy(x: 1, y: -1)
        c.setAllowsFontSmoothing(false)
        draw(c)
        return c.makeImage().map { CIImage(cgImage: $0).transformed(by: CGAffineTransform(translationX: area.minX, y: size.height - area.maxY)) }
    }

    private static func photo(_ size: CGSize, _ s: TimelapseSettings, _ picture: Picture) -> CIImage {
        let frame = CGRect(origin: .zero, size: size), gray: CGFloat = [0, 1, 64 / 255][s.background.rawValue]
        var result = CIImage(color: CIColor(red: gray, green: gray, blue: gray, colorSpace: .srgb)!).cropped(to: frame)
        guard let image = picture.image else { return result }
        let source = image.extent.size

        if s.fitMode == .blurredBackground {
            result = place(blurred(image), source, in: frame, size).composited(over: result)
            result = CIImage(color: CIColor(red: 0, green: 0, blue: 0, alpha: 90 / 255)).cropped(to: frame).composited(over: result)
        }
        let area = pictureArea(size, s, source)
        guard s.autoAlign, let pose = picture.pose else { return place(image, source, in: area, size).composited(over: result) }

        let fit = max(area.width / source.width, area.height / source.height) // Equal unless edges are cropped.
        let unit = max(source.width, source.height) * fit, zoom = s.alignZoom / 100, re = pose.re * zoom * fit, im = pose.im * zoom * fit
        if s.alignEdges == .blur { result = place(blurred(image), source, in: area, size).composited(over: result) }
        let move = CGAffineTransform(translationX: -source.width / 2, y: -source.height / 2)
            .concatenating(CGAffineTransform(a: re, b: im, c: -im, d: re, tx: area.midX + pose.x * zoom * unit, ty: area.midY + pose.y * zoom * unit))
        return upright(image, move, source, size).cropped(to: flipped(area, size)).composited(over: result)
    }

    /// Fills the area with the image, cutting off what sticks out.
    private static func place(_ image: CIImage, _ source: CGSize, in area: CGRect, _ frame: CGSize) -> CIImage {
        let scale = max(area.width / source.width, area.height / source.height)
        let move = CGAffineTransform(a: scale, b: 0, c: 0, d: scale, tx: area.midX - source.width / 2 * scale, ty: area.midY - source.height / 2 * scale)
        // Repeating the outer pixels keeps the edges sharp.
        return upright(image.clampedToExtent(), move, source, frame).cropped(to: flipped(area, frame))
    }

    /// Applies a transform between coordinates that are measured from the top left.
    private static func upright(_ image: CIImage, _ move: CGAffineTransform, _ source: CGSize, _ frame: CGSize) -> CIImage {
        let all = CGAffineTransform(a: 1, b: 0, c: 0, d: -1, tx: 0, ty: source.height).concatenating(move)
            .concatenating(CGAffineTransform(a: 1, b: 0, c: 0, d: -1, tx: 0, ty: frame.height))
        if all.isIdentity { return image }
        return image.transformed(by: all, highQualityDownsample: abs(all.a * all.d - all.b * all.c) < 0.9)
    }

    private static func flipped(_ r: CGRect, _ frame: CGSize) -> CGRect {
        // Whole pixels, as a crop cannot cut one in half.
        let x0 = r.minX.rounded(), x1 = r.maxX.rounded(), y0 = (frame.height - r.maxY).rounded(), y1 = (frame.height - r.minY).rounded()
        return CGRect(x: x0, y: y0, width: max(1, x1 - x0), height: max(1, y1 - y0))
    }

    /// Blurs a small version of the photo, which looks the same and is much faster.
    private static func blurred(_ image: CIImage) -> CIImage {
        let longest = max(image.extent.width, image.extent.height), radius = min(max(longest * 0.02, 1), 100), small = min(1, 4 / radius)
        return image.clampedToExtent().transformed(by: CGAffineTransform(scaleX: small, y: small), highQualityDownsample: true)
            .applyingGaussianBlur(sigma: radius * small).transformed(by: CGAffineTransform(scaleX: 1 / small, y: 1 / small)).cropped(to: image.extent)
    }

    /// The part of the frame covered by the picture itself, without bars or blurred background. Measured from the top left.
    static func pictureArea(_ frame: CGSize, _ s: TimelapseSettings, _ source: CGSize?) -> CGRect {
        guard let source, s.fitMode != .fill else { return CGRect(origin: .zero, size: frame) }
        let scale = min(frame.width / source.width, frame.height / source.height), w = source.width * scale, h = source.height * scale
        return CGRect(x: (frame.width - w) / 2, y: (frame.height - h) / 2, width: w, height: h)
    }
}

/// Decodes images ahead of time and keeps only the requested window in memory.
final class FrameCache: @unchecked Sendable {
    private final class Entry: @unchecked Sendable {
        let token = Token(), loaded = DispatchGroup()
        var image: CIImage?, ready = false
    }

    private let size: CGSize, fit: FitMode, lock = NSLock(), queue = OperationQueue()
    private var entries: [String: Entry] = [:]

    init(_ frame: CGSize, _ s: TimelapseSettings) {
        // Aligned photos are often drawn larger than the frame.
        let detail = s.autoAlign ? 1.2 * s.alignZoom / 100 : 1
        (size, fit) = (CGSize(width: (frame.width * detail).rounded(.up), height: (frame.height * detail).rounded(.up)), s.fitMode)
        queue.maxConcurrentOperationCount = min(max(ProcessInfo.processInfo.activeProcessorCount / 2, 2), 8)
        queue.qualityOfService = .userInitiated
    }

    deinit { for entry in entries.values { entry.token.cancel() } }

    /// Starts loading the given images, most urgent first, and releases all others.
    func setWindow(_ paths: [String]) {
        let wanted = Set(paths)
        lock.withLock {
            for (path, entry) in entries where !wanted.contains(path) { entry.token.cancel(); entries[path] = nil }
            for path in paths where entries[path] == nil {
                let entry = Entry(), (size, fit) = (size, fit)
                entries[path] = entry
                entry.loaded.enter()
                queue.addOperation { [weak self] in
                    let image = entry.token.isCancelled ? nil : autoreleasepool { ImageLoader.load(path, frame: size, fit: fit) }
                    if let self { self.lock.withLock { (entry.image, entry.ready) = (image, true) } }
                    entry.loaded.leave()
                }
            }
        }
    }

    /// Waits for an image of the window. Nil when it cannot be read.
    func get(_ path: String) -> CIImage? {
        guard let entry = lock.withLock({ entries[path] }) else { return nil }
        entry.loaded.wait()
        return lock.withLock { entry.image }
    }

    func isReady(_ path: String) -> Bool { lock.withLock { entries[path]?.ready ?? false } }
    /// The image when it has been loaded successfully.
    func image(_ path: String) -> CIImage? { lock.withLock { entries[path]?.image } }
}
