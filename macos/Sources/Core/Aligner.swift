import Accelerate
import Foundation

private struct Complex {
    var re = 0.0, im = 0.0
    var magnitude: Double { hypot(re, im) }
    var phase: Double { atan2(im, re) }
    var log: Complex { Complex(re: Foundation.log(magnitude), im: phase) }
    var exp: Complex { let r = Foundation.exp(re); return Complex(re: r * cos(im), im: r * sin(im)) }
    func dot(_ o: Complex) -> Double { re * o.re + im * o.im }
    static func + (a: Complex, b: Complex) -> Complex { Complex(re: a.re + b.re, im: a.im + b.im) }
    static func - (a: Complex, b: Complex) -> Complex { Complex(re: a.re - b.re, im: a.im - b.im) }
    static func * (a: Complex, b: Complex) -> Complex { Complex(re: a.re * b.re - a.im * b.im, im: a.re * b.im + a.im * b.re) }
    static func * (a: Double, b: Complex) -> Complex { Complex(re: a * b.re, im: a * b.im) }
    static func / (a: Complex, b: Complex) -> Complex {
        let d = b.re * b.re + b.im * b.im
        return Complex(re: (a.re * b.re + a.im * b.im) / d, im: (a.im * b.re - a.re * b.im) / d)
    }
}

/// Finds how photos of the same scene lie relative to each other. Every photo is matched with several others and all
/// matches are solved together, so small errors do not add up over a long series and a scene may change completely.
enum Aligner {
    private static let longSide = 1000.0, quickPoints = 300, minInliers = 10, tolerance = 0.012, maxError = 0.08

    private struct Features { let points: [Complex], descriptors: [Float] }
    private struct Link { let a: Int, b: Int, turn: Complex, shift: Complex, strength: Double }

    static func needsWork(_ images: [ImageItem]) -> Bool { images.contains { !$0.alignChecked } }

    /// Computes the poses of all given photos, which should be in order of date.
    @MainActor
    static func align(_ images: [ImageItem], progress: Progress? = nil, token: Token = Token()) async throws {
        let paths = images.map(\.path)
        let poses = try await background { try compute(paths, progress: progress, token: token) }
        try token.check()
        for (image, pose) in zip(images, poses) { (image.pose, image.alignChecked) = (pose, true) }
    }

    /// Runs the body for every index and gives the results in order.
    private static func map<T>(_ count: Int, _ workers: Int, _ token: Token, _ body: @Sendable (Int) -> T?) throws -> [T?] {
        var result = [T?](repeating: nil, count: count)
        let lock = NSLock()
        try result.withUnsafeMutableBufferPointer { slots in
            nonisolated(unsafe) let slots = slots
            try parallel(count, workers: workers, token: token) { i in
                let value = body(i)
                lock.withLock { slots[i] = value }
            }
        }
        return result
    }

