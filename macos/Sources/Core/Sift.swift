import Accelerate
import Foundation

/// Recognizable points in a gray image, with a description of their surroundings that survives shifting, turning,
/// scaling and other light (Lowe, 2004).
struct Sift {
    static let length = 128

    struct Point { var x: Float, y: Float }
    private struct Plane {
        let width: Int, height: Int
        var data: [Float]
        func at<T>(_ body: (UnsafePointer<Float>) -> T) -> T { data.withUnsafeBufferPointer { body($0.baseAddress!) } }
    }
    private struct Candidate { let octave: Int, layer: Int; let x: Float, y: Float, scale: Float, response: Float }

    private static let layers = 3, sigma = 1.6, edge: Float = 10, border = 5

    /// Points in order of strength, and 128 numbers for each.
    static func detect(_ gray: [UInt8], width: Int, height: Int, count: Int, contrast: Float) -> (points: [Point], descriptors: [Float]) {
        // Twice the size shows finer details.
        var image = Plane(width: width * 2, height: height * 2, data: enlarged(gray, width, height))
        image = blurred(image, (sigma * sigma - 1).squareRoot())
        let k = pow(2, 1 / Double(layers))
        let steps = (1..<layers + 3).map { i in let before = pow(k, Double(i - 1)) * sigma; return before * (k * k - 1).squareRoot() }

        var octaves: [[Plane]] = [], candidates: [Candidate] = []
        let octaveCount = max(1, Int((log2(Double(min(image.width, image.height))) - 2).rounded()))
        for octave in 0..<octaveCount {
            guard min(image.width, image.height) > 2 * border + 2 else { break }
            var planes = [image]
            for step in steps { planes.append(blurred(planes.last!, step)) }
            candidates += extremes(planes, octave: octave, contrast: contrast)
            image = halved(planes[layers])
            octaves.append(planes)
        }
        candidates.sort { $0.response > $1.response }

        var points: [Point] = [], descriptors: [Float] = []
        descriptors.reserveCapacity(count * length)
        for c in candidates.prefix(count) {
            let plane = octaves[c.octave][c.layer], size = Float(1 << c.octave) / 2
            plane.at { data in
                for angle in directions(data, plane.width, plane.height, c) where points.count < count {
                    points.append(Point(x: c.x * size, y: c.y * size))
                    describe(data, plane.width, plane.height, c, angle, into: &descriptors)
                }
            }
            if points.count >= count { break }
        }
        return (points, descriptors)
    }

    private static func enlarged(_ gray: [UInt8], _ w: Int, _ h: Int) -> [Float] {
        var result = [Float](repeating: 0, count: w * h * 4)
        gray.withUnsafeBufferPointer { g in result.withUnsafeMutableBufferPointer { r in
            for y in 0..<h {
                let below = min(y + 1, h - 1) * w
                for x in 0..<w {
                    let a = Float(g[y * w + x]), b = Float(g[y * w + min(x + 1, w - 1)]), c = Float(g[below + x]), d = Float(g[below + min(x + 1, w - 1)])
                    let o = y * 4 * w + x * 2
                    r[o] = a; r[o + 1] = (a + b) / 2; r[o + 2 * w] = (a + c) / 2; r[o + 2 * w + 1] = (a + b + c + d) / 4
                }
            }
        } }
        return result
    }

    private static func halved(_ p: Plane) -> Plane {
        let w = p.width / 2, h = p.height / 2
        return p.at { from in
            Plane(width: w, height: h, data: [Float](unsafeUninitializedCapacity: w * h) { to, n in
                for y in 0..<h { for x in 0..<w { to[y * w + x] = from[y * 2 * p.width + x * 2] } }
                n = w * h
            })
        }
    }

