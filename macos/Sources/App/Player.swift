import MetalKit
import SwiftUI

/// Plays the sequence, using the same timing and drawing code as the export.
@MainActor
final class PreviewPlayer: NSObject, ObservableObject {
    private static let ahead = 10, longEdge = 2560.0

    @Published private(set) var isPlaying = false
    @Published private(set) var time = 0.0
    @Published private(set) var index = 0
    /// A photo that is not in the sequence, shown until the next seek or playback.
    @Published private(set) var inspected: ImageItem?
    /// Called after a new picture is shown, for drawing on top of it.
    var changed: (() -> Void)?

    private(set) var settings = TimelapseSettings()
    private var sequence: [ImageItem] = []
    private var timeline = Timeline(count: 0, TimelapseSettings())
    private var progress: ProgressTrack?
    private var cache: FrameCache?
    private var shown = TimelinePosition()
    private var window = -1
    private var first = Date.distantPast
    private let renderer = FrameRenderer()
    private var link: CADisplayLink?
    private var last: CFTimeInterval = 0
    private var views: [PreviewCanvas] = []

    var duration: Double { timeline.duration }
    var count: Int { sequence.count }

    // ---- Views ----

    /// The newest view shows the picture, so that full screen can borrow the player.
    fileprivate func attach(_ view: PreviewCanvas) {
        views.removeAll { $0 === view }
        views.append(view)
        if cache == nil { resetCache() }
        if isPlaying { startLink() }
        redraw()
    }

    fileprivate func detach(_ view: PreviewCanvas) {
        views.removeAll { $0 === view }
        if views.isEmpty {
            pause()
            cache = nil // Frees the pictures while another page is showing.
            window = -1
        } else if isPlaying { startLink() }
        redraw()
    }

    func redraw() {
        views.last?.needsDisplay = true
        changed?()
    }

    // ---- Changes ----

    /// Replaces the images, staying on the image that is currently shown when it is still included.
    func set(_ images: [ImageItem], settings: TimelapseSettings? = nil) {
        if let settings { self.settings = settings }
        let current = sequence.indices.contains(shown.index) ? sequence[shown.index] : nil
        sequence = images
        first = images.map { $0.date(self.settings.dateSource) }.min() ?? .distantPast
        timeline = Timeline(images, self.settings)
        resetProgress()
        if images.isEmpty { pause() }
        window = -1
        seek(image: current.flatMap(images.firstIndex(of:)) ?? 0)
    }

    /// Applies changed settings, doing only the work they need.
    func apply(_ new: TimelapseSettings) {
        let old = settings
        settings = new
        func differs<T: Equatable>(_ paths: KeyPath<TimelapseSettings, T>...) -> Bool { paths.contains { old[keyPath: $0] != new[keyPath: $0] } }
        if differs(\.dateSource) { first = sequence.map { $0.date(new.dateSource) }.min() ?? .distantPast }
        if differs(\.secondsPerImage, \.transitionSeconds, \.endHoldSeconds, \.longestGap) || differs(\.dateTiming) || differs(\.transition) || differs(\.dateSource) {
            timeline = Timeline(sequence, new)
            resetProgress()
            seek(image: shown.index)
        } else { resetProgress() }
        if differs(\.fitMode) || differs(\.aspectRatio) || differs(\.autoAlign) || differs(\.alignZoom) { resetCache() }
        if differs(\.order) { seek(0) }
        redraw()
    }

    private func resetProgress() {
        progress = settings.showProgress ? ProgressTrack(sequence.map { $0.date(settings.dateSource) }, timeline, settings, locale: L.locale) : nil
    }

    func languageChanged() { resetProgress(); redraw() }

    private func resetCache() {
        guard !views.isEmpty else { cache = nil; return }
        let size = settings.frameSize, scale = Self.longEdge / max(size.width, size.height)
        cache = FrameCache(CGSize(width: size.width * scale, height: size.height * scale), settings)
        window = -1
        if let inspected { inspect(inspected) } else { seek(time) }
    }