    private static func compute(_ paths: [String], progress: Progress?, token: Token) throws -> [AlignPose?] {
        let n = paths.count, info = ProcessInfo.processInfo
        // One core stays free for the app, and every photo needs some 200 MB while its points are searched.
        let workers = max(1, info.activeProcessorCount - 1), searching = max(1, min(workers, Int(info.physicalMemory >> 30) / 2))
        let steps = 1000, lock = NSLock()
        nonisolated(unsafe) var last = -1
        func reporter(_ part: Double, _ count: Int) -> @Sendable () -> Void {
            let done = Counter()
            return {
                let step = Int(Double(steps) * (part + Double(done.add()) / Double(max(1, count)) / 3))
                if lock.withLock({ if step / 5 <= last { return false }; last = step / 5; return true }) { progress?(step, steps) }
            }
        }

        // More photos means fewer points for each, to limit the memory needed.
        let points = n <= 300 ? 2500 : n <= 800 ? 1200 : 600
        let searched = reporter(0, n)
        let features: [Features?] = try map(n, searching, token) { i in defer { searched() }; return detect(paths[i], points) }

        // A quick comparison finds the photos that are worth matching in detail.
        let reach = n <= 400 ? n : 200
        var quick: [(a: Int, b: Int)] = []
        for i in 0..<n where features[i] != nil {
            for j in i + 1..<max(i + 1, min(n, i + reach)) where features[j] != nil { quick.append((i, j)) }
        }
        let compared = reporter(1 / 3, quick.count), all = quick
        let counts: [Int?] = try map(quick.count, workers, token) { k in
            defer { compared() }
            return match(features[all[k].a]!, features[all[k].b]!, quickPoints).count
        }
        var best = [[(count: Int, pair: Int)]](repeating: [], count: n)
        for (k, pair) in quick.enumerated() {
            best[pair.a].append((counts[k] ?? 0, k))
            best[pair.b].append((counts[k] ?? 0, k))
        }
        var chosen = Set(best.flatMap { $0.sorted { $0.count != $1.count ? $0.count > $1.count : $0.pair < $1.pair }.prefix(8).map(\.pair) })
        for (k, pair) in quick.enumerated() where pair.b - pair.a <= 5 { chosen.insert(k) }

        let pairs = chosen.sorted(), connected = reporter(2 / 3, pairs.count)
        let links: [Link?] = try map(pairs.count, workers, token) { k in
            defer { connected() }
            let (a, b) = all[pairs[k]]
            return connect(a, b, features[a]!, features[b]!)
        }
        return solve(n, links.compactMap { $0 })
    }

    /// Nil for an unreadable photo, or one without details: it simply is not aligned.
    private static func detect(_ path: String, _ count: Int) -> Features? {
        guard let image = try? ImageLoader.decode(path, scale: { longSide / max($0, $1) }), var pixels = Pixels(image) else { return nil }
        let scale = longSide / Double(max(pixels.width, pixels.height))
        if scale < 1 { pixels = pixels.resized(max(1, Int(Double(pixels.width) * scale)), max(1, Int(Double(pixels.height) * scale))) }
        let (w, h) = (pixels.width, pixels.height)
        guard min(w, h) >= 16 else { return nil }
        let gray = pixels.data.withUnsafeBufferPointer { p in
            (0..<w * h).map { i in UInt8((Float(p[i * 4]) * 0.114 + Float(p[i * 4 + 1]) * 0.587 + Float(p[i * 4 + 2]) * 0.299).rounded()) }
        }
        let found = Sift.detect(Sift.evened(gray, width: w, height: h, limit: 3), width: w, height: h, count: count, contrast: 0.02)
        guard found.points.count >= minInliers else { return nil }
        let longest = Double(max(w, h))
        return Features(points: found.points.map { Complex(re: (Double($0.x) - Double(w) / 2) / longest, im: (Double($0.y) - Double(h) / 2) / longest) },
                        descriptors: found.descriptors)
    }

    /// Points that are clearly each other's best match, among the strongest ones of both photos.
    private static func match(_ a: Features, _ b: Features, _ limit: Int) -> [(Int, Int)] {
        let na = min(limit, a.points.count), nb = min(limit, b.points.count), length = Sift.length
        // All similarities at once: the points of A times those of B.
        return withUnsafeTemporaryAllocation(of: Float.self, capacity: nb * length + na * nb) { memory in
            let turned = memory.baseAddress!, scores = turned + nb * length
            vDSP_mtrans(b.descriptors, 1, turned, 1, vDSP_Length(length), vDSP_Length(nb))
            vDSP_mmul(a.descriptors, 1, turned, 1, scores, 1, vDSP_Length(na), vDSP_Length(nb), vDSP_Length(length))
            var bestA = [Float](repeating: -1, count: nb), fromB = [Int](repeating: 0, count: nb), toB = [Int](repeating: -1, count: na)
            for i in 0..<na {
                let row = scores + i * nb
                var first: Float = -1, second: Float = -1, index = -1
                for j in 0..<nb {
                    let s = row[j]
                    if s > first { second = first; first = s; index = j } else if s > second { second = s }
                    if s > bestA[j] { bestA[j] = s; fromB[j] = i }
                }
                // Distances: 2 - 2s is the squared one.
                if 1 - first < 0.85 * 0.85 * (1 - second) { toB[i] = index }
            }
            return (0..<na).compactMap { toB[$0] >= 0 && fromB[toB[$0]] == $0 ? ($0, toB[$0]) : nil }
        }
    }

