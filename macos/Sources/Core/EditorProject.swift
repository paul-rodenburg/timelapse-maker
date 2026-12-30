import Foundation

/// What the app can export: a finished video, or a project file for a video editor that uses the original photos.
enum ExportFormat: CaseIterable, Sendable {
    case h264, hevc, premiere, finalCut

    static let videos: [ExportFormat] = [.h264, .hevc], projects: [ExportFormat] = [.premiere, .finalCut]

    var isVideo: Bool { self == .h264 || self == .hevc }
    var fileExtension: String { isVideo ? "mp4" : self == .premiere ? "xml" : "fcpxml" }
    var title: String {
        switch self {
        case .h264: L.codecs[0]
        case .hevc: L.codecs[1]
        case .premiere: L.exportPremiere
        case .finalCut: L.exportFinalCut
        }
    }
}

/// Writes a timelapse as a project for video editors. The same as in the Windows app. The photos stay where they are.
/// Order, timing, crossfades and the size of the frame and photos come along. What this app draws itself does not.
enum EditorProject {
    struct Photo { let path: String, width: Double, height: Double }

    /// A photo from one edit point to the next, in frames. The transition lies half on each side of the edit point at its end.
    struct Clip: Equatable { var photo: Int, start: Int, end: Int, transition: Int }

    /// Returns the number of photos that could not be read and were left out.
    static func export(_ job: ExportJob, _ format: ExportFormat, to target: URL, progress: (@Sendable (Double) -> Void)? = nil, token: Token = Token()) throws -> Int {
        var photos = [Photo?](repeating: nil, count: job.paths.count)
        let done = Counter()
        try photos.withUnsafeMutableBufferPointer { result in
            nonisolated(unsafe) let result = result
            try parallel(job.paths.count, token: token) { i in
                result[i] = (try? ImageLoader.size(job.paths[i])).map { Photo(path: job.paths[i], width: $0.width, height: $0.height) }
                progress?(Double(done.add()) / Double(job.paths.count))
            }
        }
        try token.check()
        guard photos.contains(where: { $0 != nil }) else { throw AppError(L.noPhotos) }
        let name = target.deletingPathExtension().lastPathComponent
        try Data(text(format, name: name, photos, job.timeline, job.settings).utf8).write(to: target, options: .atomic)
        return photos.count { $0 == nil }
    }

    /// Photos that are not on screen for a whole frame, or could not be read, are left out.
    static func clips(_ photos: [Photo?], _ timeline: Timeline, _ s: TimelapseSettings) -> [Clip] {
        let total = timeline.frameCount(s.fps), fps = Double(s.fps)
        // The first frame at which the exported video shows each photo.
        let shown = photos.indices.filter { photos[$0] != nil }
        let firsts = shown.enumerated().map { n, i in n == 0 ? 0 : min(total, Int(((timeline.start(of: i) - 1e-6) * fps - 1e-9).rounded(.up))) } + [total]
        var clips: [Clip] = []
        for (n, i) in shown.enumerated() where firsts[n + 1] > firsts[n] { clips.append(Clip(photo: i, start: firsts[n], end: firsts[n + 1], transition: 0)) }
        guard s.transition != .none else { return clips }
        // The app ends a crossfade when the next photo starts. Editors want it around the edit point, so that moves back by half.
        let half = Int(max(0, s.transitionSeconds) * fps + 1e-6) / 2
        for n in clips.indices.dropLast() {
            let mine = min(half, (firstLength(clips[n], after: n == 0 ? nil : clips[n - 1])) / 2)
            clips[n].transition = mine * 2
            clips[n].end -= mine
            clips[n + 1].start -= mine
        }
        return clips
    }

    /// How long a photo is on screen in the app, before its edit points moved.
    private static func firstLength(_ clip: Clip, after previous: Clip?) -> Int { clip.end - clip.start - (previous?.transition ?? 0) / 2 }

    static func text(_ format: ExportFormat, name: String, _ photos: [Photo?], _ timeline: Timeline, _ s: TimelapseSettings) -> String {
        let clips = clips(photos, timeline, s), total = timeline.frameCount(s.fps)
        return format == .finalCut ? finalCut(name, photos, clips, total, s) : premiere(name, photos, clips, total, s)
    }