    // ---- Playback ----

    func togglePlay() { if isPlaying { pause() } else { play() } }

    func play() {
        guard !isPlaying, !sequence.isEmpty, !views.isEmpty else { return }
        if inspected != nil { seek(time) }
        if time >= duration - 0.01 { seek(0) }
        isPlaying = true
        startLink()
    }

    func pause() {
        guard isPlaying else { return }
        isPlaying = false
        link?.invalidate()
        link = nil
    }

    private func startLink() {
        link?.invalidate()
        last = 0
        link = views.last?.displayLink(target: self, selector: #selector(tick))
        link?.add(to: .main, forMode: .common)
    }

    func step(_ direction: Int) {
        guard !sequence.isEmpty else { return }
        pause()
        seek(image: (shown.index + direction + sequence.count) % sequence.count)
    }

    func seek(image: Int) { seek(timeline.start(of: min(max(image, 0), max(0, sequence.count - 1)))) }

    func seek(_ to: Double) {
        inspected = nil
        time = min(max(to, 0), duration)
        let position = timeline.at(time)
        shown = position
        if index != position.index { index = position.index }
        loadAround(position.index)
        redraw()
        // Draw again once the pictures have arrived, unless the user moved on by then.
        guard let cache, !sequence.isEmpty else { return }
        var paths = [sequence[position.index].path]
        if position.blend > 0 { paths.append(sequence[position.index + 1].path) }
        wait(cache, paths) { [weak self] in if self?.shown == position { self?.redraw() } }
    }

    func inspect(_ image: ImageItem) {
        pause()
        inspected = image
        guard let cache else { return }
        window = -1
        cache.setWindow([image.path])
        redraw()
        wait(cache, [image.path]) { [weak self] in if self?.inspected == image { self?.redraw() } }
    }

    private func wait(_ cache: FrameCache, _ paths: [String], then done: @escaping @MainActor () -> Void) {
        if paths.allSatisfy(cache.isReady) { return }
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            for path in paths { _ = cache.get(path) }
            DispatchQueue.main.async { if cache === self?.cache { done() } }
        }
    }

    @objc private func tick(_ link: CADisplayLink) {
        guard isPlaying, !sequence.isEmpty else { return }
        let elapsed = last == 0 ? 0 : min(link.timestamp - last, 0.25)
        last = link.timestamp
        var next = time + elapsed
        let ended = next >= duration
        if ended { next = settings.loop ? 0 : duration }
        let position = timeline.at(next)
        loadAround(position.index)
        // Wait for slow images instead of skipping them.
        guard isReady(position.index), position.blend == 0 || isReady(position.index + 1) else { return }
        time = next
        if position != shown || progress != nil {
            shown = position
            if index != position.index { index = position.index }
            redraw()
        }
        if ended && !settings.loop { pause() }
    }

    private func isReady(_ index: Int) -> Bool { cache?.isReady(sequence[index].path) == true }

    private func loadAround(_ index: Int) {
        guard let cache, !sequence.isEmpty, index != window else { return }
        window = index
        var list = [index]
        for i in 1...Self.ahead {
            if index + i < sequence.count { list.append(index + i) } else if settings.loop { list.append((index + i) % sequence.count) }
        }
        if index > 0 { list.append(index - 1) }
        if sequence.indices.contains(shown.index) { list.append(shown.index) } // Still on screen until the new image is ready.
        var seen = Set<Int>()
        cache.setWindow(list.filter { seen.insert($0).inserted }.map { sequence[$0].path })
    }

    // ---- Drawing ----

    private func text(_ image: ImageItem) -> String { settings.stamp.text(for: image.date(settings.dateSource), first: first, locale: L.locale) }

