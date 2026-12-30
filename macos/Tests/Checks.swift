// The same checks as the tests of the Windows app, for the parts that were written again for macOS.
import AVFoundation
import CoreImage
import Foundation
import ImageIO
import UniformTypeIdentifiers

nonisolated(unsafe) var checked = 0, failures = 0

func check(_ ok: Bool, _ what: @autoclosure () -> String = "", line: Int = #line) {
    checked += 1
    if !ok { failures += 1; print("  Checks.swift:\(line) failed \(what())") }
}
func same<T: Equatable>(_ actual: T, _ expected: T, line: Int = #line) { check(actual == expected, "expected \(expected), got \(actual)", line: line) }
func near(_ actual: Double, _ expected: Double, _ margin: Double = 1e-3, line: Int = #line) { check(abs(actual - expected) <= margin, "expected \(expected), got \(actual)", line: line) }

typealias RGB = (r: Int, g: Int, b: Int)
func close(_ a: RGB, _ b: RGB, _ margin: Int = 6, line: Int = #line) {
    check(max(abs(a.r - b.r), abs(a.g - b.g), abs(a.b - b.b)) <= margin, "expected \(b), got \(a)", line: line)
}

/// A temporary folder with generated images.
final class TestFolder {
    let path: String
    init() {
        path = FileManager.default.temporaryDirectory.resolvingSymlinksInPath().appending(path: "timelapse-tests-\(UUID().uuidString)").path
        try! FileManager.default.createDirectory(atPath: path, withIntermediateDirectories: true)
    }
    deinit { try? FileManager.default.removeItem(atPath: path) }
    func file(_ name: String) -> String { path + "/" + name }
    func url(_ name: String) -> URL { URL(fileURLWithPath: file(name)) }
    func folder(_ name: String) { try! FileManager.default.createDirectory(atPath: file(name), withIntermediateDirectories: true) }
    func write(_ name: String, _ text: String) { try! Data(text.utf8).write(to: url(name)) }
    func read(_ name: String) -> String { (try? String(contentsOf: url(name), encoding: .utf8)) ?? "" }
    var partials: [String] { ((try? FileManager.default.contentsOfDirectory(atPath: path)) ?? []).filter { $0.hasSuffix(".partial") } }

    @discardableResult
    func save(_ name: String, _ w: Int, _ h: Int, taken: Date? = nil, orientation: Int? = nil, location: GeoPoint? = nil, _ color: (Int, Int) -> RGB) -> String {
        var px = [UInt8](repeating: 255, count: w * h * 4)
        for y in 0..<h { for x in 0..<w {
            let c = color(x, y), i = (y * w + x) * 4
            (px[i], px[i + 1], px[i + 2]) = (UInt8(min(max(c.r, 0), 255)), UInt8(min(max(c.g, 0), 255)), UInt8(min(max(c.b, 0), 255)))
        } }
        let image = CGImage(width: w, height: h, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: w * 4, space: .srgb,
                            bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipLast.rawValue), provider: CGDataProvider(data: Data(px) as CFData)!, decode: nil, shouldInterpolate: false, intent: .defaultIntent)!
        var properties: [CFString: Any] = [kCGImageDestinationLossyCompressionQuality: 0.95]
        if let taken {
            let t = WallTime(taken)
            properties[kCGImagePropertyExifDictionary] = [kCGImagePropertyExifDateTimeOriginal: String(format: "%04d:%02d:%02d %02d:%02d:%02d", t.year, t.month, t.day, t.hour, t.minute, t.second)]
        }
        if let orientation { properties[kCGImagePropertyOrientation] = orientation }
        if let l = location {
            properties[kCGImagePropertyGPSDictionary] = [kCGImagePropertyGPSLatitude: abs(l.latitude), kCGImagePropertyGPSLatitudeRef: l.latitude < 0 ? "S" : "N", kCGImagePropertyGPSLongitude: abs(l.longitude),
                                                         kCGImagePropertyGPSLongitudeRef: l.longitude < 0 ? "W" : "E", kCGImagePropertyGPSAltitude: l.altitude ?? 0, kCGImagePropertyGPSAltitudeRef: 0] as [CFString: Any]
        }
        let type = UTType(filenameExtension: (name as NSString).pathExtension)!.identifier
        let out = CGImageDestinationCreateWithURL(url(name) as CFURL, type as CFString, 1, nil)!
        CGImageDestinationAddImage(out, image, properties as CFDictionary)
        precondition(CGImageDestinationFinalize(out))
        return file(name)
    }
}

func item(_ path: String, _ date: Date = Date(timeIntervalSince1970: 0)) -> ImageItem { ImageItem(path: path, dateTaken: date, fileCreated: date, fileModified: date) }
func day(_ y: Int, _ m: Int, _ d: Int, _ h: Int = 0, _ i: Int = 0, _ s: Int = 0) -> Date { WallTime(y, m, d, h, i, s).date }
let dutch = Locale(identifier: "nl_NL"), english = Locale(identifier: "en_US")

func reader(_ image: CIImage, _ w: Int, _ h: Int) -> (Int, Int) -> RGB {
    var px = [UInt8](repeating: 0, count: w * h * 4)
    FrameRenderer.context.render(image, toBitmap: &px, rowBytes: w * 4, bounds: CGRect(x: 0, y: 0, width: w, height: h), format: .RGBA8, colorSpace: .srgb)
    return { x, y in let i = (y * w + x) * 4; return (Int(px[i]), Int(px[i + 1]), Int(px[i + 2])) }
}

func canvas(_ w: Int, _ h: Int, _ background: RGBA, _ draw: (CGContext) -> Void) -> (Int, Int) -> RGB {
    let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: .srgb, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    c.setFillColor(background.cg)
    c.fill(CGRect(x: 0, y: 0, width: w, height: h))
    c.translateBy(x: 0, y: CGFloat(h))
    c.scaleBy(x: 1, y: -1)
    draw(c)
    let px = c.data!.assumingMemoryBound(to: UInt8.self)
    return { x, y in withExtendedLifetime(c) { let i = (y * w + x) * 4; return (Int(px[i]), Int(px[i + 1]), Int(px[i + 2])) } }
}

/// Writes the raw data of a camera with a red, a green and a blue vertical band.
@discardableResult
func saveDng(_ dir: TestFolder, _ name: String, _ w: Int = 960, _ h: Int = 640, orientation: Int = 1) -> String {
    var data = Data([0x49, 0x49, 42, 0, 0, 0, 0, 0])
    func u16(_ v: Int) { data.append(contentsOf: [UInt8(v & 255), UInt8(v >> 8 & 255)]) }
    func u32(_ v: Int) { u16(v & 0xFFFF); u16(v >> 16 & 0xFFFF) }
    func put(_ write: () -> Void) -> Int { let at = data.count; write(); if data.count % 2 == 1 { data.append(0) }; return at }
    func rationals(_ v: (Int, Int)...) -> Int { put { for (a, b) in v { u32(a); u32(b) } } }
    func directory(_ entries: [(Int, Int, Int, Int)]) -> Int {
        put { u16(entries.count); for e in entries.sorted(by: { $0.0 < $1.0 }) { u16(e.0); u16(e.1); u32(e.2); u32(e.3) }; u32(0) }
    }
    func text(_ s: String) -> Int { put { data.append(contentsOf: s.utf8); data.append(0) } }
    let pixels = put {
        var raw = [UInt16](repeating: 0, count: w * h)
        for y in 0..<h { for x in 0..<w {
            let color = y % 2 == 0 && x % 2 == 0 ? 0 : y % 2 == 1 && x % 2 == 1 ? 2 : 1 // RGGB
            raw[y * w + x] = x * 3 / w == color ? 12000 : 400
        } }
        raw.withUnsafeBytes { data.append(contentsOf: $0) }
    }
    let exif = directory([(36867, 2, 20, text("2024:05:06 07:08:09"))])
    let south = rationals((33, 1), (30, 1), (0, 1)), east = rationals((5, 1), (30, 1), (0, 1)), altitude = rationals((25, 2))
    let gps = directory([(1, 2, 2, 0x53), (2, 5, 3, south), (3, 2, 2, 0x45), (4, 5, 3, east), (6, 5, 1, altitude)])
    let camera = text("Test Camera")
    let matrix = rationals((32406, 10000), (-15372, 10000), (-4986, 10000), (-9689, 10000), (18758, 10000), (415, 10000), (557, 10000), (-2040, 10000), (10570, 10000))
    let neutral = rationals((1, 1), (1, 1), (1, 1))
    let main = directory([(254, 4, 1, 0), (256, 4, 1, w), (257, 4, 1, h), (258, 3, 1, 16), (259, 3, 1, 1), (262, 3, 1, 32803), (271, 2, 12, camera), (272, 2, 12, camera),
                          (273, 4, 1, pixels), (274, 3, 1, orientation), (277, 3, 1, 1), (278, 4, 1, h), (279, 4, 1, w * h * 2), (33421, 3, 2, 0x0002_0002), (33422, 1, 4, 0x0201_0100),
                          (34665, 4, 1, exif), (34853, 4, 1, gps), (50706, 1, 4, 0x0000_0401), (50708, 2, 12, camera), (50717, 4, 1, 16383), (50721, 10, 9, matrix), (50728, 5, 3, neutral), (50778, 3, 1, 21)])
    data.replaceSubrange(4..<8, with: withUnsafeBytes(of: UInt32(main).littleEndian) { Data($0) })
    try! data.write(to: dir.url(name))
    return dir.file(name)
}

/// Most checks are about a project with one timeline.
extension Project {
    var images: [ImageItem] { get { current.images } set { current.images = newValue } }
    var references: [ImageItem] { get { current.references } set { current.references = newValue } }
    var settings: TimelapseSettings { get { current.settings } set { current.settings = newValue } }
    var batch: Int { current.batch }
    var lockedCount: Int { current.lockedCount }
    func sequence() -> [ImageItem] { current.sequence() }
    func rejected() -> [ImageItem] { current.rejected() }
    func isNew(_ i: ImageItem) -> Bool { current.isNew(i) }
    func lock() { current.lock() }
    @MainActor func unlock() async { await current.unlock() }
    @MainActor func add(_ sources: [PhotoSource]) async throws -> AddResult { try await current.add(sources) }
    @MainActor func checkForNew(token: Token = Token()) async throws -> AddResult { try await checkForNew(settings: .init(), token: token) }
}

@main @MainActor
enum Checks {
    static func main() async {
        let all: [(String, () async throws -> Void)] = [
            ("Dates", dates), ("Sequence", sequence), ("Timeline", timeline), ("Settings", settings), ("Texts", texts), ("Images", images), ("Similarity", similarity),
            ("Location", location), ("DNG", dng), ("DNG and JPEG", pairs), ("Project", project), ("Windows files", windowsFiles), ("Backup", backup), ("Small backup", smallBackup), ("Duplicate", duplicate), ("Undo", undo), ("Undo in projects", undoProject), ("Undo and new photos", undoFound), ("Hostile backups", hostile),
            ("Relink", relink), ("Grouping", grouping), ("Timelines", timelines), ("Merge", merge), ("Automatic timelines", automatic), ("Undo with timelines", undoTimelines), ("Backup with timelines", backupTimelines), ("Align", align), ("Drawing", drawing), ("Stamp", stamp), ("Progress bar", progressBar), ("Export", export), ("Export failures", exportFailures), ("Editor projects", editorProjects)
        ]
        let only = CommandLine.arguments.dropFirst()
        for (name, run) in all where only.isEmpty || only.contains(name) {
            let before = failures, start = Date()
            do { try await run() } catch { failures += 1; print("  \(name) stopped: \(error)") }
            print(String(format: "%@ %@ (%.1f s)", before == failures ? "✓" : "✗", name, -start.timeIntervalSinceNow))
        }
        print("\(checked) checks, \(failures) failed")
        exit(failures == 0 ? 0 : 1)
    }

    static func dates() throws {
        let calendar = Calendar(identifier: .gregorian)
        for step in 0..<3000 { // The own calendar must agree with that of the system, also around clock changes.
            let date = Date(timeIntervalSince1970: Double(step) * 1_234_567 - 1_000_000_000), t = WallTime(date)
            let c = calendar.dateComponents([.year, .month, .day, .hour, .minute, .second, .weekday], from: date)
            check(t == WallTime(c.year!, c.month!, c.day!, c.hour!, c.minute!, c.second!) && (t.weekday + 1) % 7 + 1 == c.weekday!, "\(date)")
            check(abs(t.date.timeIntervalSince(date)) <= 3600)
        }
        let d = day(2024, 3, 5, 14, 7)
        same(DateFormats.format(d, DateFormats.patterns[0], dutch), "5 maart 2024")
        same(DateFormats.format(d, DateFormats.patterns[1], dutch), "dinsdag 5 maart 2024")
        same(DateFormats.format(d, "dd/MM/yyyy", dutch), "05-03-2024")
        same(DateFormats.format(d, "h:mm tt", english), "2:07 PM")
        same(DateFormats.format(d, "ddd d MMM yy HH'h'", english), "Tue 5 Mar 24 14h")
        same(DateFormats.format(d, "t", dutch), "14:07")
        check(DateFormats.patterns.map { DateFormats.format(d, $0, dutch) }.contains("05/03/2024"))
        for bad in ["", "Q", "'open", "%"] { same(DateFormats.format(d, bad, english), "5 March 2024"); check(!DateFormats.isValid(bad)) }
        for (name, expected) in [("IMG_20240131_142530.jpg", day(2024, 1, 31, 14, 25, 30)), ("PXL_20240131_142530123.jpg", day(2024, 1, 31, 14, 25, 30)), ("IMG-20240131-WA0007.jpg", day(2024, 1, 31)),
                                 ("WhatsApp Image 2024-01-31 at 14.25.30.jpeg", day(2024, 1, 31, 14, 25, 30)), ("Screenshot 2024-01-31 142530.png", day(2024, 1, 31, 14, 25, 30)), ("2024-01-31.png", day(2024, 1, 31)),
                                 ("IMG_20240131_0012.jpg", day(2024, 1, 31)), ("20240231.jpg", nil), ("DSC_120240131.jpg", nil), ("holiday.jpg", nil)] as [(String, Date?)] {
            same(ImageScanner.dateFromFileName(name), expected)
        }
        let moment = Date(timeIntervalSince1970: 1_706_707_530.123)
        near(NetDate.parse(NetDate(moment).text)!.timeIntervalSince(moment), 0, 1e-6)
        same(NetDate(day(2024, 1, 31, 14, 25, 30), zone: false).text, "2024-01-31T14:25:30")
        same(NetDate.parse("2024-01-31T14:25:30.5+02:00"), Date(timeIntervalSince1970: 1_706_703_930.5))
        same(NetDate.parse("2024-01-31T14:25:30Z"), Date(timeIntervalSince1970: 1_706_711_130))
        for bad in ["", "2024", "2024-13-01", "yesterday"] { same(NetDate.parse(bad), nil) }
    }

    static func sequence() {
        func names(_ i: [ImageItem], _ s: TimelapseSettings = .init(), _ filter: Bool = false) -> String { SequenceBuilder.build(i, s, filter: filter).map(\.path).joined(separator: " ") }
        var s = TimelapseSettings()
        let images = [item("b", day(2024, 2, 1)), item("c", day(2024, 3, 1)), item("a", day(2024, 1, 1))]
        same(names(images), "a b c")
        s.order = .newestFirst
        same(names(images, s), "c b a")
        same(names([item("img10"), item("img9")]), "img9 img10")
        let hours = [item("a", day(2024, 1, 1, 8)), item("b", day(2024, 1, 1, 18)), item("c", day(2024, 1, 2, 8))]
        s.thinning = .onePerDay
        same(names(hours, s), "c a")
        s.order = .oldestFirst
        same(names(hours, s), "a c")
        let range = [item("a", day(2024, 1, 1)), item("b", day(2024, 1, 2, 23, 59)), item("c", day(2024, 1, 3)), item("d", day(2024, 1, 2))]
        for (i, score) in zip(range, [0.7, 0.7, 0.7, 0.5]) { i.similarity = score }
        s = TimelapseSettings()
        s.toDate = day(2024, 1, 2)
        same(names(range, s, true), "a b")
        same(names(range, s), "a d b")
        range[0].manual = .exclude
        same(names(range, s, true), "b")
    }

    static func timeline() {
        func days(_ d: Int...) -> [ImageItem] { d.map { item("\($0).jpg", day(2024, 1, 1).addingTimeInterval(Double($0) * 86400)) } }
        func durations(_ t: Timeline) -> [Double] { (0..<t.count).map { ($0 + 1 < t.count ? t.start(of: $0 + 1) : t.end) - t.start(of: $0) } }
        var s = TimelapseSettings()
        (s.secondsPerImage, s.endHoldSeconds) = (0.1, 0.5)
        var t = Timeline(count: 3, s)
        near(t.duration, 0.8)
        let shown = (0..<t.frameCount(30)).map { t.at(Double($0) / 30).index }
        same((0..<3).map { i in shown.count { $0 == i } }, [3, 3, 18])
        (s.secondsPerImage, s.endHoldSeconds, s.transition, s.transitionSeconds) = (1, 0, .crossfade, 0.5)
        t = Timeline(count: 2, s)
        same(t.at(0.5), TimelinePosition())
        near(t.at(0.75).blend, 0.5)
        for time in [1, 1.9, 99] { same(t.at(time), TimelinePosition(index: 1)) }
        same(Timeline(count: 0, s).duration, 0)

        s.transition = .none
        same(durations(Timeline(days(0, 1, 2, 5, 6), s)), [1, 1, 1, 1, 1])
        s.dateTiming = true
        var d = durations(Timeline(days(0, 1, 2, 5, 6), s))
        near(d[2] / d[0], 3)
        near(d.reduce(0, +), 5)
        near(durations(Timeline(days(6, 5, 2, 1, 0), s))[1], d[2])
        s.longestGap = 3
        d = durations(Timeline(days(0, 1, 2, 3, 4, 5, 6, 400, 401, 402), s))
        near(d[6], 3)
        near(d.reduce(0, +), 10)
        check(d.allSatisfy { (0.2...3.001).contains($0) })
        same(durations(Timeline(days(4, 4, 4), s)), [1, 1, 1])
        (s.longestGap, s.transition, s.transitionSeconds) = (4, .crossfade, 0.8)
        t = Timeline(days(0, 1, 100, 200, 300), s)
        check(stride(from: 0, to: t.duration, by: 0.01).allSatisfy { (0...1).contains(t.at($0).blend) })
        check(t.at(t.start(of: 1) - 0.001).blend > 0.9)
        same(t.at(t.start(of: 1)).blend, 0)
    }

    static func settings() throws {
        var s = TimelapseSettings()
        (s.secondsPerImage, s.order, s.fromDate, s.stamp.color) = (2.5, .newestFirst, day(2024, 5, 6), RGBA(0xC801_0203))
        let json = try Json.data(s)
        same(TimelapseSettings.from(json: json), s)
        check(String(decoding: json, as: UTF8.self).contains("\"#C8010203\""))
        let bad = #"{"SecondsPerImage":-1,"Resolution":99,"Stamp":{"DateFormatIndex":500,"CustomDateFormat":null,"X":7,"Size":-3,"Template":""}}"#
        let repaired = TimelapseSettings.from(json: Data(bad.utf8))
        same(repaired.secondsPerImage, 0.05)
        same(repaired.resolution, .p1080)
        same(repaired.stamp.dateFormatIndex, DateFormats.customIndex)
        check(!repaired.stamp.customDateFormat.isEmpty)
        check(repaired.stamp.x == 1 && repaired.stamp.size == 1.5 && repaired.stamp.template == "{date}")
        same(TimelapseSettings.from(json: Data("not json".utf8)).secondsPerImage, 0.5)
        var app = AppSettings()
        (app.theme, app.language, app.exportFolder, app.defaults.secondsPerImage) = (.dark, .dutch, "/x", 2)
        same(AppSettings.from(json: try Json.data(app)), app)
        same(AppSettings.from(json: Data(#"{"Theme":42,"Defaults":null}"#.utf8)).theme, .system)
        for a in AspectRatio.allCases { for r in Resolution.allCases { for c in VideoCodec.allCases {
            (s.aspectRatio, s.resolution, s.codec) = (a, r, c)
            check(Int(s.frameSize.width) % 2 == 0 && Int(s.frameSize.height) % 2 == 0 && s.bitrate >= 1_000_000, "\(a) \(r)")
        } } }
    }

    static func texts() {
        for dutch in [false, true] {
            L.dutch = dutch
            func labels<T: Choice>(_: T.Type, _ l: [String]) { check(Set(l).count == T.allCases.count, "\(T.self) \(l)") }
            labels(SortOrder.self, L.orders); labels(DateSource.self, L.dateSources); labels(Thinning.self, L.thinnings); labels(MatchMode.self, L.matchModes)
            var preview = TimelapseSettings()
            preview.order = .newestFirst
            preview.secondsPerImage = 0.05
            preview.alignZoom = 125
            preview.stamp.template = "Garden {day}"
            let rows = settingsPreview(preview).flatMap(\.rows)
            same(rows.count, TimelapseSettings.fields.count + StampStyle.fields.count - 1)
            check(rows.contains { $0 == (L.order, L.orders[1]) })
            check(rows.contains { $0 == (L.secondsPerImage, dutch ? "0,05" : "0.05") })
            check(rows.contains { $0.1 == "125%" } && rows.contains { $0.1 == "Garden {day}" })
            check(rows.allSatisfy { !$0.0.isEmpty && !$0.1.isEmpty && !$0.0.contains("{0}") })
            labels(Transition.self, L.transitions); labels(FitMode.self, L.fits); labels(BackgroundColor.self, L.backgrounds); labels(AppTheme.self, L.themes)
            labels(AspectRatio.self, L.aspectRatios); labels(VideoQuality.self, L.qualities); labels(VideoCodec.self, L.codecs)
        }
        L.dutch = false
        same(L.format("{0} of {1}, {0} {x}", 3, "4"), "3 of 4, 3 {x}")
    }

    static func images() throws {
        let dir = TestFolder(), taken = day(2021, 7, 14, 23, 30, 5)
        dir.save("a.jpg", 20, 10, taken: taken) { _, _ in (200, 0, 0) }
        dir.save("IMG_20200102_030405.png", 20, 10) { _, _ in (0, 200, 0) }
        dir.folder("sub")
        dir.save("sub/#100% x.jpg", 20, 10) { _, _ in (0, 0, 200) }
        dir.write("broken.jpg", "not an image")
        dir.write("notes.txt", "ignored")
        let flat = try ImageScanner.readAll(ImageScanner.list(dir.path, recursive: false), token: Token())
        same([flat.images.count, flat.unreadable], [2, 1])
        same(flat.images.first { $0.name == "a.jpg" }?.date(.auto), taken)
        same(flat.images.first { $0.name.hasPrefix("IMG") }?.date(.auto), day(2020, 1, 2, 3, 4, 5))
        same(try ImageScanner.readAll(ImageScanner.list(dir.path, recursive: true), token: Token()).images.count, 3)
        check((try? ImageScanner.list(dir.file("nowhere"), recursive: false)) == nil)

        // Orientation 6: rotate 90 degrees clockwise for display, so the left side ends up on top.
        let turned = dir.save("r.jpg", 400, 200, orientation: 6) { x, _ in x < 200 ? (255, 0, 0) : (0, 0, 255) }
        let fit = ImageLoader.load(turned, frame: CGSize(width: 100, height: 100), fit: .fit)!
        same(fit.extent.size, CGSize(width: 50, height: 100))
        same(ImageLoader.load(turned, frame: CGSize(width: 100, height: 100), fit: .fill)!.extent.size, CGSize(width: 100, height: 200))
        let px = reader(fit, 50, 100)
        close(px(25, 10), (255, 0, 0), 12)
        close(px(25, 90), (0, 0, 255), 12)
        for name in ["x.heic", "x.tiff", "x.bmp", "x.gif"] {
            let image = ImageLoader.load(dir.save(name, 64, 64) { _, _ in (120, 60, 200) }, frame: CGSize(width: 64, height: 64), fit: .fit)
            check(image != nil, name)
            if let image { close(reader(image, 64, 64)(32, 32), (120, 60, 200), 8) }
        }
    }

    // A house-like scene; light and shift simulate another time of day and a moved camera.
    static func scene(_ light: Double = 1, _ shift: Int = 0) -> (Int, Int) -> RGB {
        { x, y in
            let x = x + shift
            var c: RGB = y < 120 ? (120, 170, 230) : (70, 130, 60)
            if x > 100 && x < 200 && y > 80 && y < 180 { c = (170, 90, 70) }
            if y > 40 && y <= 80 && abs(Double(x - 150)) < Double(y - 40) * 1.5 { c = (90, 40, 40) }
            if x > 135 && x < 160 && y > 130 && y < 180 { c = (50, 40, 30) }
            if x > 260 && x < 275 && y > 90 && y < 180 { c = (80, 60, 40) }
            if (x - 267) * (x - 267) + (y - 80) * (y - 80) < 900 { c = (40, 100, 40) }
            return (Int(Double(c.r) * light), Int(Double(c.g) * light), Int(Double(c.b) * light))
        }
    }

    static func similarity() throws {
        let dir = TestFolder()
        let items = [item(dir.save("ref.jpg", 320, 240, scene())), item(dir.save("same.jpg", 320, 240, scene())), item(dir.save("dusk.jpg", 320, 240, scene(0.45))), item(dir.save("moved.jpg", 320, 240, scene(0.9, 12))),
                     item(dir.save("stripes.jpg", 320, 240) { x, y in (x + y) / 20 % 2 == 0 ? (240, 200, 40) : (120, 20, 120) }),
                     item(dir.save("circle.jpg", 320, 240) { x, y in (x - 160) * (x - 160) + (y - 120) * (y - 120) < 8000 ? (230, 230, 230) : (30, 30, 30) })]
        for (i, f) in zip(items, try SimilarityScorer.features(items.map(\.path), progress: nil, token: Token())) { i.features = f }
        SimilarityScorer.score(items, [items[0]], .balanced, useLocation: true)
        let s = items.map { $0.similarity ?? -1 }
        check(s[1] > 0.98 && s[2] > 0.6 && s[3] > 0.6 && s[4] < 0.5 && s[5] < 0.5, "\(s)")
        let copy = ImageFeatures(data: items[2].features!.data)
        near(copy.compare(to: items[0].features!, .balanced), s[2], 0.002)
        same(copy.data.count, ImageFeatures.byteCount)
        SimilarityScorer.score(items, [items[0], items[5]], .balanced, useLocation: true)
        check(items[5].similarity! > 0.98)
        SimilarityScorer.score(items, [], .balanced, useLocation: true)
        check(items.allSatisfy { $0.similarity == nil })
    }

    static func location() {
        let dir = TestFolder(), here = GeoPoint(51.7, 5.37, 15)
        func at(_ name: String, _ shift: Int, _ place: GeoPoint?) -> ImageItem {
            let i = ImageItem(path: dir.save(name, 160, 120) { x, y in ((x + shift) / 20 % 2 * 200, y, 40) }, location: place)
            i.features = ImageFeatures.compute(i.path)
            return i
        }
        let reference = at("r.png", 0, here), near = at("n.png", 9, GeoPoint(51.7, 5.37, 16)), far = at("f.png", 9, GeoPoint(51.71, 5.37, 15)), unknown = at("u.png", 9, nil)
        func score(_ i: ImageItem, _ use: Bool) -> Double { SimilarityScorer.compare(reference, i, .balanced, useLocation: use) }
        same(score(unknown, true), score(near, false))
        check(score(near, true) > score(unknown, true) && score(unknown, true) > score(far, true))
        check((11...11.3).contains(here.distance(to: GeoPoint(51.7001, 5.37, 15))))
        let place = ImageScanner.read(dir.save("gps.jpg", 64, 48, location: GeoPoint(51.5, -5.25, 12)) { x, y in (x, y, 0) })?.location
        check(place != nil && abs(place!.latitude - 51.5) < 1e-4 && abs(place!.longitude + 5.25) < 1e-4 && abs(place!.altitude! - 12) < 0.01, "\(String(describing: place))")
        same(ImageScanner.read(dir.save("none.jpg", 64, 48) { x, y in (x, y, 0) })?.location, nil)
    }

    static func dng() throws {
        let dir = TestFolder(), path = saveDng(dir, "é.dng")
        for width in [960, 240] {
            let image = try ImageLoader.decode(path) { Double(width) / max($0, $1) }, pixels = Pixels(image)!
            check(abs(pixels.width - width) <= width / 20, "\(pixels.width)")
            for band in 0..<3 {
                let i = (pixels.height / 2 * pixels.width + Int((Double(band) + 0.5) * Double(pixels.width) / 3)) * 4
                let rgb = [pixels.data[i + 2], pixels.data[i + 1], pixels.data[i]]
                check(rgb[band] == rgb.max()! && rgb[band] > 150 && rgb.sorted()[1] < 130, "band \(band): \(rgb)")
            }
        }
        let turned = try ImageLoader.decode(saveDng(dir, "a.dng", orientation: 6)) { _, _ in 1 }
        check(turned.height > turned.width)
        let read = ImageScanner.read(path)
        same(read?.dateTaken, day(2024, 5, 6, 7, 8, 9))
        same(read?.location, GeoPoint(-33.5, 5.5, 12.5))
        dir.write("text.dng", "This is not a photo at all.")
        dir.write("empty.dng", "")
        try Data([0x49, 0x49, 42, 0, 255, 255, 255, 127]).write(to: dir.url("header.dng"))
        for name in ["text.dng", "empty.dng", "header.dng"] { check(ImageScanner.read(dir.file(name)) == nil, name) }
    }

    static func pairs() async throws {
        let shot = day(2024, 5, 6, 7, 8, 9)
        func jpeg(_ dir: TestFolder, _ name: String, _ taken: Date? = nil) { dir.save(name, 60, 40, taken: taken) { _, _ in (200, 0, 0) } }
        func names(_ dir: TestFolder, _ p: Project) -> [String] { p.images.map { String($0.path.dropFirst(dir.path.count + 1)) }.sorted { $0.lowercased() < $1.lowercased() } }
        func add(_ dir: TestFolder, _ sources: String...) async throws -> Project {
            let p = Project()
            _ = try await p.add(sources.map { let path = $0.isEmpty ? dir.path : dir.file($0); return PhotoSource(path: path, isFolder: ImageScanner.isFolder(path), includeSubfolders: true) })
            return p
        }
        var dir = TestFolder()
        jpeg(dir, "a.JPG")
        saveDng(dir, "a.DNG"); saveDng(dir, "b.dng")
        jpeg(dir, "c.jpg")
        same(names(dir, try await add(dir, "")), ["a.JPG", "b.dng", "c.jpg"])
        same(names(dir, try await add(dir, "a.DNG", "b.dng", "a.JPG")), ["a.JPG", "b.dng"])
        same(names(dir, try await add(dir, "a.DNG")), ["a.DNG"])

        dir = TestFolder()
        dir.folder("raw"); dir.folder("jpg")
        for name in ["same", "reused", "undated"] { saveDng(dir, "raw/\(name).dng") }
        jpeg(dir, "jpg/SAME.jpg", shot)
        jpeg(dir, "jpg/reused.jpg", shot.addingTimeInterval(86400))
        jpeg(dir, "jpg/undated.jpg")
        same(names(dir, try await add(dir, "")), ["jpg/reused.jpg", "jpg/SAME.jpg", "jpg/undated.jpg", "raw/reused.dng", "raw/undated.dng"])

        dir = TestFolder()
        saveDng(dir, "a.dng"); saveDng(dir, "b.dng")
        let p = try await add(dir, ""), a = p.images.first { $0.name == "a.dng" }!
        (a.manual, a.locked, a.accepted, a.similarity) = (.exclude, true, true, 0.8)
        jpeg(dir, "a.jpg", shot)
        var result = try await p.checkForNew()
        same([result.added.count, result.replaced], [0, 1])
        same(names(dir, p), ["a.jpg", "b.dng"])
        let new = p.images.first { $0.name == "a.jpg" }!
        check(new.manual == .exclude && new.locked && new.accepted && new.similarity == 0.8 && new.batch == 1)
        result = try await p.checkForNew()
        same([result.added.count, result.replaced], [0, 0])

        dir = TestFolder()
        saveDng(dir, "a.dng")
        dir.write("a.jpg", "damaged")
        same(names(dir, try await add(dir, "")), ["a.dng"])
    }

    // Two clearly different scenes; the shift gives each photo of a scene a slightly different picture.
    static func view(_ dir: TestFolder, _ name: String, _ match: Bool, _ shift: Int, _ d: Int) {
        dir.save(name, 160, 120, taken: day(2024, 1, d)) { x, y in match ? ((x + shift) / 20 % 2 * 200, 40, 40) : (30, (x + y + shift) / 25 % 2 * 220, 60) }
    }
    static func start() async throws -> (Project, TestFolder) {
        let dir = TestFolder(), p = Project(name: "Test")
        view(dir, "a.png", true, 0, 1); view(dir, "b.png", true, 1, 2); view(dir, "x.png", false, 0, 3)
        _ = try await p.add([PhotoSource(path: dir.path, isFolder: true, includeSubfolders: false)])
        p.references = [p.images.first { $0.name == "a.png" }!]
        try await p.compare()
        return (p, dir)
    }
    static func names(_ p: Project) -> String { p.sequence().map { String($0.name.prefix(1)) }.sorted().joined(separator: " ") }

    static func project() async throws {
        var (p, dir) = try await start()
        same(names(p), "a b")
        same(p.lockedCount, 0)
        view(dir, "c.png", true, 1, 4); view(dir, "y.png", false, 2, 5)
        same(try await p.checkForNew().added.count, 2)
        same(try await p.compare(), 2) // Only the two new photos are computed.
        same(names(p), "a b c")
        same(p.lockedCount, 3)
        same(p.images.filter(p.isNew).map(\.name).sorted(), ["c.png", "y.png"])

        // Locked photos ignore new options until they are analyzed again.
        (p, dir) = try await start()
        p.lock()
        p.settings.similarityThreshold = 100
        p.references = [p.images.first { $0.name == "x.png" }!]
        same(try await p.compare(), 0)
        same(names(p), "a b")
        p.settings.similarityThreshold = 90
        await p.unlock()
        same(try await p.compare(), 0)
        same(names(p), "x")

        // Changed files are noticed.
        (p, dir) = try await start()
        p.images.first { $0.name == "x.png" }!.manual = .exclude
        try await Task.sleep(for: .milliseconds(20))
        view(dir, "b.png", false, 0, 2)
        await p.unlock()
        same(try await p.compare(), 1)
        same(names(p), "a")

        // Choices by hand win.
        (p, dir) = try await start()
        p.images.first { $0.name == "x.png" }!.manual = .include
        p.images.first { $0.name == "a.png" }!.manual = .exclude
        p.lock()
        await p.unlock()
        try await p.compare()
        same(names(p), "b x")
        same(p.rejected().map(\.name), ["a.png"])

        // Saving and loading.
        (p, dir) = try await start()
        let data = TestFolder(), store = ProjectStore(root: data.url("Projects"))
        (p.settings.stamp.fontFamily, p.settings.stamp.x) = ("Consolas", 0.25)
        try store.save(p)
        let list = store.list()
        check(list.projects.count == 1 && list.projects[0].name == "Test" && list.projects[0].selected == 2 && list.projects[0].total == 3)
        let loaded = try store.load(p.id)
        same(names(loaded), "a b")
        same(loaded.lockedCount, 3)
        same(loaded.settings, p.settings)
        same(loaded.images.map(\.dateTaken), p.images.map(\.dateTaken))
        view(dir, "c.png", true, 1, 6)
        _ = try await loaded.checkForNew()
        same(try await loaded.compare(), 1) // Fingerprints were saved too.
        same(names(loaded), "a b c")
        try store.save(loaded)
        try Data("{".utf8).write(to: store.folder(p.id).appending(path: "project.json"))
        try Data("{".utf8).write(to: store.folder(p.id).appending(path: "summary.json"))
        same(store.list().damaged, 1)
        try store.delete(p.id)
        same(try FileManager.default.contentsOfDirectory(atPath: store.root.path), [])
        check(FileManager.default.fileExists(atPath: dir.file("a.png")))

        // Photos on a drive that is not connected are not rejected.
        (p, dir) = try await start()
        p.lock()
        try FileManager.default.removeItem(atPath: dir.path)
        await p.refreshMissing()
        check(p.images.allSatisfy(\.missing) && p.sequence().isEmpty && p.rejected().isEmpty)
        same(p.images.count { $0.accepted }, 2)
        same(try await p.checkForNew().unavailable.count, 1)

        // Cancelling leaves the project unchanged.
        (p, dir) = try await start()
        view(dir, "c.png", true, 1, 4)
        let token = Token()
        token.cancel()
        do { _ = try await p.checkForNew(token: token); check(false) } catch is CancellationError {}
        same([p.images.count, p.batch, p.lockedCount], [3, 1, 0])
    }

    /// A project as the Windows app writes it.
    static func windowsFiles() throws {
        let json = #"""
        {"Id":"0f8fad5b-d9cb-469f-a165-70867728950e","Name":"Huis","Created":"2024-06-01T10:00:00.1234567+02:00","Modified":"2024-06-02T10:00:00+02:00","Batch":2,
         "Sources":[{"Path":"C:\\Foto's","IsFolder":true,"IncludeSubfolders":false}],
         "Images":[{"Path":"C:\\Foto's\\a.jpg","DateTaken":"2024-01-31T14:25:30","FileNameDate":null,"FileCreated":"2024-02-01T00:00:00+01:00","FileModified":"2024-02-01T00:00:00+01:00","FileSize":12,
           "Location":{"Latitude":51.7,"Longitude":5.3,"Altitude":null},"Similarity":0.8,"Locked":true,"Accepted":true,"Manual":1,"Batch":2,"AlignChecked":true,"Pose":{"Re":1,"Im":0.1,"X":0.2,"Y":0.3}}],
         "References":[],"Settings":{"SecondsPerImage":0.25,"FromDate":"2024-01-01T00:00:00+01:00","Stamp":{"Color":"#C8010203"}}}
        """#
        let p = try JSONDecoder().decode(Project.self, from: Data(json.utf8)), i = p.images[0]
        same(i.dateTaken, day(2024, 1, 31, 14, 25, 30))
        check(i.manual == .include && i.pose == AlignPose(re: 1, im: 0.1, x: 0.2, y: 0.3) && i.location == GeoPoint(51.7, 5.3, nil) && i.similarity == 0.8)
        check(p.settings.secondsPerImage == 0.25 && p.settings.stamp.color == RGBA(0xC801_0203) && p.settings.fromDate != nil && p.sources[0].isFolder)
        let object = try JSONSerialization.jsonObject(with: Json.data(p)) as! [String: Any], image = (object["Images"] as! [[String: Any]])[0]
        same(image["DateTaken"] as? String, "2024-01-31T14:25:30")
        same(image["Manual"] as? Int, 1)
    }

    static func backupProject(_ dir: TestFolder) async throws -> Project {
        dir.folder("one"); dir.folder("two")
        dir.save("one/a.png", 40, 30, taken: day(2024, 1, 1)) { x, _ in (x * 6, 0, 0) }
        dir.save("two/a.png", 40, 30, taken: day(2024, 1, 2)) { x, _ in (0, x * 6, 0) }
        dir.save("two/b.png", 44, 30, taken: day(2024, 1, 3)) { x, _ in (0, 0, x * 5) }
        try FileManager.default.setAttributes([.modificationDate: day(2020, 2, 3, 4, 5, 6)], ofItemAtPath: dir.file("one/a.png"))
        let p = Project(name: "House: north")
        _ = try await p.add(["one", "two"].map { PhotoSource(path: dir.file($0), isFolder: true, includeSubfolders: false) })
        let b = p.images.first { $0.name == "b.png" }!
        p.references = [b]
        b.manual = .include
        p.settings.secondsPerImage = 0.7
        return p
    }

    static func backup() async throws {
        var dir = TestFolder(), p = try await backupProject(dir)
        let before = p.images.map(\.path), bytes = before.map { FileManager.default.contents(atPath: $0) }, file = dir.url("x.timelapse")
        var result = try await ProjectBackup.save(p, to: file)
        same([result.photos, result.missing], [3, 0])
        same(p.images.map(\.path), before) // The project itself does not change.
        let list = Process()
        (list.executableURL, list.arguments, list.standardOutput) = (URL(fileURLWithPath: "/usr/bin/unzip"), ["-tq", file.path], Pipe())
        try list.run()
        list.waitUntilExit()
        same(list.terminationStatus, 0) // Other programs can read it too.
        for name in ["one", "two"] { try FileManager.default.removeItem(atPath: dir.file(name)) }
        dir.folder("restored")
        let restored = try ProjectBackup.restore(file, into: dir.url("restored"))
        check(restored.id != p.id && restored.name == "House: north" && restored.settings.secondsPerImage == 0.7)
        same(restored.images.map { FileManager.default.contents(atPath: $0.path) }, bytes)
        check(restored.images.allSatisfy { $0.path.hasPrefix(dir.file("restored/House_ north/")) })
        let b = restored.images.first { $0.name == "b.png" }!
        check(b.manual == .include && restored.references[0].path == b.path)
        check(restored.images.contains { ImageScanner.fileInfo($0.path)?.modified == day(2020, 2, 3, 4, 5, 6) })
        same(try await restored.checkForNew().added.count, 0)
        let again = try ProjectBackup.restore(file, into: dir.url("restored")) // A second restore must not touch the first one.
        check(again.images[0].path.hasPrefix(dir.file("restored/House_ north (2)/")))

        dir = TestFolder()
        p = try await backupProject(dir)
        try FileManager.default.removeItem(atPath: dir.file("two/b.png"))
        result = try await ProjectBackup.save(p, to: dir.url("x.timelapse"))
        same([result.photos, result.missing], [2, 1])
        let less = try ProjectBackup.restore(dir.url("x.timelapse"), into: URL(fileURLWithPath: dir.path))
        same([less.images.count, less.references.count, p.images.count], [2, 0, 3])

        dir = TestFolder()
        p = try await backupProject(dir)
        dir.write("x.timelapse", "old")
        let token = Token()
        do { _ = try await ProjectBackup.save(p, to: dir.url("x.timelapse"), progress: { _, _ in token.cancel() }, token: token); check(false) } catch is CancellationError {}
        same(dir.read("x.timelapse"), "old")
        same(dir.partials, [])
        same(["a?b.", "CON.txt", " ", "é"].map(ProjectBackup.windowsName), ["a_b", "_CON.txt", "Timelapse", "é"])
    }

    static func smallBackup() async throws {
        let dir = TestFolder(), p = try await backupProject(dir)
        dir.save("ref.png", 50, 30, taken: day(2023, 1, 1)) { x, _ in (x * 5, 9, 0) } // Not one of the photos.
        p.references = [ImageScanner.read(dir.file("ref.png"))!, p.images.first { $0.name == "b.png" }!]
        for i in p.images {
            (i.similarity, i.accepted, i.locked) = (0.5, i.path == dir.file("one/a.png"), true)
            i.manual = i.name == "b.png" ? .exclude : .none
        }
        same(p.sequence().map(\.path), [dir.file("one/a.png")])

        func size(_ files: String...) -> ProjectBackup.Size { .init(photos: files.count, bytes: files.reduce(0) { $0 + ImageScanner.fileInfo(dir.file($1))!.size }) }
        let (all, selected) = try await ProjectBackup.measure(p)
        same(all, size("one/a.png", "two/a.png", "two/b.png", "ref.png"))
        same(selected, size("one/a.png", "two/b.png", "ref.png"))

        let file = dir.url("x.timelapse")
        var result = try await ProjectBackup.save(p, to: file, onlySelected: true)
        same([result.photos, result.missing, p.images.count], [3, 0, 3])
        check((selected.bytes...selected.bytes + 5000).contains(ImageScanner.fileInfo(file.path)!.size))
        dir.folder("restored")
        let restored = try ProjectBackup.restore(file, into: dir.url("restored"))
        same(restored.sequence().map { FileManager.default.contents(atPath: $0.path) }, [FileManager.default.contents(atPath: dir.file("one/a.png"))])
        same([restored.images.count, restored.references.count], [1, 2])
        check(restored.references.allSatisfy { FileManager.default.fileExists(atPath: $0.path) })
        same(try await restored.checkForNew().added.count, 0) // Reference images do not join the timelapse.

        try FileManager.default.removeItem(atPath: dir.file("one/a.png"))
        await p.refreshMissing()
        result = try await ProjectBackup.save(p, to: file, onlySelected: true)
        same([result.photos, result.missing], [2, 1])
        same(try await ProjectBackup.measure(p).selected.photos, 2)
    }

    static func duplicate() async throws {
        let (p, dir) = try await start(), data = TestFolder(), store = ProjectStore(root: data.url("Projects"))
        p.images.first { $0.name == "b.png" }!.manual = .exclude
        p.settings.secondsPerImage = 3
        try store.save(p)
        let copy = try store.load(store.duplicate(p.id, name: "Test (2)"))
        check(copy.id != p.id && copy.name == "Test (2)" && copy.settings.secondsPerImage == 3 && names(copy) == "a")
        same(copy.images.map(\.path), p.images.map(\.path))
        check(copy.images.allSatisfy { $0.features != nil }) // Nothing has to be analyzed again.
        copy.settings.secondsPerImage = 1
        try store.save(copy)
        same(try store.load(p.id).settings.secondsPerImage, 3)
        try store.delete(copy.id)
        same(store.list().projects.map(\.name), ["Test"])
        withExtendedLifetime(dir) {}
        for (name, expected, others) in [("Garden", "Garden (2)", []), ("Garden (2)", "Garden (3)", ["Garden (2)"]), ("Garden", "Garden (4)", ["garden (2)", "Garden (3)"]),
                                         ("Garden (2024)", "Garden (2024) (2)", []), ("(2)", "(2) (2)", [])] {
            same(ProjectStore.duplicateName(name, used: [name] + others), expected)
        }
    }

    static func undo() {
        var h = History("a")
        h.record("b")
        h.record("b") // No change, no step.
        h.record("c")
        same(h.undo("c"), "b"); same(h.undo("b"), "a"); same(h.undo("a"), nil); same(h.redo("a"), "b")
        h.record("d") // Another way forward, so "c" is gone.
        check(!h.canRedo)
        same(h.undo("d"), "b")

        h = History("0")
        for (now, kind, time) in [("1", "size", 0), ("2", "size", 0.9), ("3", "size", 1.8), ("4", "color", 1.9), ("5", "color", 5)] { h.record(now, kind: kind, time: time) }
        same(h.undo("5"), "4"); same(h.undo("4"), "3"); same(h.undo("3"), "0")
        h.record("1", kind: "size", time: 6)
        h.record("0", kind: "size", time: 6.1) // Back where it started.
        check(!h.canUndo)

        h = History("0")
        for i in 1...500 { h.record("\(i)") }
        var steps = 0, now = "500"
        while let earlier = h.undo(now) { (now, steps) = (earlier, steps + 1) }
        same(steps, 100)

        var a = TimelapseSettings(), b = a
        b.order = .newestFirst
        same(b.changes(from: a), "order")
        a = b
        (b.stamp.size, b.loop) = (9, !b.loop)
        same(Set(b.changes(from: a).split(separator: ",")), ["stamp", "loop"])
    }

    static func undoProject() async throws {
        let one = TestFolder(), two = TestFolder()
        view(one, "a.png", true, 0, 1); view(one, "b.png", true, 1, 2); view(two, "c.png", true, 2, 3)
        let p = Project(name: "First")
        _ = try await p.add([PhotoSource(path: one.path, isFolder: true, includeSubfolders: false)])
        var h = History(ProjectState(p))
        func step() { h.record(ProjectState(p, previous: h.current)) }
        p.images.first { $0.name == "a.png" }!.manual = .exclude; step()
        p.name = "Second"; step()
        (p.settings.secondsPerImage, p.settings.stamp.size) = (2, 9); step()
        p.references = [p.images.first { $0.name == "b.png" }!]
        try await p.compare(); step()
        _ = try await p.add([PhotoSource(path: two.path, isFolder: true, includeSubfolders: false)])
        try await p.compare(); step()
        same([p.images.count, p.lockedCount], [3, 2])
        let final = ProjectState(p)

        func back() -> Bool { h.undo(ProjectState(p))!.restore(p) }
        check(back()) // The added folder.
        same([p.images.count, p.sources.count, p.lockedCount, p.batch], [2, 1, 0, 1])
        check(back()) // The reference image.
        same(p.references.count, 0)
        check(!back()) // Settings.
        same([p.settings.secondsPerImage, p.settings.stamp.size], [0.5, 5])
        _ = back()
        check(p.name == "First" && names(p) == "b")
        _ = back()
        check(names(p) == "a b" && !h.canUndo)
        while let next = h.redo(ProjectState(p)) { _ = next.restore(p) }
        same(ProjectState(p), final)
    }

    /// Photos that the app found stay, but only where they belong.
    static func undoFound() async throws {
        let one = TestFolder(), two = TestFolder(), p = Project()
        view(one, "a.png", true, 0, 1); view(two, "b.png", true, 1, 2)
        _ = try await p.add([PhotoSource(path: one.path, isFolder: true, includeSubfolders: false)])
        var h = History(ProjectState(p))
        p.settings.loop = false
        h.record(ProjectState(p))
        _ = try await p.add([PhotoSource(path: two.path, isFolder: true, includeSubfolders: true)])
        h.record(ProjectState(p))
        view(one, "c.png", true, 2, 3); two.folder("deep"); view(two, "deep/d.png", true, 3, 4)
        let found = try await p.checkForNew()
        h.rewrite { $0.with(found.placed) }
        h.refresh(ProjectState(p))
        same(names(p), "a b c d")
        _ = h.undo(ProjectState(p))!.restore(p)
        same(names(p), "a c") // The second folder left with everything in it.
        _ = h.undo(ProjectState(p))!.restore(p)
        check(names(p) == "a c" && p.settings.loop)
        while let next = h.redo(ProjectState(p)) { _ = next.restore(p) }
        same(names(p), "a b c d")
    }

    static func hostile() throws {
        func refused(_ dir: TestFolder, _ name: String, line: Int = #line) {
            dir.folder("target")
            do { _ = try ProjectBackup.restore(dir.url(name), into: dir.url("target")); check(false, name, line: line) } catch { check(error is ProjectBackup.Invalid, "\(error)", line: line) }
            same(try! FileManager.default.contentsOfDirectory(atPath: dir.file("target")), [], line: line)
        }
        func project(_ name: String) -> Data { Data(#"{"Id":"0f8fad5b-d9cb-469f-a165-70867728950e","Name":"..","Images":[{"Path":"\#(name.replacingOccurrences(of: "\\", with: "\\\\"))"}],"References":[],"Sources":[],"Settings":{}}"#.utf8) }
        for name in ["..\\evil.png", "../evil.png", "C:\\evil.png", "/evil.png", "evil.exe", "a.png:stream.png", ".png", ""] {
            let dir = TestFolder(), zip = try ZipWriter(dir.url("x.timelapse"))
            try zip.add("project.json", compressing: project(name))
            try zip.add("photos/" + name, compressing: Data("x".utf8))
            try zip.finish()
            refused(dir, "x.timelapse")
            same(try FileManager.default.contentsOfDirectory(atPath: dir.path).count, 2)
        }
        let dir = TestFolder()
        dir.write("text.timelapse", "hello")
        refused(dir, "text.timelapse")
        let zip = try ZipWriter(dir.url("zip.timelapse"))
        try zip.add("readme.txt", compressing: Data())
        try zip.finish()
        refused(dir, "zip.timelapse")
        // Every damaged byte must be refused or harmless, never a crash.
        let good = try ZipWriter(dir.url("good.timelapse"))
        try good.add("project.json", compressing: project("a.png"))
        try good.add("photos/a.png", compressing: Data(repeating: 7, count: 5000))
        try good.finish()
        let bytes = try Data(contentsOf: dir.url("good.timelapse"))
        same(try ProjectBackup.restore(dir.url("good.timelapse"), into: dir.url("target")).images.count, 1)
        for at in bytes.indices {
            var damaged = bytes
            damaged[at] ^= 0xFF
            try damaged.write(to: dir.url("bad.timelapse"))
            _ = try? ProjectBackup.restore(dir.url("bad.timelapse"), into: dir.url("target"))
        }
    }

    // Four places that a timelapse could be about; light, shift and an extra spot make photos of one place differ.
    static func place(_ dir: TestFolder, _ name: String, _ which: Int, _ n: Int, _ d: Int) {
        let light = [1, 0.6, 0.85, 0.7, 1.1][n % 5], shift = n % 4 * 3, spot = (n * 53 % 280, n * 31 % 200)
        dir.save(name, 320, 240, taken: day(2024, 1, d)) { x, y in
            if abs(x - spot.0) < 14 && abs(y - spot.1) < 14 { return (200, 60, 60) }
            var c: RGB
            switch which {
            case 0: return scene(light, shift)(x, y)
            case 1: c = x + shift + y < 230 ? (200, 170, 60) : x + shift - y > 120 ? (90, 40, 110) : (40, 90, 50)
            case 2: c = (x + shift - 160) * (x + shift - 160) + (y - 120) * (y - 120) < 7000 ? (210, 220, 220) : (40, 50, 60)
            default: c = x + shift < 90 || abs(x + shift - 235) < 25 ? (60, 160, 200) : (20, 40, 70)
            }
            c = (min(255, Int(Double(c.r) * light)), min(255, Int(Double(c.g) * light)), min(255, Int(Double(c.b) * light)))
            return c
        }
    }
    /// The photos of each place, as "place: count".
    static func places(_ sets: [[ImageItem]]) -> [String] { sets.map { s in Dictionary(grouping: s) { $0.name.prefix(1) }.map { "\($0.key): \($0.value.count)" }.sorted().joined(separator: ", ") } }
    static func folder(_ dir: TestFolder) -> PhotoSource { PhotoSource(path: dir.path, isFolder: true, includeSubfolders: false) }

    static func grouping() throws {
        let dir = TestFolder()
        var items: [ImageItem] = []
        for (which, count) in [(0, 9), (1, 6), (2, 4), (3, 2)] { for n in 0..<count { place(dir, "\(which)-\(n).jpg", which, n, 1 + n); items.append(item(dir.file("\(which)-\(n).jpg"))) } }
        items.append(item(dir.file("gone.jpg"))) // Has no fingerprint.
        for (i, f) in zip(items, try SimilarityScorer.features(items.map(\.path), progress: nil, token: Token())) { i.features = f }
        func find(_ minimum: Int, _ threshold: Double = 0.6, _ list: [ImageItem]? = nil) throws -> [Grouping.Group] { try Grouping.find(list ?? items, minimum: minimum, threshold: threshold, mode: .balanced, useLocation: true) }
        same(places(try find(2).map(\.images)), ["0: 9", "1: 6", "2: 4", "3: 2"])
        same(places(try find(4).map(\.images)), ["0: 9", "1: 6", "2: 4"])
        same(places(try find(5).map(\.images)), ["0: 9", "1: 6"])
        same(try find(10).count, 0)
        same(try find(2, 0.6, []).count, 0)
        same(try find(2, 0.6, [items[0]]).count, 0)
        same(places(try find(2, 0.6, items.reversed()).map(\.images)), ["0: 9", "1: 6", "2: 4", "3: 2"])
        for group in try find(2) {
            check(!group.references.isEmpty && Set(group.references).isSubset(of: group.images))
            SimilarityScorer.score(group.images, group.references, .balanced, useLocation: true)
            check(group.images.allSatisfy { $0.similarity! >= 0.6 })
        }
        // More photos than fit in one row of bits, of which many are the same.
        let many = (0..<200).map { n in let i = item("\(n)"); i.features = items[n % 21].features; return i }
        same(try find(2, 0.6, many).map(\.images.count).reduce(0, +), 200)
        same(try find(2, 0.6, many).count, 4)
        let token = Token()
        token.cancel()
        do { _ = try Grouping.find(items, minimum: 2, threshold: 0.6, mode: .balanced, useLocation: true, token: token); check(false) } catch is CancellationError {}
    }

    /// Several timelines are saved, and files with one timeline stay as they were.
    static func timelines() async throws {
        let (p, dir) = try await start(), other = TestFolder(), store = ProjectStore(root: TestFolder().url("Projects"))
        func keys(_ data: Data) throws -> Set<String> { Set((try JSONSerialization.jsonObject(with: data) as! [String: Any]).keys) }
        same(try keys(Json.data(p)), ["Id", "Name", "Created", "Modified", "Batch", "Sources", "Images", "References", "Settings"])
        same(p.title(p.current), "Timeline 1")

        let first = p.current
        p.addTimeline(ProjectTimeline())
        same(p.timelines.map(p.title), ["Timeline 1", "Timeline 2"])
        view(other, "d.png", false, 0, 4)
        _ = try await p.add([folder(other)])
        p.settings.secondsPerImage = 3
        try store.save(p)
        same([store.list().projects[0].timelines, store.list().projects[0].selected, store.list().projects[0].total], [2, 3, 4])
        same(store.list().projects[0].cover, other.file("d.png"))
        let loaded = try store.load(p.id)
        same(loaded.timelines.map { $0.sequence().map(\.name).sorted() }, [["a.png", "b.png"], ["d.png"]])
        check(loaded.current == loaded.timelines[1] && loaded.settings.secondsPerImage == 3 && loaded.timelines[0].settings.secondsPerImage == 0.5)
        check(loaded.timelines[0].images.allSatisfy { $0.features != nil && $0.locked })
        same(loaded.sources.count, 2)
        // Each folder belongs to its own timeline.
        view(dir, "c.png", true, 1, 6); view(other, "e.png", false, 1, 7)
        same(try await loaded.checkForNew().added.map(\.name).sorted(), ["c.png", "e.png"])
        same(loaded.timelines.map(\.images.count), [4, 2])

        // An older version of the app knows the first timeline only, at the place where it always was.
        let object = try JSONSerialization.jsonObject(with: Json.data(p)) as! [String: Any]
        same((object["Images"] as! [Any]).count, 3)
        same((object["Name"] as! String), "Test")

        p.remove(p.current)
        check(p.timelines == [first] && p.current == first)
        p.remove(first)
        same(p.timelines.count, 1) // The last one stays.
        let empty = Project()
        empty.addTimeline(ProjectTimeline())
        same(empty.timelines.map(\.name), ["Timeline 1"]) // Takes the place of the empty one.

        let copy = try store.load(store.duplicate(p.id, name: "Copy"))
        check(copy.id != p.id && copy.timelines.count == 2 && copy.current == copy.timelines[1])
        for damaged in [#""OtherTimelines":[{"Name":"x"}]"#, #""OtherTimelines":[null]"#, #""AutomaticSearch":{"Minimum":3}"#] {
            let text = String(decoding: try Json.data(first), as: UTF8.self).replacingOccurrences(of: "\"Name\" : \"\"", with: #""Name":"x","Id":"0f8fad5b-d9cb-469f-a165-70867728950e",\#(damaged)"#)
            check((try? JSONDecoder().decode(Project.self, from: Data(text.utf8))) == nil, damaged)
        }
    }

    /// Two places with enough photos, one with too few.
    static func automaticProject() async throws -> (Project, TestFolder) {
        let dir = TestFolder(), p = Project(name: "Auto")
        for (which, count) in [(0, 5), (1, 4), (2, 2)] { for n in 0..<count { place(dir, "\(which)-\(n).jpg", which, n, 1 + n) } }
        let result = try await p.find([folder(dir)], minimum: 3, settings: .init())
        same([result.added.count, result.timelines.count], [11, 2])
        return (p, dir)
    }

    static func merge() async throws {
        let p = Project(name: "Garden"), a = p.current, b = ProjectTimeline(name: "Spring"), c = ProjectTimeline(name: "Summer")
        let other = ProjectTimeline(name: "Other")
        p.timelines = [a, other, b, c]
        a.images = [item("/a.jpg"), item("/same.jpg"), item("/b.dng")]
        a.images[1].manual = .include
        a.images[0].alignChecked = true
        a.images[0].pose = AlignPose(re: 1, im: 0, x: 1, y: 1)
        b.images = [item("/b.jpg"), item("/same.jpg")]
        b.images[1].manual = .exclude
        c.images = [item("/c.jpg", day(2024, 1, 1))]
        a.sources = [PhotoSource(path: "/photos", isFolder: true, includeSubfolders: true)]
        b.sources = [PhotoSource(path: "/photos", isFolder: true, includeSubfolders: false)]
        a.settings.order = .newestFirst
        a.settings.secondsPerImage = 2
        a.settings.stamp.template = "Garden"
        b.settings.showProgress = true
        c.settings.autoAlign = true
        c.settings.alignZoom = 124
        c.settings.fitMode = .fill
        c.settings.codec = .hevc
        c.settings.matchMode = .colors

        var plan = TimelineMerge(p, into: b)
        plan.select(b, false)
        check(!plan.apply(to: p))
        plan.select(a, true)
        plan.copySettings(from: a)
        plan.select(a, false)
        check(plan.settingsSource == b)
        plan.select(a, true)
        plan.select(c, true)
        plan.copySettings(from: a)
        plan.copySettings(from: other) // Not selected.
        plan.name = "  Seasons "
        var history = History(ProjectState(p))
        check(plan.apply(to: p))
        history.record(ProjectState(p))
        let merged = p.current
        same(p.timelines, [other, merged])
        same(merged.name, "Seasons")
        same(merged.sources, a.sources)
        same(merged.images.count, 4)
        same(merged.sequence().map(\.name), ["c.jpg", "b.jpg", "a.jpg"])
        check(merged.images.allSatisfy { !$0.alignChecked && $0.pose == nil && !merged.isNew($0) })
        same(merged.settings, a.settings)
        check(!plan.apply(to: p)) // Stale inputs.
        _ = history.undo(ProjectState(p))!.restore(p)
        same(p.timelines, [a, other, b, c])
        check(a.images[0].pose != nil && a.images[1].manual == .include)
        _ = history.redo(ProjectState(p))!.restore(p)
        same(p.timelines, [other, merged])
        same(p.current, merged)

        let (automatic, dir) = try await automaticProject()
        let input = automatic.timelines
        let references = input.flatMap(\.references)
        let manual = ProjectTimeline(name: "Manual")
        manual.images = [item("/unfiltered.jpg")]
        automatic.addTimeline(manual)
        let before = ProjectState(automatic)
        automatic.watchFolders = false
        let changed = ProjectState(automatic)
        _ = before.restore(automatic)
        same(automatic.watchFolders, nil)
        _ = changed.restore(automatic)
        let combine = TimelineMerge(automatic, into: manual, including: input)
        check(combine.apply(to: automatic))
        same(automatic.current.references.count, references.count)
        check(automatic.current.found)
        same(automatic.sequence().count, 10)
        same(automatic.automatic?.rest.images.count, 2)
        let data = TestFolder(), store = ProjectStore(root: data.url("Projects"))
        try store.save(automatic)
        let loaded = try store.load(automatic.id)
        same(loaded.watchFolders, false)
        same(loaded.timelines.count, 1)
        same(loaded.sequence().count, 10)
        place(dir, "0-9.jpg", 0, 9, 9)
        place(dir, "1-9.jpg", 1, 9, 9)
        same(try await loaded.checkForNew().added.count, 2)
        same(loaded.sequence().count, 12)
        same(loaded.timelines.count, 1)
    }

    static func automatic() async throws {
        var (p, dir) = try await automaticProject()
        same(places(p.timelines.map(\.images)), ["0: 5", "1: 4"])
        same(places(p.timelines.map { $0.sequence() }), ["0: 5", "1: 4"])
        same(places([p.automatic!.rest.images]), ["2: 2"])
        same(p.timelines.map(p.title), ["Timeline 1", "Timeline 2"])
        check(p.current == p.timelines[0] && p.timelines.allSatisfy { $0.found && $0.sources.isEmpty })
        same(p.timelines[0].sequence().map(\.name), (0..<5).map { "0-\($0).jpg" }) // In the order of time.
        same(try await p.compare(), 0) // Nothing has to be analyzed again.
        same(try await p.checkForNew().added.count, 0)

        // It all comes back.
        let store = ProjectStore(root: TestFolder().url("Projects"))
        try store.save(p)
        same([store.list().projects[0].selected, store.list().projects[0].total, store.list().projects[0].timelines], [9, 11, 2])
        p = try store.load(p.id)
        same(p.automatic?.minimum, 3)
        check(p.items.allSatisfy { $0.features != nil })

        // New photos join the timeline they look like, or make a new one with those that were left.
        place(dir, "0-9.jpg", 0, 9, 9); place(dir, "2-9.jpg", 2, 9, 9); place(dir, "3-0.jpg", 3, 0, 9)
        let result = try await p.checkForNew()
        same([result.added.count, result.timelines.count], [3, 1])
        same(places(p.timelines.map { $0.sequence() }), ["0: 6", "1: 4", "2: 3"])
        same(p.timelines[2].name, "Timeline 3")
        same(p.timelines[0].images.filter(p.timelines[0].isNew).map(\.name), ["0-9.jpg"])
        same(places([p.automatic!.rest.images]), ["3: 1"])

        // A deleted timeline does not come back.
        p.remove(p.timelines[1])
        place(dir, "1-8.jpg", 1, 8, 9)
        same(try await p.checkForNew().timelines.count, 0)
        same(places(p.timelines.map(\.images)), ["0: 6", "2: 3"])
        same(p.automatic!.rest.images.count, 6)

        // An earlier search that was cancelled continues.
        (p, dir) = try await automaticProject()
        for n in 0..<3 { place(dir, "3-\(n).jpg", 3, n, 20) }
        let token = Token()
        do { _ = try await p.find([folder(dir)], minimum: 3, settings: .init(), looking: token.cancel, token: token); check(false) } catch is CancellationError {}
        same(p.timelines.count, 2)
        try store.save(p)
        p = try store.load(p.id)
        same(places(try await p.checkForNew().timelines.map(\.images)), ["3: 3"])

        // A smaller minimum finds more.
        let more = try await p.find([folder(dir)], minimum: 2, settings: .init())
        same([more.added.count, more.timelines.count], [0, 1])

        // Next to a timeline that the user made, which stays.
        let (manual, own) = try await start()
        _ = try await manual.find([folder(dir)], minimum: 5, settings: .init())
        same(manual.timelines.map(\.found), [false, true])
        check(manual.current == manual.timelines[0])
        view(own, "z.png", true, 1, 9)
        same(try await manual.checkForNew().placed.filter { !$0.images.isEmpty }.map(\.timeline), [manual.timelines[0]])

        // Without any set, everything goes in one timeline.
        let none = Project()
        _ = try await none.find([folder(dir)], minimum: 50, settings: .init())
        none.stopSearching()
        check(none.automatic == nil && none.timelines.count == 1 && !none.current.found)
        same([none.current.sequence().count, none.sources.count], [14, 1])
        let kept = manual.timelines.count
        manual.stopSearching()
        same(manual.timelines.count, kept)
    }

    static func undoTimelines() async throws {
        let (p, dir) = try await automaticProject(), first = p.timelines[0], second = p.timelines[1]
        var h = History(ProjectState(p))
        func step() { h.record(ProjectState(p, previous: h.current)) }
        p.current = second
        step()
        check(!h.canUndo) // Looking at another timeline is not a change.
        second.settings.secondsPerImage = 4; step()
        p.current = first
        first.images[0].manual = .exclude; step()
        p.remove(second); step()
        same([p.timelines.count, p.automatic!.rest.images.count], [1, 6])
        p.addTimeline(ProjectTimeline()); step()

        func back() { _ = h.undo(ProjectState(p))!.restore(p) }
        back()
        check(p.timelines == [first] && p.current == first)
        back()
        check(p.timelines == [first, second] && p.current == second && second.sequence().count == 4 && p.automatic!.rest.images.count == 2)
        p.current = second
        back()
        check(p.current == first && first.sequence().count == 5) // Shows what changed.
        // Photos the app finds stay when going back.
        place(dir, "1-9.jpg", 1, 9, 9)
        let found = try await p.checkForNew()
        h.rewrite { $0.with(found.placed) }
        h.refresh(ProjectState(p))
        back()
        check(p.current == second && second.settings.secondsPerImage == 0.5 && second.images.count == 5 && !h.canUndo)
        while let next = h.redo(ProjectState(p)) { _ = next.restore(p) }
        same([p.timelines.count, p.automatic!.rest.images.count], [2, 6]) // Its timeline is gone again, so the next search finds that photo anew.

        let (m, _) = try await start()
        h = History(ProjectState(m))
        let one = m.current
        _ = try await m.find([folder(dir)], minimum: 3, settings: .init())
        h.record(ProjectState(m))
        same(m.timelines.count, 3)
        _ = h.undo(ProjectState(m))!.restore(m)
        check(m.timelines == [one] && m.automatic == nil)
        _ = h.redo(ProjectState(m))!.restore(m)
        check(m.timelines.count == 3 && m.automatic != nil)
    }

    static func backupTimelines() async throws {
        let (p, dir) = try await automaticProject()
        p.addTimeline(ProjectTimeline())
        p.current.name = "Mine: 1"
        let extra = TestFolder()
        view(extra, "own.png", true, 0, 1); view(extra, "References.png", true, 5, 2)
        _ = try await p.add([folder(extra), PhotoSource(path: dir.file("0-0.jpg"), isFolder: false, includeSubfolders: false)])
        p.timelines[0].images.first { $0.name == "0-1.jpg" }!.manual = .exclude

        let (all, selected) = try await ProjectBackup.measure(p)
        same([all.photos, selected.photos], [13, 10])
        let file = dir.url("x.timelapse"), target = TestFolder()
        same(try await ProjectBackup.save(p, to: file).photos, 13)
        let r = try ProjectBackup.restore(file, into: URL(fileURLWithPath: target.path))
        same(r.timelines.map(\.images.count), [5, 4, 3])
        same(r.timelines.map(\.name), ["Timeline 1", "Timeline 2", "Mine: 1"])
        check(r.current == r.timelines[2] && r.items.allSatisfy { FileManager.default.fileExists(atPath: $0.path) })
        check(r.items.contains { $0.path == target.file("Auto/Mine_ 1/own.png") } && r.items.contains { $0.path == target.file("Auto/0-0.jpg") })
        same([r.automatic!.minimum, r.automatic!.rest.images.count], [3, 2])
        same(try await r.checkForNew().added.count, 0) // Every folder holds only photos of its own timeline.
        place(target, "Auto/0-7.jpg", 0, 7, 9); view(target, "Auto/Mine_ 1/new.png", true, 2, 9)
        _ = try await r.compare() // The backup has no fingerprints.
        let new = try await r.checkForNew()
        same(new.placed.filter { !$0.images.isEmpty }.map { r.title($0.timeline) }.sorted(), ["Mine: 1", "Timeline 1"])

        try await _ = ProjectBackup.save(p, to: file, onlySelected: true)
        let small = try ProjectBackup.restore(file, into: URL(fileURLWithPath: target.path))
        same(small.timelines.map(\.images.count), [4, 4, 3])
        same(small.automatic!.rest.images.count, 0)

        // Moved photos are found for all timelines.
        try FileManager.default.moveItem(atPath: target.file("Auto"), toPath: target.file("Moved"))
        await r.refreshMissing()
        same(r.missingCount, 15)
        check(try await r.relink(target.file("Moved")) > 0)
        same(r.missingCount, 0)
        same(try await r.checkForNew().added.count, 0)
    }

    static func relink() async throws {
        var dir = TestFolder(), p = try await backupProject(dir)
        dir.folder("new/deeper")
        for name in ["one", "two"] { try FileManager.default.moveItem(atPath: dir.file(name), toPath: dir.file("new/deeper/" + name)) }
        dir.save("new/b.png", 10, 10) { _, _ in (9, 9, 9) } // Same name, another photo.
        await p.refreshMissing()
        same(p.images.count { $0.missing }, 3)
        same(try await p.relink(dir.file("new")), 3)
        check(!(p.images + p.references).contains(where: \.missing))
        same(p.images.map(\.path).sorted(), ["one/a.png", "two/a.png", "two/b.png"].map { dir.file("new/deeper/" + $0) })
        same(p.sources.map(\.path).sorted(), ["one", "two"].map { dir.file("new/deeper/" + $0) })
        same(try await p.checkForNew().added.count, 0)

        dir = TestFolder()
        p = try await backupProject(dir)
        dir.folder("empty")
        try FileManager.default.removeItem(atPath: dir.file("two/b.png"))
        same(try await p.relink(dir.file("empty")), 0)
        same([p.sources.count, p.images.count { !$0.missing }], [2, 2])
    }

    static func align() async throws {
        let dir = TestFolder()
        // A photo of an endless wall with irregular blocks, seen shifted (in pixels), turned and enlarged.
        func hash(_ a: Int, _ b: Int, _ c: Int) -> Int {
            var h = UInt32(truncatingIfNeeded: a &* 73_856_093) ^ UInt32(truncatingIfNeeded: b &* 19_349_663) ^ UInt32(truncatingIfNeeded: c &* 83_492_791)
            h ^= h >> 13; h = h &* 0x5BD1_E995; h ^= h >> 15
            return Int(h & 0x7FFF_FFFF)
        }
        func wall(_ name: String, _ v: (x: Double, y: Double, degrees: Double, zoom: Double), seed: Int = 1, light: Int = 0) -> String {
            let a = v.degrees * .pi / 180
            return dir.save(name, 800, 600) { px, py in
                let x = Double(px) - 400 - v.x, y = Double(py) - 300 - v.y, re = (x * cos(a) + y * sin(a)) / v.zoom, im = (y * cos(a) - x * sin(a)) / v.zoom
                let value = [90, 37, 15].reduce(light) { $0 + hash(Int((re / Double($1)).rounded(.down)), Int((im / Double($1)).rounded(.down)), $1 + seed) % 80 }
                return (value, value, value)
            }
        }
        let views: [(x: Double, y: Double, degrees: Double, zoom: Double)] = [(0, 0, 0, 1), (40, -25, 4, 1.1), (-30, 10, -3, 0.9), (15, 30, 2, 1.2)]
        var images = views.enumerated().map { item(wall("\($0).png", $1, light: $0 * 12), day(2024, 1, 1 + $0)) }
        images += [item(wall("other.png", views[0], seed: 999), day(2024, 2, 1)), item(dir.file("missing.png"), day(2024, 2, 2))]
        try await Aligner.align(images)
        check(images.allSatisfy(\.alignChecked) && images[4].pose == nil && images[5].pose == nil)
        guard images[..<4].allSatisfy({ $0.pose != nil }) else { return check(false, "Not aligned") }
        // The same spot on the wall must land in the same place in every aligned photo.
        for spot in [(0.0, 0.0), (150, 80), (-120, 100)] {
            let places = zip(views, images).map { v, image in
                let a = v.degrees * .pi / 180, p = image.pose!
                let x = (spot.0 * cos(a) - spot.1 * sin(a)) * v.zoom + v.x, y = (spot.0 * sin(a) + spot.1 * cos(a)) * v.zoom + v.y
                return CGPoint(x: p.re * x - p.im * y + p.x * 800, y: p.im * x + p.re * y + p.y * 800)
            }
            for p in places { check(hypot(p.x - places[0].x, p.y - places[0].y) < 2.5, "\(places)") }
        }
    }

    static func drawing() {
        let dir = TestFolder(), size = CGSize(width: 320, height: 180), renderer = FrameRenderer()
        // A white square, 40 pixels off the center of the photo, on red.
        let path = dir.save("a.png", 320, 180) { x, y in abs(x - 200) < 10 && abs(y - 60) < 10 ? (255, 255, 255) : (200, 0, 0) }
        let image = ImageLoader.load(path, frame: size, fit: .fit)!, pose = AlignPose(re: 1, im: 0, x: -40 / 320, y: 30 / 320)
        var s = TimelapseSettings()
        (s.autoAlign, s.showDate, s.alignEdges) = (true, false, .background)
        func px(_ p: Picture) -> (Int, Int) -> RGB { reader(renderer.draw(size, s, p), 320, 180) }
        for fit in FitMode.allCases {
            s.fitMode = fit
            let aligned = px(Picture(image, pose))
            close(aligned(160, 90), (255, 255, 255)) // Shifted to the center.
            close(aligned(60, 60), (200, 0, 0))
            if fit != .blurredBackground { close(aligned(310, 90), (0, 0, 0)) } // Left empty by the shift.
            close(px(Picture(image))(200, 60), (255, 255, 255)) // Not aligned.
        }
        s.fitMode = .fit
        s.alignEdges = .blur
        check(px(Picture(image, pose))(310, 90).r > 150)
        (s.alignEdges, s.alignZoom) = (.background, 150)
        close(px(Picture(image, pose))(310, 90), (200, 0, 0)) // Zoomed out of view.

        s = TimelapseSettings()
        s.showDate = false
        s.background = .gray
        let square = ImageLoader.load(dir.save("s.png", 100, 100) { _, y in y < 50 ? (0, 200, 0) : (0, 0, 200) }, frame: size, fit: .fit)!
        var p = px(Picture(square))
        close(p(20, 90), (64, 64, 64))
        close(p(160, 20), (0, 200, 0))
        close(p(160, 160), (0, 0, 200))
        close(p(71, 20), (0, 200, 0)) // Sharp up to the edge.
        s.fitMode = .blurredBackground
        p = px(Picture(square))
        close(p(5, 10), (0, 129, 0), 12)
        s.fitMode = .fill
        close(px(Picture(square))(5, 10), (0, 200, 0))
        // Halfway a transition, colors are the average of both.
        p = reader(renderer.draw(size, s, Picture(square), next: Picture(image), blend: 0.5), 320, 180)
        close(p(20, 20), (100, 100, 0))
        // The text falls inside a square photo, not on the bars.
        s.fitMode = .fit
        (s.showDate, s.stamp.x, s.stamp.y, s.stamp.size, s.stamp.boxColor) = (true, 0, 1, 10, RGBA(0xFFFF_0000))
        s.stamp.boxRadius = 0
        p = reader(renderer.draw(size, s, Picture(square), text: "1"), 320, 180)
        close(p(72, 176), (255, 0, 0))
        close(p(66, 176), (64, 64, 64))
    }

    static func stamp() {
        let frame = CGSize(width: 1920, height: 1080), picture = CGRect(x: 240, y: 0, width: 1440, height: 1080)
        for (x, y, rotation) in [(0.0, 0.0, 0.0), (1, 1, 0), (1, 0, 90), (0.3, 1, -37)] {
            for size in [3.0, 12, 30] { for text in ["1", "woensdag 25 september 2024 om 14:05", "a\nlonger line"] {
                var style = StampStyle()
                (style.x, style.y, style.rotation, style.size, style.letterSpacing) = (x, y, rotation, size, 20)
                let s = Stamp(frame: frame, picture: picture, style: style, text: text)
                for corner in [CGPoint.zero, CGPoint(x: s.width, y: 0), CGPoint(x: 0, y: s.height), CGPoint(x: s.width, y: s.height)] {
                    check(picture.insetBy(dx: -0.5, dy: -0.5).contains(corner.applying(s.transform)), "\(style)")
                }
            } }
        }
        var style = StampStyle()
        (style.x, style.y, style.rotation) = (0.3, 0.7, 20)
        var s = Stamp(frame: frame, picture: picture, style: style, text: "5 maart 2024")
        near(s.position(for: s.center).x, 0.3)
        near(s.position(for: s.center).y, 0.7)
        check(s.position(for: CGPoint(x: 99999, y: -99999)) == (1, 0))
        for x in [0.0, 0.5, 1] {
            style = StampStyle()
            (style.x, style.y, style.box, style.outline, style.shadow, style.size) = (x, 0.5, false, true, true, 10)
            s = Stamp(frame: frame, picture: picture, style: style, text: "5 maart 2024")
            let px = canvas(1920, 1080, RGBA(0xFF00_00FF)) { s.draw($0) }
            var low = 1920, high = 0, top = 1080, bottom = 0
            for yy in stride(from: 0, to: 1080, by: 2) { for xx in 0..<1920 where px(xx, yy).r > 200 { low = min(low, xx); high = max(high, xx); top = min(top, yy); bottom = max(bottom, yy) } }
            let left = Double(s.center.x - s.bounds.width / 2), right = left + s.bounds.width
            check((left - 2...left + 40).contains(Double(low)) && (right - 40...right + 2).contains(Double(high)), "\(low) \(high) \(left) \(right)")
            check(abs(Double(top + bottom) / 2 - s.center.y) < 25, "\(top) \(bottom) \(s.center)")
        }
        style.template = "Dag {day}: {date}"
        style.uppercase = true
        same(style.text(for: day(2024, 3, 5, 1), first: day(2024, 3, 3, 23), locale: dutch), "DAG 3: 5 MAART 2024")
        for preset in StampStyle.Preset.allCases {
            let look = style.applying(preset)
            check(look.template == style.template && look.x == style.x && look.size == style.size)
        }
    }

    static func editorProjects() async throws {
        var s = TimelapseSettings()
        (s.secondsPerImage, s.endHoldSeconds, s.transition, s.transitionSeconds, s.frameRate) = (1, 1, .crossfade, 0.2, .fps30)
        let photos: [EditorProject.Photo?] = [.init(path: "/a & b/één#1.jpg", width: 4000, height: 3000), nil, .init(path: "/c.jpg", width: 3000, height: 4000), .init(path: "/d.jpg", width: 1920, height: 1080)]
        let timeline = Timeline(count: 4, s), clips = EditorProject.clips(photos, timeline, s)
        same(clips, [.init(photo: 0, start: 0, end: 57, transition: 6), .init(photo: 2, start: 57, end: 87, transition: 6), .init(photo: 3, start: 87, end: 150, transition: 0)])

        // Every frame shows the same photo as the video, also when photos take one and a half frame.
        (s.secondsPerImage, s.transition) = (0.05, .none)
        let short = Timeline(count: 100, s), all = [EditorProject.Photo?](repeating: photos[0], count: 100), some = EditorProject.clips(all, short, s)
        check(some.count == 100 && some.first!.start == 0 && some.last!.end == short.frameCount(30))
        check(some.allSatisfy { c in (c.start..<c.end).allSatisfy { short.at(Double($0) / 30).index == c.photo } })
        check(zip(some, some.dropFirst()).allSatisfy { $0.end == $1.start })
        // Transitions longer than the photos still leave every clip its place.
        (s.secondsPerImage, s.transition, s.transitionSeconds) = (0.5, .crossfade, 5)
        let long = EditorProject.clips(Array(all.prefix(6)), Timeline(count: 6, s), s)
        check(long.allSatisfy { $0.end - $0.start > 0 } && zip(long, long.dropFirst()).allSatisfy { ($0.transition + $1.transition) / 2 <= $1.end - $1.start })

        (s.secondsPerImage, s.transitionSeconds) = (1, 0.2)
        let premiere = try XMLDocument(xmlString: EditorProject.text(.premiere, name: "A < \"B\"", photos, timeline, s))
        func texts(_ x: XMLDocument, _ path: String) throws -> [String] { try x.nodes(forXPath: path).map { $0.stringValue ?? "" } }
        same(try texts(premiere, "/xmeml/sequence/name"), ["A < \"B\""])
        same(try texts(premiere, "//clipitem/start"), ["0", "-1", "-1"])
        same(try texts(premiere, "//clipitem/end"), ["-1", "-1", "150"])
        same(try texts(premiere, "//clipitem/out"), ["60", "36", "66"])
        same(try texts(premiere, "//transitionitem/start"), ["54", "84"])
        same(try texts(premiere, "//clipitem/filter//value"), ["36.0000", "27.0000", "100.0000"])
        same(try texts(premiere, "//pathurl").first, "file://localhost/a%20%26%20b/%C3%A9%C3%A9n%231.jpg")
        let final = try XMLDocument(xmlString: EditorProject.text(.finalCut, name: "A", photos, timeline, s))
        same(try texts(final, "//spine/video/@offset"), ["0/30s", "57/30s", "87/30s"])
        same(try texts(final, "//spine/video/@duration"), ["57/30s", "30/30s", "63/30s"])
        same(try texts(final, "//transition/@offset"), ["54/30s", "84/30s"])
        same(try texts(final, "//asset/@id"), try texts(final, "//video/@ref"))

        // Real files: a turned photo has its upright size, and one that is gone is left out.
        let dir = TestFolder(), out = dir.url("x.xml")
        dir.save("turned.jpg", 64, 48, taken: day(2024, 1, 1), orientation: 6) { _, _ in (200, 0, 0) }
        let images = [ImageScanner.read(dir.file("turned.jpg"))!, ImageItem(path: dir.file("gone.jpg"), dateTaken: day(2024, 1, 2))]
        same(try EditorProject.export(ExportJob(images, s, locale: english), .premiere, to: out), 1)
        same(try texts(XMLDocument(contentsOf: out), "//file//width | //file//height"), ["48", "64"])
    }

    static func progressBar() {
        func days(_ d: Int...) -> [Date] { d.map { day(2024, 1, 1).addingTimeInterval(Double($0) * 86400) } }
        var s = TimelapseSettings()
        (s.secondsPerImage, s.endHoldSeconds) = (1, 2)
        let timeline = Timeline(count: 3, s)
        func track(_ d: [Date], _ t: Timeline) -> ProgressTrack { ProgressTrack(d, t, s, locale: english) }
        same([0, 1.5, 3, 5].map(track(days(0, 10, 100), timeline).at), [0, 0.5, 1, 1])
        s.progressFollows = .dates
        for (time, value) in [(0, 0), (0.5, 0.05), (1, 0.1), (2, 1), (5, 1)] { near(track(days(0, 10, 100), timeline).at(time), value) }
        near(track(days(100, 10, 0), timeline).at(1), 0.9)
        near(track(days(3), Timeline(count: 1, s)).at(1), 1)

        (s.progressColor, s.progressTrackColor, s.progressThickness) = (RGBA(0xFFFF_0000), RGBA(0xFF00_00FF), 5)
        let size = CGSize(width: 320, height: 180), red: RGB = (255, 0, 0), blue: RGB = (0, 0, 255), black: RGB = (0, 0, 0)
        func draw(_ value: Double) -> (Int, Int) -> RGB {
            let t = ProgressTrack(days(0, 10, 11, 100), Timeline(count: 4, s), s, locale: english), area = t.area(size)
            let px = canvas(320, 180, RGBA(0xFF00_0000)) { t.draw($0, size, value) }
            for y in 0..<180 where !(Int(area.minY)...Int(area.maxY.rounded(.up))).contains(y) { for x in 0..<320 { check(px(x, y) == black, "\(s.progressLook) \(s.progressPlace) \(x) \(y) \(area)") } }
            return px
        }
        var px = draw(0.5)
        close(px(100, 176), red); close(px(220, 176), blue); close(px(100, 100), black)
        (s.progressPlace, s.progressMargin, s.progressWidth) = (.top, 10, 50)
        px = draw(0.5)
        close(px(40, 22), black); close(px(120, 22), red); close(px(200, 22), blue); close(px(120, 5), black)
        s.progressDates = true
        for look in ProgressLook.allCases { for place in ProgressPlace.allCases {
            (s.progressLook, s.progressPlace) = (look, place)
            for value in [0, 0.3, 1] { _ = draw(value) }
        } }
    }

    static func videoImages(_ dir: TestFolder, _ tops: [RGB]) -> [ImageItem] {
        // Top half in the given color, bottom half blue: reveals flipped and shifted frames.
        tops.enumerated().map { n, top in item(dir.save("\(n).png", 640, 360) { _, y in y < 180 ? top : (0, 0, 200) }, day(2024, 1, 1 + n)) }
    }

    static func frame(_ video: URL, _ seconds: Double) async throws -> (Double, Double) -> RGB {
        let generator = AVAssetImageGenerator(asset: AVURLAsset(url: video))
        (generator.requestedTimeToleranceBefore, generator.requestedTimeToleranceAfter) = (.zero, .zero)
        let pixels = Pixels(try await generator.image(at: CMTime(seconds: seconds, preferredTimescale: 600)).image)!
        return { x, y in
            let i = (Int(y * Double(pixels.height)) * pixels.width + Int(x * Double(pixels.width))) * 4
            return (Int(pixels.data[i + 2]), Int(pixels.data[i + 1]), Int(pixels.data[i]))
        }
    }

    static func export() async throws {
        let tops: [RGB] = [(200, 0, 0), (0, 200, 0), (200, 200, 200)]
        for (codec, aspect) in [(VideoCodec.h264, AspectRatio.landscape16x9), (.hevc, .landscape16x9), (.h264, .portrait9x16)] {
            let dir = TestFolder(), images = videoImages(dir, tops), out = dir.url("out.mp4")
            var s = TimelapseSettings()
            (s.codec, s.aspectRatio, s.resolution, s.showDate, s.fitMode) = (codec, aspect, .p720, false, .fill)
            s.endHoldSeconds = 0.5
            dir.write("out.mp4", "old file to replace")
            let job = ExportJob(images, s, locale: dutch), last = Counter()
            let failed = try await background { try VideoExporter.export(job, to: out, progress: { if $0 == 1 { last.add() } }) }
            same([failed, last.count], [0, 1])
            let asset = AVURLAsset(url: out), track = try await asset.loadTracks(withMediaType: .video)[0]
            near(try await asset.load(.duration).seconds, 2, 0.05)
            same(try await track.load(.naturalSize), s.frameSize)
            for i in 0..<3 {
                let px = try await frame(out, Double(i) * 0.5 + 0.25)
                close(px(0.5, 0.2), tops[i], 8)
                close(px(0.5, 0.8), (0, 0, 200), 8)
            }
            same(dir.partials, [])
        }
    }

    static func exportFailures() async throws {
        let dir = TestFolder(), images = videoImages(dir, [(200, 0, 0), (0, 200, 0), (200, 200, 200)]), out = dir.url("out.mp4")
        dir.write("1.png", "damaged after scanning")
        var s = TimelapseSettings()
        (s.resolution, s.endHoldSeconds, s.showDate) = (.p720, 0, false)
        var job = ExportJob(images, s, locale: dutch)
        same(try VideoExporter.export(job, to: out), 1)
        close(try await frame(out, 0.75)(0.5, 0.2), (200, 0, 0), 8) // An unreadable image repeats the previous one.

        dir.write("out.mp4", "keep me")
        s.secondsPerImage = 60
        s.showProgress = true
        job = ExportJob([images[0], images[2]], s, locale: dutch)
        let token = Token()
        do { _ = try VideoExporter.export(job, to: out, progress: { if $0 > 0.005 { token.cancel() } }, token: token); check(false) } catch is CancellationError {}
        same(dir.read("out.mp4"), "keep me")
        same(dir.partials, [])
    }
}