    /// The XML of Final Cut Pro 7, which Premiere Pro and DaVinci Resolve import.
    private static func premiere(_ name: String, _ photos: [Photo?], _ clips: [Clip], _ total: Int, _ s: TimelapseSettings) -> String {
        let rate = "<rate><timebase>\(s.fps)</timebase><ntsc>FALSE</ntsc></rate>", width = Int(s.frameSize.width), height = Int(s.frameSize.height)
        var track: [String] = []
        for (n, clip) in clips.enumerated() {
            let photo = photos[clip.photo]!, before = n == 0 ? 0 : clips[n - 1].transition
            // Under a transition, -1 means that the transition says where the clip starts or ends.
            let length = clip.end - clip.start + before / 2 + clip.transition / 2
            let (across, down) = (s.frameSize.width / photo.width, s.frameSize.height / photo.height)
            let scale = 100 * (s.fitMode == .fill ? max(across, down) : min(across, down))
            track.append("""
                <clipitem id="clipitem-\(n + 1)">
                  <name>\(escape((photo.path as NSString).lastPathComponent))</name>
                  <enabled>TRUE</enabled>
                  <duration>\(total)</duration>
                  \(rate)
                  <start>\(before > 0 ? -1 : clip.start)</start>
                  <end>\(clip.transition > 0 ? -1 : clip.end)</end>
                  <in>0</in>
                  <out>\(length)</out>
                  <stillframe>TRUE</stillframe>
                  <file id="file-\(n + 1)">
                    <name>\(escape((photo.path as NSString).lastPathComponent))</name>
                    <pathurl>\(escape(address(photo.path, host: "localhost")))</pathurl>
                    \(rate)
                    <duration>\(total)</duration>
                    <media><video><samplecharacteristics><width>\(Int(photo.width))</width><height>\(Int(photo.height))</height></samplecharacteristics></video></media>
                  </file>
                  <filter><effect>
                    <name>Basic Motion</name><effectid>basic</effectid><effectcategory>motion</effectcategory><effecttype>motion</effecttype><mediatype>video</mediatype>
                    <parameter><parameterid>scale</parameterid><name>Scale</name><valuemin>0</valuemin><valuemax>1000</valuemax><value>\(number(scale))</value></parameter>
                  </effect></filter>
                </clipitem>
                """)
            guard clip.transition > 0 else { continue }
            track.append("""
                <transitionitem>
                  \(rate)
                  <start>\(clip.end - clip.transition / 2)</start>
                  <end>\(clip.end + clip.transition / 2)</end>
                  <alignment>center</alignment>
                  <effect>
                    <name>Cross Dissolve</name><effectid>Cross Dissolve</effectid><effectcategory>Dissolve</effectcategory><effecttype>transition</effecttype><mediatype>video</mediatype>
                    <wipecode>0</wipecode><wipeaccuracy>100</wipeaccuracy><startratio>0</startratio><endratio>1</endratio><reverse>FALSE</reverse>
                  </effect>
                </transitionitem>
                """)
        }
        return """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE xmeml>
            <xmeml version="4">
              <sequence id="sequence-1">
                <name>\(escape(name))</name>
                <duration>\(total)</duration>
                \(rate)
                <media><video>
                  <format><samplecharacteristics>
                    \(rate)
                    <width>\(width)</width><height>\(height)</height>
                    <anamorphic>FALSE</anamorphic><pixelaspectratio>square</pixelaspectratio><fielddominance>none</fielddominance>
                  </samplecharacteristics></format>
                  <track>
            \(track.joined(separator: "\n"))
                  </track>
                </video></media>
              </sequence>
            </xmeml>

            """
    }

    /// The XML of the present Final Cut Pro, which DaVinci Resolve imports too.
    private static func finalCut(_ name: String, _ photos: [Photo?], _ clips: [Clip], _ total: Int, _ s: TimelapseSettings) -> String {
        func time(_ frames: Int) -> String { "\(frames)/\(s.fps)s" }
        var formats: [String: String] = [:], resources: [String] = [], spine: [String] = []
        for (n, clip) in clips.enumerated() {
            let photo = photos[clip.photo]!, size = "width=\"\(Int(photo.width))\" height=\"\(Int(photo.height))\""
            let file = escape((photo.path as NSString).lastPathComponent)
            if formats[size] == nil {
                formats[size] = "f\(formats.count + 1)"
                resources.append("    <format id=\"\(formats[size]!)\" name=\"FFVideoFormatRateUndefined\" \(size)/>")
            }
            resources.append("""
                    <asset id="p\(n + 1)" name="\(file)" start="0s" duration="0s" hasVideo="1" format="\(formats[size]!)">
                      <media-rep kind="original-media" src="\(escape(address(photo.path, host: "")))"/>
                    </asset>
                """)
            spine.append("""
                            <video ref="p\(n + 1)" name="\(file)" offset="\(time(clip.start))" start="0s" duration="\(time(clip.end - clip.start))">
                              <adjust-conform type="\(s.fitMode == .fill ? "fill" : "fit")"/>
                            </video>
                """)
            if clip.transition > 0 {
                spine.append("            <transition name=\"Cross Dissolve\" offset=\"\(time(clip.end - clip.transition / 2))\" duration=\"\(time(clip.transition))\"/>")
            }
        }
        return """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE fcpxml>
            <fcpxml version="1.9">
              <resources>
                <format id="r1" frameDuration="1/\(s.fps)s" width="\(Int(s.frameSize.width))" height="\(Int(s.frameSize.height))" colorSpace="1-1-1 (Rec. 709)"/>
            \(resources.joined(separator: "\n"))
              </resources>
              <library>
                <event name="\(escape(name))">
                  <project name="\(escape(name))">
                    <sequence format="r1" duration="\(time(total))" tcStart="0s" tcFormat="NDF">
                      <spine>
            \(spine.joined(separator: "\n"))
                      </spine>
                    </sequence>
                  </project>
                </event>
              </library>
            </fcpxml>

            """
    }

    private static let allowed = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~/")
    private static func address(_ path: String, host: String) -> String { "file://\(host)\(path.addingPercentEncoding(withAllowedCharacters: allowed) ?? path)" }

    private static func number(_ value: Double) -> String { String(format: "%.4f", locale: Locale(identifier: "en_US_POSIX"), value) }

    private static func escape(_ text: String) -> String {
        let valid = String(String.UnicodeScalarView(text.unicodeScalars.filter { $0.value >= 32 })) // XML has no way to write the others.
        return valid.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;").replacingOccurrences(of: "\"", with: "&quot;")
    }
}
