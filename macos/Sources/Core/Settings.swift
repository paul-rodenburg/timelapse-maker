import CoreGraphics
import Foundation

struct AnyKey: CodingKey {
    let stringValue: String
    var intValue: Int? { nil }
    init(_ name: String) { stringValue = name }
    init?(stringValue: String) { self.init(stringValue) }
    init?(intValue: Int) { nil }
}

/// One saved value. Reading falls back to the default when it is missing, damaged or from a newer version.
struct Field<Root> {
    let read: (KeyedDecodingContainer<AnyKey>, inout Root) -> Void
    let write: (inout KeyedEncodingContainer<AnyKey>, Root) throws -> Void

    init<V: Codable>(_ name: String, _ path: WritableKeyPath<Root, V>) {
        let key = AnyKey(name)
        read = { c, root in if let v = try? c.decode(V.self, forKey: key) { root[keyPath: path] = v } }
        write = { c, root in try c.encode(root[keyPath: path], forKey: key) }
    }

    init(date name: String, _ path: WritableKeyPath<Root, Date?>) {
        let key = AnyKey(name)
        read = { c, root in root[keyPath: path] = (try? c.decode(NetDate.self, forKey: key))?.date }
        write = { c, root in try c.encode(root[keyPath: path].map { NetDate($0) }, forKey: key) }
    }
}

/// Settings as saved by the Windows app, with the same names.
protocol Saved: Codable {
    init()
    static var fields: [Field<Self>] { get }
    mutating func repair()
}

extension Saved {
    init(from decoder: Decoder) throws {
        self.init()
        let c = try decoder.container(keyedBy: AnyKey.self)
        for field in Self.fields { field.read(c, &self) }
        repair()
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: AnyKey.self)
        for field in Self.fields { try field.write(&c, self) }
    }

    static func from(json: Data) -> Self { (try? JSONDecoder().decode(Self.self, from: json)) ?? Self() }
    mutating func repair() {}
}

enum Json {
    static func data<T: Encodable>(_ value: T) throws -> Data {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .withoutEscapingSlashes]
        return try encoder.encode(value)
    }
}

/// An sRGB color, saved as #AARRGGBB.
struct RGBA: Codable, Hashable, Sendable {
    var a: UInt8, r: UInt8, g: UInt8, b: UInt8

    init(_ argb: UInt32) { (a, r, g, b) = (UInt8(argb >> 24), UInt8(argb >> 16 & 255), UInt8(argb >> 8 & 255), UInt8(argb & 255)) }

    init(_ color: CGColor) {
        let c = color.converted(to: .srgb, intent: .defaultIntent, options: nil)?.components ?? [1, 1, 1, 1]
        func byte(_ i: Int) -> UInt8 { UInt8(min(max(c.indices.contains(i) ? c[i] : 1, 0), 1) * 255 + 0.5) }
        (r, g, b, a) = (byte(0), byte(1), byte(2), byte(3))
    }

    var cg: CGColor { CGColor(colorSpace: .srgb, components: [r, g, b, a].map { CGFloat($0) / 255 })! }

    init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        let text = try c.decode(String.self)
        guard text.count == 9, text.hasPrefix("#"), let v = UInt32(text.dropFirst(), radix: 16) else {
            throw DecodingError.dataCorruptedError(in: c, debugDescription: "Not a color: \(text)")
        }
        self.init(v)
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        try c.encode(String(format: "#%02X%02X%02X%02X", a, r, g, b))
    }
}

extension CGColorSpace { static let srgb = CGColorSpace(name: CGColorSpace.sRGB)! }

private func clamp(_ v: Double, _ low: Double, _ high: Double, _ fallback: Double) -> Double { v.isFinite ? min(max(v, low), high) : fallback }

/// How the date text looks and where it is, as edited in the text designer.
struct StampStyle: Saved, Equatable, Sendable {
    var template = "{date}"
    var dateFormatIndex = 0
    var customDateFormat = "ddd d MMM yyyy, HH:mm"
    var uppercase = false

