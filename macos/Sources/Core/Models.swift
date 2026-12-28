import Foundation

// The numeric values are saved, also in backups that Windows reads: append only.
protocol Choice: RawRepresentable, CaseIterable, Codable, Hashable, Sendable where RawValue == Int {}
enum SortOrder: Int, Choice { case oldestFirst, newestFirst }
enum DateSource: Int, Choice { case auto, dateTaken, fileCreated, fileModified }
enum Thinning: Int, Choice { case all, onePerHour, onePerDay, onePerWeek, onePerMonth }
enum MatchMode: Int, Choice { case balanced, composition, colors }
enum FitMode: Int, Choice { case fit, fill, blurredBackground }
enum BackgroundColor: Int, Choice { case black, white, gray }
enum Transition: Int, Choice { case none, crossfade }
enum AspectRatio: Int, Choice { case landscape16x9, portrait9x16, landscape4x3, portrait3x4, square, ultrawide21x9 }
enum Resolution: Int, Choice { case p720, p1080, p1440, p2160 }
enum FrameRate: Int, Choice { case fps24, fps25, fps30, fps60 }
enum VideoQuality: Int, Choice { case small, normal, high }
enum VideoCodec: Int, Choice { case h264, hevc }
enum AlignEdges: Int, Choice { case blur, background }
enum ProgressLook: Int, Choice { case bar, marker, timeline }
enum ProgressPlace: Int, Choice { case bottom, top }
enum ProgressFollows: Int, Choice { case time, dates }
enum AppLanguage: Int, Choice { case system, english, dutch }
enum AppTheme: Int, Choice { case system, light, dark }

/// A choice the user made for one photo, which always wins over the similarity score.
enum ManualChoice: Int, Choice { case none, include, exclude }

struct AppError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}

/// Stops work on any thread.
final class Token: @unchecked Sendable {
    private let lock = NSLock()
    private var cancelled = false
    var isCancelled: Bool { lock.withLock { cancelled } }
    func cancel() { lock.withLock { cancelled = true } }
    func check() throws { if isCancelled { throw CancellationError() } }
}

/// Reports how many of a number of photos are done. Called from any thread.
typealias Progress = @Sendable (_ done: Int, _ total: Int) -> Void

final class Counter: @unchecked Sendable {
    private let lock = NSLock()
    private var value = 0
    @discardableResult func add() -> Int { lock.withLock { value += 1; return value } }
    var count: Int { lock.withLock { value } }
}

/// Runs work away from the main thread.
func background<T: Sendable>(_ work: @escaping @Sendable () throws -> T) async throws -> T {
    try await withCheckedThrowingContinuation { continuation in
        DispatchQueue.global(qos: .userInitiated).async { continuation.resume(with: Result(catching: work)) }
    }
}

/// Calls the body for every index, on all cores at once. Stops early when cancelled.
func parallel(_ count: Int, workers: Int = ProcessInfo.processInfo.activeProcessorCount, token: Token, _ body: @Sendable (Int) -> Void) throws {
    let next = Counter()
    DispatchQueue.concurrentPerform(iterations: max(1, min(workers, count))) { _ in
        while !token.isCancelled {
            let i = next.add() - 1
            if i >= count { return }
            autoreleasepool { body(i) }
        }
    }
    try token.check()
}

/// Where a photo was taken. Altitude is in meters and may be missing.
struct GeoPoint: Codable, Equatable, Sendable {
    var latitude: Double, longitude: Double, altitude: Double?
    enum CodingKeys: String, CodingKey { case latitude = "Latitude", longitude = "Longitude", altitude = "Altitude" }

    init(_ latitude: Double, _ longitude: Double, _ altitude: Double?) { (self.latitude, self.longitude, self.altitude) = (latitude, longitude, altitude) }

    /// Nil for impossible values, and for the zeros that cameras without a fix may write.
    init?(checking latitude: Double, _ longitude: Double, _ altitude: Double?) {
        guard latitude.isFinite, longitude.isFinite, latitude != 0 || longitude != 0, abs(latitude) <= 90, abs(longitude) <= 180 else { return nil }
        self.init(latitude, longitude, altitude.flatMap { $0.isFinite ? $0 : nil })
    }

    /// Distance in meters, accurate for the short distances that matter here.
    func distance(to other: GeoPoint) -> Double {
        let metersPerDegree = 111_320.0
        let y = (latitude - other.latitude) * metersPerDegree
        let x = (longitude - other.longitude) * metersPerDegree * cos(latitude * .pi / 180)
        // Height is measured less reliably than position, so it counts for half.
        let z = altitude.flatMap { a in other.altitude.map { (a - $0) * 0.5 } } ?? 0
        return (x * x + y * y + z * z).squareRoot()
    }
}

/// How to shift, rotate and scale a photo so that the scene stays in place. Works on coordinates measured from the
/// center of the photo, with its longest side as unit: (x, y) becomes (re + i im)(x + i y) + (x + i y).
struct AlignPose: Codable, Equatable, Sendable {
    var re: Double, im: Double, x: Double, y: Double
    enum CodingKeys: String, CodingKey { case re = "Re", im = "Im", x = "X", y = "Y" }
}

