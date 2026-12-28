import AVFoundation
import CoreImage

/// macOS has no encoder for the chosen codec, resolution and frame rate.
struct EncoderUnavailable: LocalizedError {
    let reason: String
    var errorDescription: String? { reason }
}

/// Everything an export needs, taken when it starts, because the project may change in the meantime.
struct ExportJob: Sendable {
    let paths: [String], dates: [Date], poses: [AlignPose?], settings: TimelapseSettings, locale: Locale, timeline: Timeline

    init(_ images: [ImageItem], _ settings: TimelapseSettings, locale: Locale) {
        (paths, dates, poses) = (images.map(\.path), images.map { $0.date(settings.dateSource) }, images.map(\.pose))
        (self.settings, self.locale, timeline) = (settings, locale, Timeline(images, settings))
    }
}

enum VideoExporter {
    private static let prefetch = 6
    private static let curve: CFString = if #available(macOS 15, *) { kCVImageBufferTransferFunction_sRGB } else { kCVImageBufferTransferFunction_ITU_R_709_2 }

    /// Writes the timelapse to an MP4 file. Returns the number of images that could not be read and were skipped over.
    static func export(_ job: ExportJob, to target: URL, progress: (@Sendable (Double) -> Void)? = nil, token: Token = Token()) throws -> Int {
        guard !job.paths.isEmpty else { throw AppError("There are no images to export.") }
        try token.check()
        // Write next to the target and move at the end, so a failed export never destroys an existing video.
        let partial = target.deletingLastPathComponent().appending(path: "\(target.deletingPathExtension().lastPathComponent).\(UUID().uuidString).partial")
        defer { try? FileManager.default.removeItem(at: partial) }
        let failed = try encode(job, to: partial, progress: progress, token: token)
        try token.check()
        try ProjectBackup.replace(target, with: partial)
        return failed
    }