    /// Position as a fraction of the free space around the text: 0 touches the left or top edge of the picture and
    /// 1 the right or bottom edge. The text therefore always stays on the picture, however long the date is.
    var x = 0.97, y = 0.96
    var rotation = 0.0

    // Sizes are percentages: of the video's shortest side for the text, of the text size for everything else.
    /// The default is the system font. It keeps its Windows name in files, see `Fonts`.
    var fontFamily = Fonts.system
    var size = 5.0
    var bold = true, italic = false
    var letterSpacing = 0.0
    var color = RGBA(0xFFFF_FFFF)

    var box = true
    var boxColor = RGBA(0x9600_0000)
    var boxPadding = 45.0, boxRadius = 30.0

    var outline = false
    var outlineColor = RGBA(0xFF00_0000)
    var outlineWidth = 10.0

    var shadow = false
    var shadowStrength = 70.0

    static let sizes = 1.5...30.0

    static let fields: [Field<Self>] = [
        Field("Template", \.template), Field("DateFormatIndex", \.dateFormatIndex), Field("CustomDateFormat", \.customDateFormat), Field("Uppercase", \.uppercase),
        Field("X", \.x), Field("Y", \.y), Field("Rotation", \.rotation), Field("FontFamily", \.fontFamily), Field("Size", \.size), Field("Bold", \.bold),
        Field("Italic", \.italic), Field("LetterSpacing", \.letterSpacing), Field("Color", \.color), Field("Box", \.box), Field("BoxColor", \.boxColor),
        Field("BoxPadding", \.boxPadding), Field("BoxRadius", \.boxRadius), Field("Outline", \.outline), Field("OutlineColor", \.outlineColor),
        Field("OutlineWidth", \.outlineWidth), Field("Shadow", \.shadow), Field("ShadowStrength", \.shadowStrength)
    ]

    /// Brings values from a file back within the range the designer allows.
    mutating func repair() {
        let d = StampStyle()
        if template.allSatisfy(\.isWhitespace) { template = d.template }
        if fontFamily.allSatisfy(\.isWhitespace) { fontFamily = d.fontFamily }
        dateFormatIndex = min(max(dateFormatIndex, 0), DateFormats.customIndex)
        x = clamp(x, 0, 1, d.x)
        y = clamp(y, 0, 1, d.y)
        rotation = clamp(rotation, -180, 180, 0)
        size = clamp(size, Self.sizes.lowerBound, Self.sizes.upperBound, d.size)
        letterSpacing = clamp(letterSpacing, 0, 100, 0)
        boxPadding = clamp(boxPadding, 0, 200, d.boxPadding)
        boxRadius = clamp(boxRadius, 0, 100, d.boxRadius)
        outlineWidth = clamp(outlineWidth, 1, 40, d.outlineWidth)
        shadowStrength = clamp(shadowStrength, 0, 100, d.shadowStrength)
    }

    /// The text for one photo. {date} is the formatted date, {day} counts days from the first photo.
    func text(for date: Date, first: Date, locale: Locale) -> String {
        let format = DateFormats.patterns.indices.contains(dateFormatIndex) ? DateFormats.patterns[dateFormatIndex] : customDateFormat
        let text = template
            .replacingOccurrences(of: "{date}", with: DateFormats.format(date, format, locale), options: .caseInsensitive)
            .replacingOccurrences(of: "{day}", with: String(WallTime(date).dayNumber - WallTime(first).dayNumber + 1), options: .caseInsensitive)
        return uppercase ? text.uppercased(with: locale) : text
    }

    /// A ready-made look, keeping the text itself, its place and its size.
    enum Preset: CaseIterable { case classic, clean, camera, bold }