/// A photo in a project, with its dates, location and the outcome of the similarity check.
/// Changed on the main actor only; background work reads its path and dates.
final class ImageItem: Codable, Identifiable, Hashable, @unchecked Sendable {
    /// Changes only when a moved photo is found again.
    var path: String
    let dateTaken: Date?, fileNameDate: Date?
    let fileCreated: Date, fileModified: Date
    let fileSize: Int64
    let location: GeoPoint?

    /// Best similarity with any reference image (0..1), or nil when not compared.
    var similarity: Double?
    /// When true, `accepted` is final until the user asks for a new analysis.
    var locked = false
    var accepted = false
    var manual = ManualChoice.none
    /// Number of the import that brought this photo in; the highest one marks the new photos.
    var batch = 0
    /// Whether auto-align has looked at this photo; `pose` stays empty when it found no match.
    var alignChecked = false
    var pose: AlignPose?

    /// Visual fingerprint; computed only when reference images are used, and stored separately.
    var features: ImageFeatures?
    /// The file cannot be found right now, for example because a drive is not connected.
    var missing = false

    init(path: String, dateTaken: Date? = nil, fileNameDate: Date? = nil, fileCreated: Date = .distantPast, fileModified: Date = .distantPast,
         fileSize: Int64 = 0, location: GeoPoint? = nil) {
        (self.path, self.dateTaken, self.fileNameDate) = (path, dateTaken, fileNameDate)
        (self.fileCreated, self.fileModified, self.fileSize, self.location) = (fileCreated, fileModified, fileSize, location)
    }

    var name: String { (path as NSString).lastPathComponent }
    static func == (a: ImageItem, b: ImageItem) -> Bool { a === b }
    func hash(into hasher: inout Hasher) { hasher.combine(ObjectIdentifier(self)) }

    func date(_ source: DateSource) -> Date {
        // Copying a file can reset its creation time but keeps the modified time, so the older one is
        // the better guess when the image itself carries no date.
        let oldest = min(fileCreated, fileModified)
        switch source {
        case .fileCreated: return fileCreated
        case .fileModified: return fileModified
        case .dateTaken: return dateTaken ?? oldest
        case .auto: return dateTaken ?? fileNameDate ?? oldest
        }
    }

    // The same names as in the Windows app, so that both can read each other's backups.
    private enum Key: String, CodingKey {
        case path = "Path", dateTaken = "DateTaken", fileNameDate = "FileNameDate", fileCreated = "FileCreated", fileModified = "FileModified"
        case fileSize = "FileSize", location = "Location", similarity = "Similarity", locked = "Locked", accepted = "Accepted"
        case manual = "Manual", batch = "Batch", alignChecked = "AlignChecked", pose = "Pose"
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: Key.self)
        func date(_ key: Key) throws -> Date? { try c.decodeIfPresent(NetDate.self, forKey: key)?.date }
        path = try c.decode(String.self, forKey: .path)
        guard !path.isEmpty else { throw DecodingError.dataCorruptedError(forKey: .path, in: c, debugDescription: "Empty path") }
        dateTaken = try date(.dateTaken)
        fileNameDate = try date(.fileNameDate)
        fileCreated = try date(.fileCreated) ?? .distantPast
        fileModified = try date(.fileModified) ?? .distantPast
        fileSize = try c.decodeIfPresent(Int64.self, forKey: .fileSize) ?? 0
        location = try c.decodeIfPresent(GeoPoint.self, forKey: .location)
        similarity = try c.decodeIfPresent(Double.self, forKey: .similarity)
        locked = try c.decodeIfPresent(Bool.self, forKey: .locked) ?? false
        accepted = try c.decodeIfPresent(Bool.self, forKey: .accepted) ?? false
        manual = (try c.decodeIfPresent(Int.self, forKey: .manual)).flatMap(ManualChoice.init) ?? .none
        batch = try c.decodeIfPresent(Int.self, forKey: .batch) ?? 0
        alignChecked = try c.decodeIfPresent(Bool.self, forKey: .alignChecked) ?? false
        pose = try c.decodeIfPresent(AlignPose.self, forKey: .pose)
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: Key.self)
        try c.encode(path, forKey: .path)
        // The clock of the camera, without a time zone.
        try c.encodeIfPresent(dateTaken.map { NetDate($0, zone: false) }, forKey: .dateTaken)
        try c.encodeIfPresent(fileNameDate.map { NetDate($0, zone: false) }, forKey: .fileNameDate)
        try c.encode(NetDate(fileCreated), forKey: .fileCreated)
        try c.encode(NetDate(fileModified), forKey: .fileModified)
        try c.encode(fileSize, forKey: .fileSize)
        try c.encodeIfPresent(location, forKey: .location)
        try c.encodeIfPresent(similarity, forKey: .similarity)
        try c.encode(locked, forKey: .locked)
        try c.encode(accepted, forKey: .accepted)
        try c.encode(manual, forKey: .manual)
        try c.encode(batch, forKey: .batch)
        try c.encode(alignChecked, forKey: .alignChecked)
        try c.encodeIfPresent(pose, forKey: .pose)
    }
}