    private static func connect(_ a: Int, _ b: Int, _ fa: Features, _ fb: Features) -> Link? {
        let matches = match(fa, fb, .max)
        guard matches.count >= minInliers else { return nil }
        let from = matches.map { fa.points[$0.0] }, to = matches.map { fb.points[$0.1] }
        guard let (turn, shift, count) = similarity(from, to) else { return nil }
        // Anything beyond this is a coincidence rather than the same scene from about the same place.
        guard count >= minInliers, Double(count) >= 0.3 * Double(matches.count), (0.5...2).contains(turn.magnitude), abs(turn.phase) <= 0.35 else { return nil }
        return Link(a: a, b: b, turn: turn, shift: shift, strength: Double(min(count, 100)).squareRoot())
    }

    /// The shift, turn and scale that most pairs of points agree on (RANSAC), refined with all of those.
    private static func similarity(_ from: [Complex], _ to: [Complex]) -> (Complex, Complex, Int)? {
        let n = from.count
        var seed: UInt64 = 0x9E37_79B9_7F4A_7C15 // Always the same, so that aligning twice gives the same result.
        func random() -> Int { seed ^= seed << 13; seed ^= seed >> 7; seed ^= seed << 17; return Int(seed >> 33) % n }
        func agrees(_ i: Int, _ turn: Complex, _ shift: Complex) -> Bool {
            let d = turn * from[i] + shift - to[i]
            return d.re * d.re + d.im * d.im <= tolerance * tolerance
        }
        var best = (Complex(), Complex(), 0), rounds = 5000.0, round = 0.0
        while round < rounds {
            round += 1
            let i = random(), j = random(), across = from[i] - from[j]
            guard i != j, across.magnitude > 1e-4 else { continue }
            let turn = (to[i] - to[j]) / across, shift = to[i] - turn * from[i]
            var count = 0
            for k in 0..<n where agrees(k, turn, shift) { count += 1 }
            guard count > best.2 else { continue }
            best = (turn, shift, count)
            // Enough rounds to be 99.9% sure of having seen a pair without mistakes.
            let share = Double(count) / Double(n)
            rounds = share > 0.999 ? 0 : min(rounds, (Foundation.log(0.001) / Foundation.log(1 - share * share)).rounded(.up))
        }
        guard best.2 >= 2 else { return nil }
        for _ in 0..<5 {
            let used = (0..<n).filter { agrees($0, best.0, best.1) }
            guard used.count >= 2 else { return nil }
            let share = 1 / Double(used.count)
            let ma = share * used.reduce(Complex()) { $0 + from[$1] }, mb = share * used.reduce(Complex()) { $0 + to[$1] }
            var top = Complex(), bottom = 0.0
            for i in used {
                let a = from[i] - ma, b = to[i] - mb
                top = top + b * Complex(re: a.re, im: -a.im)
                bottom += a.dot(a)
            }
            guard bottom > 1e-12 else { return nil }
            let turn = (1 / bottom) * top
            best = (turn, mb - turn * ma, used.count)
        }
        return best
    }

    private static let corners = [Complex(re: 0.3, im: 0.2), Complex(re: -0.3, im: -0.2), Complex(re: 0.3, im: -0.2), Complex(re: -0.3, im: 0.2)]