    private static func blurred(_ p: Plane, _ sigma: Double) -> Plane {
        let radius = max(1, Int((sigma * 4).rounded(.up)))
        var kernel = (-radius...radius).map { Float(exp(-Double($0 * $0) / (2 * sigma * sigma))) }
        let sum = kernel.reduce(0, +)
        for i in kernel.indices { kernel[i] /= sum }
        var input = p.data
        let result = [Float](unsafeUninitializedCapacity: input.count) { output, n in
            input.withUnsafeMutableBufferPointer { i in
                var from = vImage_Buffer(data: i.baseAddress!, height: vImagePixelCount(p.height), width: vImagePixelCount(p.width), rowBytes: p.width * 4)
                var to = vImage_Buffer(data: output.baseAddress!, height: vImagePixelCount(p.height), width: vImagePixelCount(p.width), rowBytes: p.width * 4)
                vImageSepConvolve_PlanarF(&from, &to, nil, 0, 0, kernel, UInt32(kernel.count), kernel, UInt32(kernel.count), 0, 0,
                                          vImage_Flags(kvImageEdgeExtend | kvImageDoNotTile))
            }
            n = i(p)
        }
        func i(_ p: Plane) -> Int { p.width * p.height }
        return Plane(width: p.width, height: p.height, data: result)
    }

    /// Points that differ more from their surroundings than all neighbors, also those one step sharper and blurrier.
    private static func extremes(_ planes: [Plane], octave: Int, contrast: Float) -> [Candidate] {
        let w = planes[0].width, h = planes[0].height
        let differences = zip(planes, planes.dropFirst()).map { a, b in vDSP.subtract(b.data, a.data) }
        var result: [Candidate] = []
        let threshold = 0.5 * contrast / Float(layers) * 255
        let pointers = differences.map { UnsafeMutableBufferPointer<Float>.allocate(capacity: $0.count) }
        for (p, d) in zip(pointers, differences) { _ = p.initialize(from: d) }
        defer { for p in pointers { p.deallocate() } }
        for layer in 1...layers {
            let low = pointers[layer - 1].baseAddress!, at = pointers[layer].baseAddress!, high = pointers[layer + 1].baseAddress!
            for y in border..<h - border {
                for x in border..<w - border {
                    let i = y * w + x, v = at[i]
                    guard abs(v) > threshold else { continue }
                    var extreme = true
                    if v > 0 {
                        guard v >= at[i - 1], v >= at[i + 1], v >= at[i - w], v >= at[i + w] else { continue }
                        loop: for row in [i - w, i, i + w] { for n in row - 1...row + 1 where at[n] > v || low[n] > v || high[n] > v { extreme = false; break loop } }
                    } else {
                        guard v <= at[i - 1], v <= at[i + 1], v <= at[i - w], v <= at[i + w] else { continue }
                        loop: for row in [i - w, i, i + w] { for n in row - 1...row + 1 where at[n] < v || low[n] < v || high[n] < v { extreme = false; break loop } }
                    }
                    if extreme, let c = refine(pointers, w, h, octave, layer, x, y, contrast) { result.append(c) }
                }
            }
        }
        return result
    }

    /// Finds the exact position between pixels, and drops points that are faint or lie on a line.
    private static func refine(_ d: [UnsafeMutableBufferPointer<Float>], _ w: Int, _ h: Int, _ octave: Int, _ firstLayer: Int, _ firstX: Int, _ firstY: Int, _ contrast: Float) -> Candidate? {
        var layer = firstLayer, x = firstX, y = firstY
        for _ in 0..<5 {
            let i = y * w + x, low = d[layer - 1], at = d[layer], high = d[layer + 1], unit: Float = 1 / 255
            let g = SIMD3(at[i + 1] - at[i - 1], at[i + w] - at[i - w], high[i] - low[i]) * unit / 2
            let v2 = at[i] * 2
            let xx = (at[i + 1] + at[i - 1] - v2) * unit, yy = (at[i + w] + at[i - w] - v2) * unit, ss = (high[i] + low[i] - v2) * unit
            let xy = (at[i + w + 1] - at[i + w - 1] - at[i - w + 1] + at[i - w - 1]) * unit / 4
            let xs = (high[i + 1] - high[i - 1] - low[i + 1] + low[i - 1]) * unit / 4, ys = (high[i + w] - high[i - w] - low[i + w] + low[i - w]) * unit / 4
            // Solves the 3 by 3 system with Cramer's rule.
            let cx = yy * ss - ys * ys, cy = xs * ys - xy * ss, cs = xy * ys - xs * yy, det = xx * cx + xy * cy + xs * cs
            guard abs(det) > 1e-20 else { return nil }
            let ox = -(g.x * cx + g.y * cy + g.z * cs) / det
            let oy = -(g.x * cy + g.y * (xx * ss - xs * xs) + g.z * (xy * xs - xx * ys)) / det
            let os = -(g.x * cs + g.y * (xy * xs - xx * ys) + g.z * (xx * yy - xy * xy)) / det
            if abs(ox) < 0.5, abs(oy) < 0.5, abs(os) < 0.5 {
                let value = at[i] * unit + (g.x * ox + g.y * oy + g.z * os) / 2
                guard abs(value) * Float(layers) >= contrast else { return nil }
                let trace = xx + yy, area = xx * yy - xy * xy
                guard area > 0, trace * trace * edge < (edge + 1) * (edge + 1) * area else { return nil }
                return Candidate(octave: octave, layer: layer, x: Float(x) + ox, y: Float(y) + oy,
                                 scale: Float(sigma) * pow(2, (Float(layer) + os) / Float(layers)), response: abs(value))
            }
            guard max(abs(ox), abs(oy), abs(os)) < 1e6 else { return nil }
            x += Int(ox.rounded()); y += Int(oy.rounded()); layer += Int(os.rounded())
            guard (1...layers).contains(layer), (border..<w - border).contains(x), (border..<h - border).contains(y) else { return nil }
        }
        return nil
    }