    func applying(_ preset: Preset) -> StampStyle {
        var look = StampStyle()
        switch preset {
        case .classic: break
        case .clean: (look.bold, look.box, look.shadow, look.letterSpacing) = (false, false, true, 4)
        case .camera:
            (look.fontFamily, look.box, look.color) = (Fonts.mono, false, RGBA(0xFFFF_9A2E))
            (look.shadow, look.shadowStrength, look.letterSpacing) = (true, 90, 6)
        case .bold: (look.fontFamily, look.box, look.outline, look.outlineWidth, look.uppercase) = ("Arial Black", false, true, 14, true)
        }
        (look.template, look.dateFormatIndex, look.customDateFormat) = (template, dateFormatIndex, customDateFormat)
        (look.x, look.y, look.rotation, look.size) = (x, y, rotation, size)
        return look
    }
}

/// The settings of one project.
struct TimelapseSettings: Saved, Equatable, Sendable {
    static let imageSeconds = 0.05...60.0

    // Selection
    var order = SortOrder.oldestFirst
    var dateSource = DateSource.auto
    var thinning = Thinning.all
    var similarityThreshold = 60.0
    var matchMode = MatchMode.balanced
    var useLocation = true
    var fromDate: Date?, toDate: Date?

    // Playback
    var secondsPerImage = 0.5
    var transition = Transition.none
    var transitionSeconds = 0.2
    var endHoldSeconds = 1.0
    var loop = true
    /// Longer breaks between photos last longer; the total duration stays the same.
    var dateTiming = false
    /// Longest time for one photo with `dateTiming`, as a multiple of the normal one.
    var longestGap = 4.0
    var fitMode = FitMode.fit
    var background = BackgroundColor.black

    // Auto-align
    var autoAlign = false
    var alignEdges = AlignEdges.blur
    /// Percentage; zooming in hides the edges that aligned photos leave empty.
    var alignZoom = 100.0

    // Progress bar. Thickness and margin are percentages of the video's shortest side, the width one of its width.
    var showProgress = false
    var progressLook = ProgressLook.bar
    var progressPlace = ProgressPlace.bottom
    var progressFollows = ProgressFollows.time
    var progressDates = false
    var progressThickness = 1.0, progressWidth = 100.0, progressMargin = 0.0
    var progressColor = RGBA(0xFFFF_FFFF), progressTrackColor = RGBA(0x5AFF_FFFF)

    // Date text
    var showDate = true
    var stamp = StampStyle()

    // Video
    var aspectRatio = AspectRatio.landscape16x9
    var resolution = Resolution.p1080
    var frameRate = FrameRate.fps30
    var quality = VideoQuality.normal
    var codec = VideoCodec.h264

    static let fields: [Field<Self>] = [
        Field("Order", \.order), Field("DateSource", \.dateSource), Field("Thinning", \.thinning), Field("SimilarityThreshold", \.similarityThreshold),
        Field("MatchMode", \.matchMode), Field("UseLocation", \.useLocation), Field(date: "FromDate", \.fromDate), Field(date: "ToDate", \.toDate),
        Field("SecondsPerImage", \.secondsPerImage), Field("Transition", \.transition), Field("TransitionSeconds", \.transitionSeconds),
        Field("EndHoldSeconds", \.endHoldSeconds), Field("Loop", \.loop), Field("DateTiming", \.dateTiming), Field("LongestGap", \.longestGap),
        Field("FitMode", \.fitMode), Field("Background", \.background), Field("AutoAlign", \.autoAlign), Field("AlignEdges", \.alignEdges),
        Field("AlignZoom", \.alignZoom), Field("ShowProgress", \.showProgress), Field("ProgressLook", \.progressLook), Field("ProgressPlace", \.progressPlace),
        Field("ProgressFollows", \.progressFollows), Field("ProgressDates", \.progressDates), Field("ProgressThickness", \.progressThickness),
        Field("ProgressWidth", \.progressWidth), Field("ProgressMargin", \.progressMargin), Field("ProgressColor", \.progressColor),
        Field("ProgressTrackColor", \.progressTrackColor), Field("ShowDate", \.showDate), Field("Stamp", \.stamp), Field("AspectRatio", \.aspectRatio),
        Field("Resolution", \.resolution), Field("FrameRate", \.frameRate), Field("Quality", \.quality), Field("Codec", \.codec)
    ]