    /// What is on screen now: the pictures, and the size and date text of the one that counts.
    private func scene() -> (current: Picture, next: Picture, blend: Double, size: CGSize?, text: String?)? {
        guard let cache else { return nil }
        if let inspected {
            let image = cache.image(inspected.path)
            return (Picture(image), Picture(), 0, image?.extent.size, text(inspected))
        }
        guard sequence.indices.contains(shown.index) else { return nil }
        // Like the export, an unreadable image keeps showing the one before it.
        var index = shown.index, current = cache.image(sequence[index].path)
        if current == nil, isReady(index), index > 0, let before = cache.image(sequence[index - 1].path) { (current, index) = (before, index - 1) }
        let pose = sequence[index].pose, following = shown.index + 1
        let next = shown.blend > 0 ? cache.image(sequence[following].path) : nil
        if next != nil && shown.blend >= 0.5 { index = following }
        return (Picture(current, pose), Picture(next, next == nil ? nil : sequence[following].pose), shown.blend,
                (shown.blend >= 0.5 ? next ?? current : current)?.extent.size, text(sequence[index]))
    }

    /// The date text as it is on screen, in frame units. Only for its measurements.
    func stamp() -> Stamp? {
        guard let scene = scene(), let text = scene.text, !text.allSatisfy(\.isWhitespace) else { return nil }
        let frame = settings.frameSize
        return Stamp(frame: frame, picture: FrameRenderer.pictureArea(frame, settings, scene.size), style: settings.stamp, text: text)
    }

    fileprivate func render(_ size: CGSize) -> CIImage? {
        guard let scene = scene() else { return nil }
        return renderer.draw(size, settings, scene.current, next: scene.next, blend: scene.blend, text: scene.text,
                             progress: inspected == nil ? progress.map { ($0, $0.at(time)) } : nil)
    }
}

/// Shows the frame of a player as large as fits, leaving the rest clear.
final class PreviewCanvas: MTKView, MTKViewDelegate {
    private weak var player: PreviewPlayer?
    private static let queue = FrameRenderer.device?.makeCommandQueue()

    init(_ player: PreviewPlayer) {
        self.player = player
        super.init(frame: .zero, device: FrameRenderer.device)
        delegate = self
        (isPaused, enableSetNeedsDisplay, framebufferOnly) = (true, true, false)
        colorPixelFormat = .bgra8Unorm
        colorspace = .srgb
        clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 0)
        layer?.isOpaque = false
    }

    required init(coder: NSCoder) { fatalError() }
    override var mouseDownCanMoveWindow: Bool { false }
    override func hitTest(_ point: NSPoint) -> NSView? { nil } // Clicks belong to the views around it.

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        if window == nil { player?.detach(self) } else { player?.attach(self) }
    }

    func mtkView(_ view: MTKView, drawableSizeWillChange size: CGSize) { needsDisplay = true }

    /// Where the frame is within an area.
    static func fit(_ frame: CGSize, in area: CGSize) -> CGRect {
        let scale = min(area.width / frame.width, area.height / frame.height), w = frame.width * scale, h = frame.height * scale
        return CGRect(x: (area.width - w) / 2, y: (area.height - h) / 2, width: w, height: h)
    }

    func draw(in view: MTKView) {
        let area = drawableSize
        guard area.width >= 2, area.height >= 2, let player, let drawable = currentDrawable, let buffer = Self.queue?.makeCommandBuffer() else { return }
        let fit = Self.fit(player.settings.frameSize, in: area).integral.intersection(CGRect(origin: .zero, size: area))
        let bounds = CGRect(origin: .zero, size: area)
        var image = CIImage(color: .clear).cropped(to: bounds)
        if let frame = player.render(fit.size) { image = frame.transformed(by: CGAffineTransform(translationX: fit.minX, y: area.height - fit.maxY)).composited(over: image) }
        FrameRenderer.context.render(image, to: drawable.texture, commandBuffer: buffer, bounds: bounds, colorSpace: .srgb)
        buffer.present(drawable)
        buffer.commit()
    }
}

struct PreviewView: NSViewRepresentable {
    let player: PreviewPlayer
    func makeNSView(context: Context) -> PreviewCanvas { PreviewCanvas(player) }
    func updateNSView(_ view: PreviewCanvas, context: Context) {}
}