    private static func solve(_ n: Int, _ links: [Link]) -> [AlignPose?] {
        var poses = [AlignPose?](repeating: nil, count: n)
        guard !links.isEmpty else { return poses }
        var weights = links.map { $0.strength * $0.strength }, errors = [Double](repeating: 0, count: links.count)
        var turn: [Complex] = [], shift: [Complex] = []
        for _ in 0..<12 {
            // A link says turn[a] = turn[b] * link.turn and shift[a] = shift[b] + turn[b] * link.shift.
            turn = leastSquares(n, links, weights, links.map(\.turn.log)).map(\.exp)
            shift = leastSquares(n, links, weights, links.map { turn[$0.b] * $0.shift })
            for (k, l) in links.enumerated() {
                errors[k] = corners.map { p in (turn[l.a] * p + shift[l.a] - turn[l.b] * (l.turn * p + l.shift) - shift[l.b]).magnitude }.max()!
                // Links that contradict the others lose their influence.
                let doubt = 1 + errors[k] / 0.02 * (errors[k] / 0.02)
                weights[k] = l.strength * l.strength / (doubt * doubt)
            }
        }
        // Photos from clearly different places form separate groups, each with its own average position.
        var group = Array(0..<n)
        func root(_ start: Int) -> Int { var i = start; while group[i] != i { group[i] = group[group[i]]; i = group[i] }; return i }
        for (k, l) in links.enumerated() where errors[k] < maxError { group[root(l.a)] = root(l.b) }
        for members in Dictionary(grouping: 0..<n, by: root).values where members.count > 1 {
            let average = Complex(re: median(members.map { Foundation.log(turn[$0].magnitude) }), im: median(members.map { turn[$0].phase })).exp
            let moved = members.map { shift[$0] / average }, center = Complex(re: median(moved.map(\.re)), im: median(moved.map(\.im)))
            for (i, m) in zip(members, moved) {
                let z = turn[i] / average, t = m - center
                poses[i] = AlignPose(re: z.re, im: z.im, x: t.re, y: t.im)
            }
        }
        return poses
    }

    private static func median(_ values: [Double]) -> Double {
        let sorted = values.sorted()
        return (sorted[(sorted.count - 1) / 2] + sorted[sorted.count / 2]) / 2
    }

    /// Finds x for which x[a] - x[b] is closest to the target of each link, by conjugate gradients.
    private static func leastSquares(_ n: Int, _ links: [Link], _ weights: [Double], _ targets: [Complex]) -> [Complex] {
        var x = [Complex](repeating: Complex(), count: n), r = x, ap = x
        // Preconditioning with the diagonal keeps the number of steps low. The small value fixes the position of photos without links.
        var diagonal = [Double](repeating: 1e-6, count: n)
        for (k, l) in links.enumerated() {
            let t = weights[k] * targets[k]
            r[l.a] = r[l.a] + t
            r[l.b] = r[l.b] - t
            diagonal[l.a] += weights[k]
            diagonal[l.b] += weights[k]
        }
        var p = zip(r, diagonal).map { (1 / $1) * $0 }
        var rz = zip(r, p).reduce(0) { $0 + $1.0.dot($1.1) }
        let stop = rz * 1e-18
        for _ in 0..<4 * n + 50 where rz > stop && rz > 0 {
            for i in 0..<n { ap[i] = 1e-6 * p[i] }
            for (k, l) in links.enumerated() {
                let d = weights[k] * (p[l.a] - p[l.b])
                ap[l.a] = ap[l.a] + d
                ap[l.b] = ap[l.b] - d
            }
            let pap = zip(p, ap).reduce(0) { $0 + $1.0.dot($1.1) }
            if pap <= 0 { break }
            let alpha = rz / pap
            var next = 0.0
            for i in 0..<n {
                x[i] = x[i] + alpha * p[i]
                r[i] = r[i] - alpha * ap[i]
                next += r[i].dot(r[i]) / diagonal[i]
            }
            for i in 0..<n { p[i] = (1 / diagonal[i]) * r[i] + (next / rz) * p[i] }
            rz = next
        }
        return x
    }
}