    mutating func repair() {
        let d = TimelapseSettings()
        similarityThreshold = clamp(similarityThreshold, 0, 100, d.similarityThreshold)
        secondsPerImage = clamp(secondsPerImage, Self.imageSeconds.lowerBound, Self.imageSeconds.upperBound, d.secondsPerImage)
        transitionSeconds = clamp(transitionSeconds, 0, 10, d.transitionSeconds)
        endHoldSeconds = clamp(endHoldSeconds, 0, 30, d.endHoldSeconds)
        longestGap = clamp(longestGap, 1.5, 50, d.longestGap)
        alignZoom = clamp(alignZoom, 100, 200, d.alignZoom)
        progressThickness = clamp(progressThickness, 0.2, 5, d.progressThickness)
        progressWidth = clamp(progressWidth, 20, 100, d.progressWidth)
        progressMargin = clamp(progressMargin, 0, 20, d.progressMargin)
    }

    var fps: Int { [24, 25, 30, 60][frameRate.rawValue] }

    /// Output frame size in pixels; always even, as video encoders require.
    var frameSize: CGSize {
        let s = [720, 1080, 1440, 2160][resolution.rawValue]
        func even(_ v: Double) -> Int { Int((v / 2).rounded(.toNearestOrEven)) * 2 }
        let size: (Int, Int) = switch aspectRatio {
        case .landscape16x9: (even(Double(s) * 16 / 9), s)
        case .portrait9x16: (s, even(Double(s) * 16 / 9))
        case .landscape4x3: (even(Double(s) * 4 / 3), s)
        case .portrait3x4: (s, even(Double(s) * 4 / 3))
        case .square: (s, s)
        // Keeps the 16:9 width so that 4K stays within what H.264 encoders accept.
        case .ultrawide21x9: (even(Double(s) * 16 / 9), even(Double(s) * 16 / 21))
        }
        return CGSize(width: size.0, height: size.1)
    }

    func with(_ codec: VideoCodec) -> TimelapseSettings {
        var copy = self
        copy.codec = codec
        return copy
    }

    var bitrate: Int {
        let bits = [0.06, 0.13, 0.25][quality.rawValue] * (codec == .hevc ? 0.65 : 1)
        return Int(min(max(frameSize.width * frameSize.height * Double(fps) * bits, 1_000_000), 120_000_000))
    }
}

/// Settings of the app as a whole, including what a new project starts with.
struct AppSettings: Saved, Equatable {
    var language = AppLanguage.system
    var theme = AppTheme.system
    var includeSubfolders = false
    var checkForNewOnOpen = true
    var watchFolders = true
    var exportFolder: String?
    var askExportLocation = true
    var prereleases = false
    /// The choice for new timelines: whether the app looks for photos that look alike, and how many make a timeline.
    var findSimilar = false, minimumSimilar = Grouping.suggestedMinimum
    var defaults = TimelapseSettings()

    static let fields: [Field<Self>] = [
        Field("Language", \.language), Field("Theme", \.theme), Field("IncludeSubfolders", \.includeSubfolders), Field("CheckForNewOnOpen", \.checkForNewOnOpen),
        Field("WatchFolders", \.watchFolders), Field("ExportFolder", \.exportFolder), Field("AskExportLocation", \.askExportLocation),
        Field("Prereleases", \.prereleases), Field("FindSimilar", \.findSimilar), Field("MinimumSimilar", \.minimumSimilar),
        Field("Defaults", \.defaults)
    ]

    mutating func repair() { minimumSimilar = min(max(minimumSimilar, Grouping.minimums.lowerBound), Grouping.minimums.upperBound) }
}

extension TimelapseSettings {
    /// The names of the settings that differ, which tells one kind of change from another.
    func changes(from old: TimelapseSettings) -> String { differences(self, old) }
}

func differences<T>(_ new: T, _ old: T) -> String {
    zip(Mirror(reflecting: new).children, Mirror(reflecting: old).children).filter { "\($0.value)" != "\($1.value)" }.compactMap(\.0.label).joined(separator: ",")
}
