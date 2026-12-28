import Foundation

/// Turns the photos of a project into the ordered list of images to show.
enum SequenceBuilder {
    static func build(_ images: [ImageItem], _ s: TimelapseSettings, filter: Bool) -> [ImageItem] {
        let from = s.fromDate.map { WallTime($0).dayNumber }, to = s.toDate.map { WallTime($0).dayNumber }
        var dated = images.filter { !$0.missing && accepts($0, s, filter: filter) }.map { ($0, $0.date(s.dateSource)) }
        if from != nil || to != nil {
            dated = dated.filter { let day = WallTime($0.1).dayNumber; return day >= from ?? .min && day <= to ?? .max }
        }
        // Natural order, so that img9 comes before img10 in a burst.
        dated.sort { $0.1 != $1.1 ? $0.1 < $1.1 : $0.0.path.compare($1.0.path, options: [.numeric, .caseInsensitive]) == .orderedAscending }

        // Thin out oldest-first, so reversing the order never changes which images are used.
        if s.thinning != .all {
            var seen = Set<Int>()
            dated = dated.filter { seen.insert(period($0.1, s.thinning)).inserted }
        }
        let result = dated.map(\.0)
        return s.order == .newestFirst ? result.reversed() : result
    }

    /// Whether a photo belongs in the timelapse, apart from the date range and thinning.
    static func accepts(_ i: ImageItem, _ s: TimelapseSettings, filter: Bool) -> Bool {
        switch i.manual {
        case .include: true
        case .exclude: false
        case .none: !filter || (i.locked ? i.accepted : (i.similarity ?? -1) * 100 >= s.similarityThreshold)
        }
    }

    private static func period(_ date: Date, _ thinning: Thinning) -> Int {
        let t = WallTime(date)
        return switch thinning {
        case .onePerHour: t.dayNumber * 24 + t.hour
        case .onePerWeek: t.dayNumber - t.weekday
        case .onePerMonth: t.year * 12 + t.month
        default: t.dayNumber
        }
    }
}

/// What is on screen at one moment: image `index`, blending into the next one when `blend` > 0.
struct TimelinePosition: Equatable { var index = 0, blend = 0.0 }

/// Pure timing logic, shared by the player and the exporter so that both behave the same.
struct Timeline: Sendable {
    private static let shortestShare = 0.2 // Of the normal duration, for photos taken in quick succession.

    private let starts: [Double] // One more than there are images: the last is the end of the final image.
    private let transition: Double
    let count: Int, duration: Double

    init(count: Int, _ s: TimelapseSettings) { self.init(Array(repeating: Self.normal(s), count: count), s) }

    init(_ images: [ImageItem], _ s: TimelapseSettings) {
        if s.dateTiming { self.init(Self.byDate(images.map { $0.date(s.dateSource) }, s), s) } else { self.init(count: images.count, s) }
    }

    private init(_ durations: [Double], _ s: TimelapseSettings) {
        count = durations.count
        starts = durations.reduce(into: [0]) { $0.append($0.last! + $1) }
        transition = s.transition == .none ? 0 : max(0, s.transitionSeconds)
        duration = count == 0 ? 0 : starts.last! + max(0, s.endHoldSeconds)
    }

    /// When the last image has had its own time, before the extra time at the end.
    var end: Double { starts.last! }
    func start(of index: Int) -> Double { starts[index] }

    func at(_ seconds: Double) -> TimelinePosition {
        guard count > 0 else { return TimelinePosition() }
        // The epsilon keeps frame times such as 3 * 0.1 from landing just before the image they start.
        let time = seconds + 1e-6
        var low = 0, high = count // The first start after the time.
        while low < high { let middle = (low + high) / 2; if starts[middle] <= time { low = middle + 1 } else { high = middle } }
        let index = max(0, low - 1)
        guard transition > 0, index < count - 1 else { return TimelinePosition(index: index) }
        let length = min(transition, starts[index + 1] - starts[index]), into = seconds - (starts[index + 1] - length)
        return TimelinePosition(index: index, blend: into <= 1e-6 ? 0 : min(1, into / length))
    }

    /// How far the time is within an image, from 0 to 1.
    func within(_ index: Int, _ seconds: Double) -> Double { min(max((seconds - starts[index]) / (starts[index + 1] - starts[index]), 0), 1) }

    func frameCount(_ fps: Int) -> Int { count == 0 ? 0 : max(1, Int((duration * Double(fps)).rounded(.toNearestOrEven))) }

    private static func normal(_ s: TimelapseSettings) -> Double { max(TimelapseSettings.imageSeconds.lowerBound, s.secondsPerImage) }

    /// Shows each photo for as long as it took until the next one, relative to the others. The total stays the same as
    /// with equal durations. Limits keep a break of months from freezing the video.
    private static func byDate(_ dates: [Date], _ s: TimelapseSettings) -> [Double] {
        let normal = normal(s)
        var durations = Array(repeating: normal, count: dates.count)
        guard dates.count >= 3 else { return durations }
        let shortest = max(TimelapseSettings.imageSeconds.lowerBound, normal * shortestShare), longest = normal * max(1.5, s.longestGap)
        // The last photo has no next one and keeps the normal duration.
        let gaps = zip(dates, dates.dropFirst()).map { abs($1.timeIntervalSince($0)) }
        guard let smallest = gaps.filter({ $0 > 0 }).min() else { return durations }
        func length(_ gap: Double, _ scale: Double) -> Double { min(max(gap * scale, shortest), longest) }
        var low = 0.0, high = longest / smallest
        for _ in 0..<100 {
            let middle = (low + high) / 2
            if gaps.reduce(0, { $0 + length($1, middle) }) < Double(gaps.count) * normal { low = middle } else { high = middle }
        }
        for (i, gap) in gaps.enumerated() { durations[i] = length(gap, high) }
        return durations
    }
}