    /// The main directions of the edges around a point, in radians.
    private static func directions(_ p: UnsafePointer<Float>, _ w: Int, _ h: Int, _ c: Candidate) -> [Float] {
        let bins = 36, radius = Int((4.5 * c.scale).rounded()), falloff = -1 / (2 * 2.25 * c.scale * c.scale)
        let px = Int(c.x.rounded()), py = Int(c.y.rounded())
        var histogram = [Float](repeating: 0, count: bins)
        for y in max(1, py - radius)...min(h - 2, py + radius) {
            for x in max(1, px - radius)...min(w - 2, px + radius) {
                let i = y * w + x, dx = p[i + 1] - p[i - 1], dy = p[i + w] - p[i - w]
                let weight = exp(Float((x - px) * (x - px) + (y - py) * (y - py)) * falloff)
                let bin = Int((atan2(dy, dx) * Float(bins) / (2 * .pi)).rounded())
                histogram[(bin + bins) % bins] += weight * (dx * dx + dy * dy).squareRoot()
            }
        }
        let smooth = (0..<bins).map { i in
            func at(_ o: Int) -> Float { histogram[(i + o + bins) % bins] }
            return (at(-2) + at(2)) / 16 + (at(-1) + at(1)) / 4 + at(0) * 6 / 16
        }
        let highest = smooth.max()!
        return (0..<bins).compactMap { i in
            let l = smooth[(i + bins - 1) % bins], r = smooth[(i + 1) % bins], v = smooth[i]
            guard v > l, v > r, v >= highest * 0.8 else { return nil }
            return (Float(i) + 0.5 * (l - r) / (l - 2 * v + r)) * 2 * .pi / Float(bins)
        }
    }

