import Foundation

/// Finds the sets of photos that show the same scene. The same as in the Windows app.
enum Grouping {
    struct Group { var references: [ImageItem], images: [ImageItem] }

    /// How many photos have to look alike to make a timeline.
    static let minimums = 2...1000, suggestedMinimum = 10
    /// The share of all pairs between two sets that has to look alike when both show the same scene.
    private static let merging = 0.5

    /// Which photos look alike: one bit for each pair.
    private struct Pairs {
        let count: Int, words: Int
        var bits: [UInt64]

        init(_ count: Int) { (self.count, words) = (count, (count + 63) / 64); bits = Array(repeating: 0, count: count * words) }

        func each(_ i: Int, _ body: (Int) -> Void) {
            for w in 0..<words {
                var row = bits[i * words + w]
                while row != 0 { body(w * 64 + row.trailingZeroBitCount); row &= row - 1 }
            }
        }

        /// Only the photos before each one were filled in; this adds the ones after it.
        mutating func mirror() {
            for i in 0..<count {
                for w in 0...i / 64 {
                    var row = bits[i * words + w]
                    if w == i / 64 { row &= (1 << UInt64(i % 64)) - 1 }
                    while row != 0 { bits[(w * 64 + row.trailingZeroBitCount) * words + i / 64] |= 1 << UInt64(i % 64); row &= row - 1 }
                }
            }
        }
    }

    /// Sets of at least the minimum number of photos, largest first. Every photo looks enough like one of the references of
    /// its set for the threshold (0...1). Photos without a fingerprint are ignored.
    static func find(_ all: [ImageItem], minimum: Int, threshold: Double, mode: MatchMode, useLocation: Bool, progress: Progress? = nil, token: Token = Token()) throws -> [Group] {
        let items = all.filter { $0.features != nil }, n = items.count
        guard n >= max(2, minimum) else { return [] }
        @Sendable func compare(_ i: Int, _ j: Int) -> Double { SimilarityScorer.compare(items[i], items[j], mode, useLocation: useLocation) }
        // Other scenes can just reach the threshold too, so sets start with photos that look more alike than that.
        let strict = threshold + (1 - threshold) * 0.15
        var loose = Pairs(n), close = Pairs(n)
        let done = Counter(), words = loose.words
        try loose.bits.withUnsafeMutableBufferPointer { a in
            try close.bits.withUnsafeMutableBufferPointer { b in
                nonisolated(unsafe) let (a, b) = (a, b)
                try parallel(n, token: token) { i in
                    for j in 0..<i {
                        let score = compare(i, j), bit = UInt64(1) << UInt64(j % 64)
                        if score >= threshold { a[i * words + j / 64] |= bit }
                        if score >= strict { b[i * words + j / 64] |= bit }
                    }
                    let d = done.add()
                    if d % 50 == 0 || d == n { progress?(d, n) }
                }
            }
        }
        loose.mirror()
        close.mirror()
        try token.check()

        // The photo that most others look like is the center of a set and takes those along, until nothing is left.
        var taken = [Bool](repeating: false, count: n), centers: [Int] = []
        for pairs in [close, loose] {
            var count = [Int](repeating: 0, count: n)
            for i in 0..<n where !taken[i] { pairs.each(i) { if !taken[$0] { count[i] += 1 } } }
            while true {
                try token.check()
                var center = -1
                for i in 0..<n where !taken[i] && count[i] > (center < 0 ? 0 : count[center]) { center = i }
                if center < 0 { break }
                var new = [center]
                pairs.each(center) { if !taken[$0] { new.append($0) } }
                for i in new { taken[i] = true }
                for i in new { pairs.each(i) { count[$0] -= 1 } }
                centers.append(center)
            }
        }

        // Every photo belongs to the center that it looks most like.
        @Sendable func nearest(_ i: Int, _ centers: [(photo: Int, set: Int)]) -> Int {
            var best = (set: -1, score: threshold)
            for c in centers {
                let score = c.photo == i ? 2 : compare(c.photo, i)
                if score > best.score || score == best.score && best.set < 0 { best = (c.set, score) }
            }
            return best.set
        }
        func assign(_ photos: [Int], _ centers: [(photo: Int, set: Int)]) throws -> [Int] {
            var result = [Int](repeating: -1, count: photos.count)
            try result.withUnsafeMutableBufferPointer { r in
                nonisolated(unsafe) let r = r
                try parallel(photos.count, token: token) { r[$0] = nearest(photos[$0], centers) }
            }
            return result
        }
        var set = try assign(Array(0..<n), centers.enumerated().map { ($1, $0) })

        // The same scene in summer and winter makes several sets, with enough pairs between them to see that they belong together.
        var references = centers.map { [$0] }, sizes = [Int](repeating: 0, count: centers.count)
        var between = [[Int: Int]](repeating: [:], count: centers.count)
        for i in 0..<n where set[i] >= 0 {
            sizes[set[i]] += 1
            loose.each(i) { if set[$0] >= 0 && set[$0] != set[i] { between[set[i]][set[$0], default: 0] += 1 } }
        }
        while true {
            try token.check()
            var best = (share: merging, a: -1, b: -1)
            for a in between.indices {
                for (b, pairs) in between[a] where b > a {
                    let share = Double(pairs) / Double(sizes[a] * sizes[b])
                    if share > best.share || share == best.share && (best.a < 0 || (a, b) < (best.a, best.b)) { best = (share, a, b) }
                }
            }
            let (a, b) = (best.a, best.b)
            if a < 0 { break }
            for (c, pairs) in between[b] where c != a {
                between[a][c, default: 0] += pairs
                between[c][a, default: 0] += pairs
                between[c][b] = nil
            }
            (between[b], between[a][b]) = ([:], nil)
            sizes[a] += sizes[b]
            references[a] += references[b]
            for i in 0..<n where set[i] == b { set[i] = a }
            (sizes[b], references[b]) = (0, [])
        }

        // Photos of sets that are too small may still fit in one of the others.
        let large = sizes.indices.filter { sizes[$0] >= minimum }.sorted { (sizes[$1], $0) < (sizes[$0], $1) }
        let rest = (0..<n).filter { set[$0] < 0 || sizes[set[$0]] < minimum }
        for (i, s) in zip(rest, try assign(rest, large.flatMap { s in references[s].map { ($0, s) } })) { set[i] = s }
        var members = [[ImageItem]](repeating: [], count: sizes.count)
        for i in 0..<n where set[i] >= 0 { members[set[i]].append(items[i]) }
        return large.map { s in Group(references: references[s].map { items[$0] }, images: members[s]) }
    }

    /// The number of the timeline with the reference that looks most like the photo, or nil when none looks enough like it.
    static func best(_ item: ImageItem, _ timelines: [ProjectTimeline]) -> Int? {
        var best: (index: Int, score: Double)?
        guard item.features != nil else { return nil }
        for (i, t) in timelines.enumerated() {
            let score = t.references.map { SimilarityScorer.compare($0, item, t.settings.matchMode, useLocation: t.settings.useLocation) }.max() ?? -1
            if score * 100 >= t.settings.similarityThreshold && score > best?.score ?? -1 { best = (i, score) }
        }
        return best?.index
    }
}