    private static func encode(_ job: ExportJob, to url: URL, progress: (@Sendable (Double) -> Void)?, token: Token) throws -> Int {
        let s = job.settings, size = s.frameSize, fps = s.fps, frames = job.timeline.frameCount(fps)
        let writer = try AVAssetWriter(outputURL: url, fileType: .mp4)
        writer.shouldOptimizeForNetworkUse = true
        // Photos are sRGB, and are stored without changing their brightness. Players that ignore the exact curve show the same.
        let colors = [AVVideoColorPrimariesKey: AVVideoColorPrimaries_ITU_R_709_2, AVVideoTransferFunctionKey: curve as String,
                      AVVideoYCbCrMatrixKey: AVVideoYCbCrMatrix_ITU_R_709_2]
        var compression: [String: Any] = [AVVideoAverageBitRateKey: s.bitrate, AVVideoExpectedSourceFrameRateKey: fps, AVVideoMaxKeyFrameIntervalDurationKey: 2]
        if s.codec == .h264 { compression[AVVideoProfileLevelKey] = AVVideoProfileLevelH264HighAutoLevel }
        let output: [String: Any] = [AVVideoCodecKey: s.codec == .hevc ? AVVideoCodecType.hevc : .h264, AVVideoWidthKey: Int(size.width), AVVideoHeightKey: Int(size.height),
                                     AVVideoColorPropertiesKey: colors, AVVideoCompressionPropertiesKey: compression]
        guard writer.canApply(outputSettings: output, forMediaType: .video) else { throw EncoderUnavailable(reason: "Unsupported settings.") }
        let input = AVAssetWriterInput(mediaType: .video, outputSettings: output)
        input.expectsMediaDataInRealTime = false
        input.mediaTimeScale = CMTimeScale(fps * 1000)
        let adaptor = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: input, sourcePixelBufferAttributes: [
            kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA, kCVPixelBufferWidthKey as String: Int(size.width),
            kCVPixelBufferHeightKey as String: Int(size.height), kCVPixelBufferMetalCompatibilityKey as String: true, kCVPixelBufferIOSurfacePropertiesKey as String: [String: Any]()
        ])
        guard writer.canAdd(input) else { throw EncoderUnavailable(reason: "Unsupported format.") }
        writer.add(input)
        guard writer.startWriting() else { throw failure(writer) }
        writer.startSession(atSourceTime: .zero)
        let source = FrameSource(job)
        do {
            for frame in 0..<frames {
                try autoreleasepool {
                    while !input.isReadyForMoreMediaData {
                        try token.check()
                        guard writer.status == .writing else { throw failure(writer) }
                        usleep(1000)
                    }
                    try token.check()
                    guard let pool = adaptor.pixelBufferPool else { throw failure(writer) }
                    let pixels = try source.render(Double(frame) / Double(fps), pool)
                    guard adaptor.append(pixels, withPresentationTime: CMTime(value: Int64(frame), timescale: Int32(fps))) else { throw failure(writer) }
                }
                progress?(Double(frame + 1) / Double(frames))
            }
        } catch {
            writer.cancelWriting()
            throw error
        }
        input.markAsFinished()
        writer.endSession(atSourceTime: CMTime(value: Int64(frames), timescale: Int32(fps)))
        let finished = DispatchSemaphore(value: 0)
        writer.finishWriting { finished.signal() }
        finished.wait()
        guard writer.status == .completed else { throw failure(writer) }
        return source.failed.count
    }

    private static func failure(_ writer: AVAssetWriter) -> Error {
        guard let error = writer.error as NSError? else { return AppError("The encoder stopped.") }
        let missing: [AVError.Code] = [.encoderNotFound, .encoderTemporarilyUnavailable, .invalidOutputURLPathExtension, .unsupportedOutputSettings, .invalidVideoComposition]
        if error.domain == AVFoundationErrorDomain, missing.contains(where: { $0.rawValue == error.code }) { return EncoderUnavailable(reason: error.localizedDescription) }
        return error
    }

    /// Renders frames in order, reusing the result while the picture does not change.
    private final class FrameSource {
        private let job: ExportJob, s: TimelapseSettings, cache: FrameCache, renderer = FrameRenderer(), first: Date, track: ProgressTrack?
        private var last: (position: TimelinePosition, progress: Double, pixels: CVPixelBuffer)?
        private var lastGood: Int?
        private(set) var failed = Set<Int>()

        init(_ job: ExportJob) {
            (self.job, s, cache, first) = (job, job.settings, FrameCache(job.settings.frameSize, job.settings), job.dates.min()!)
            track = job.settings.showProgress ? ProgressTrack(job.dates, job.timeline, job.settings, locale: job.locale) : nil
        }

        func render(_ seconds: Double, _ pool: CVPixelBufferPool) throws -> CVPixelBuffer {
            let position = job.timeline.at(seconds), progress = track?.at(seconds) ?? 0
            if let last, last.position == position, last.progress == progress { return last.pixels }
            let index = position.index
            var window = Array(job.paths[index..<min(index + VideoExporter.prefetch, job.paths.count)])
            if let lastGood, lastGood < index { window.append(job.paths[lastGood]) }
            cache.setWindow(window)

            // An unreadable image repeats the previous one instead of flashing to black.
            var current = cache.get(job.paths[index])
            if current != nil { lastGood = index } else {
                failed.insert(index)
                if let lastGood { current = cache.get(job.paths[lastGood]) }
            }
            let next = position.blend > 0 ? cache.get(job.paths[index + 1]) : nil
            let shown = lastGood ?? index, dated = position.blend >= 0.5 && next != nil ? index + 1 : shown
            let image = renderer.draw(s.frameSize, s, Picture(current, job.poses[shown]), next: Picture(next, next == nil ? nil : job.poses[index + 1]), blend: position.blend,
                                      text: s.stamp.text(for: job.dates[dated], first: first, locale: job.locale), progress: track.map { ($0, progress) })
            var buffer: CVPixelBuffer?
            guard CVPixelBufferPoolCreatePixelBuffer(nil, pool, &buffer) == kCVReturnSuccess, let buffer else { throw AppError("Out of memory.") }
            for (key, value) in [(kCVImageBufferColorPrimariesKey, kCVImageBufferColorPrimaries_ITU_R_709_2), (kCVImageBufferTransferFunctionKey, VideoExporter.curve),
                                 (kCVImageBufferYCbCrMatrixKey, kCVImageBufferYCbCrMatrix_ITU_R_709_2)] {
                CVBufferSetAttachment(buffer, key, value, .shouldPropagate)
            }
            FrameRenderer.context.render(image, to: buffer, bounds: CGRect(origin: .zero, size: s.frameSize), colorSpace: .srgb)
            last = (position, progress, buffer)
            return buffer
        }
    }
}