    /// Edge directions in 4 by 4 regions around the point, turned along with it.
    private static func describe(_ p: UnsafePointer<Float>, _ w: Int, _ h: Int, _ c: Candidate, _ angle: Float, into result: inout [Float]) {
        let d = 4, n = 8, cell = 3 * c.scale
        let radius = min(Int((cell * 1.41421356 * Float(d + 1) / 2).rounded()), Int(Double(w * w + h * h).squareRoot()))
        let cosine = cos(angle) / cell, sine = sin(angle) / cell, px = Int(c.x.rounded()), py = Int(c.y.rounded())
        withUnsafeTemporaryAllocation(of: Float.self, capacity: (d + 2) * (d + 2) * n) { histogram in
            histogram.initialize(repeating: 0)
            for y in max(1, py - radius)...min(h - 2, py + radius) {
                for x in max(1, px - radius)...min(w - 2, px + radius) {
                    let ox = Float(x - px), oy = Float(y - py)
                    let rx = ox * cosine + oy * sine, ry = oy * cosine - ox * sine
                    let cx = rx + Float(d) / 2 - 0.5, cy = ry + Float(d) / 2 - 0.5
                    guard cx > -1, cx < Float(d), cy > -1, cy < Float(d) else { continue }
                    let i = y * w + x, dx = p[i + 1] - p[i - 1], dy = p[i + w] - p[i - w]
                    var turn = (atan2(dy, dx) - angle) * Float(n) / (2 * .pi)
                    turn -= (turn / Float(n)).rounded(.down) * Float(n)
                    let value = (dx * dx + dy * dy).squareRoot() * exp((rx * rx + ry * ry) / -Float(d * d) * 2)
                    let x0 = cx.rounded(.down), y0 = cy.rounded(.down), t0 = turn.rounded(.down)
                    let fx = cx - x0, fy = cy - y0, ft = turn - t0
                    let first = Int(t0) % n, second = (first + 1) % n, at = ((Int(y0) + 1) * (d + 2) + Int(x0) + 1) * n
                    for (o, weight) in [(0, (1 - fx) * (1 - fy)), (n, fx * (1 - fy)), ((d + 2) * n, (1 - fx) * fy), ((d + 3) * n, fx * fy)] as [(Int, Float)] {
                        histogram[at + o + first] += value * weight * (1 - ft)
                        histogram[at + o + second] += value * weight * ft
                    }
                }
            }
            var values = [Float]()
            values.reserveCapacity(length)
            for y in 1...d { for x in 1...d { for b in 0..<n { values.append(histogram[(y * (d + 2) + x) * n + b]) } } }
            // A single strong edge must not count for everything.
            let limit = vDSP.sumOfSquares(values).squareRoot() * 0.2
            values = vDSP.clip(values, to: 0...max(limit, 1e-12))
            // The square root of the share of the total compares better than the plain values.
            result += vForce.sqrt(vDSP.divide(values, vDSP.sum(values) + 1e-6))
        }
    }

    /// Evens out shadows and sunlight, which differ more between photos than the scene itself: a histogram equalization
    /// per region with limited contrast (CLAHE).
    static func evened(_ gray: [UInt8], width: Int, height: Int, limit: Double, tiles: Int = 8) -> [UInt8] {
        let tw = (width + tiles - 1) / tiles, th = (height + tiles - 1) / tiles, area = tw * th
        func mirror(_ v: Int, _ size: Int) -> Int { v < size ? v : max(0, 2 * size - 2 - v) }
        let clip = max(1, Int(limit * Double(area) / 256))
        var tables = [Float](repeating: 0, count: tiles * tiles * 256)
        for ty in 0..<tiles {
            for tx in 0..<tiles {
                var histogram = [Int](repeating: 0, count: 256)
                for y in ty * th..<(ty + 1) * th {
                    let row = mirror(y, height) * width
                    for x in tx * tw..<(tx + 1) * tw { histogram[Int(gray[row + mirror(x, width)])] += 1 }
                }
                var excess = 0
                for i in 0..<256 where histogram[i] > clip { excess += histogram[i] - clip; histogram[i] = clip }
                for i in 0..<256 { histogram[i] += excess / 256 }
                let rest = excess % 256
                if rest > 0 { for i in stride(from: 0, to: 256, by: max(256 / rest, 1)).prefix(rest) { histogram[i] += 1 } }
                var sum = 0
                for i in 0..<256 { sum += histogram[i]; tables[(ty * tiles + tx) * 256 + i] = min(255, (Float(sum) * 255 / Float(area)).rounded()) }
            }
        }
        var result = [UInt8](repeating: 0, count: width * height)
        for y in 0..<height {
            let fy = Float(y) / Float(th) - 0.5, y0 = fy.rounded(.down), wy = fy - y0
            let top = max(0, Int(y0)) * tiles, bottom = min(tiles - 1, Int(y0) + 1) * tiles
            for x in 0..<width {
                let fx = Float(x) / Float(tw) - 0.5, x0 = fx.rounded(.down), wx = fx - x0
                let left = max(0, Int(x0)), right = min(tiles - 1, Int(x0) + 1), v = Int(gray[y * width + x])
                let a = tables[(top + left) * 256 + v] * (1 - wx) + tables[(top + right) * 256 + v] * wx
                let b = tables[(bottom + left) * 256 + v] * (1 - wx) + tables[(bottom + right) * 256 + v] * wx
                result[y * width + x] = UInt8((a * (1 - wy) + b * wy).rounded())
            }
        }
        return result
    }
}
