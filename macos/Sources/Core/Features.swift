import Accelerate
import Foundation

/// Compact visual fingerprint: where edges are and how they run (composition, largely independent of lighting) plus the
/// colors per region. The same as in the Windows app: it recognizes the same scene, not the same concept.
final class ImageFeatures: Sendable {
    private static let size = 80, border = 1, full = 82, cells = 10, cellSize = 8, bins = 8, grid = 4
    private static let edgeCount = cells * cells * bins, colorCount = grid * grid * 3

    private let edges: [Float], colors: [Float] // cells * cells * bins, and grid * grid * (L, a, b)
    private init(_ edges: [Float], _ colors: [Float]) { (self.edges, self.colors) = (edges, colors) }

    /// Changes whenever fingerprints are computed differently, so that stored ones are not mixed up.
    static let formatVersion: Int32 = 1
    static let byteCount = (edgeCount + colorCount) * 2

    /// As 16-bit floating point numbers.
    var data: Data {
        var from = edges + colors, to = [UInt16](repeating: 0, count: edges.count + colors.count)
        let n = from.count
        from.withUnsafeMutableBytes { f in to.withUnsafeMutableBytes { t in
            var a = vImage_Buffer(data: f.baseAddress!, height: 1, width: vImagePixelCount(n), rowBytes: n * 4)
            var b = vImage_Buffer(data: t.baseAddress!, height: 1, width: vImagePixelCount(n), rowBytes: n * 2)
            vImageConvert_PlanarFtoPlanar16F(&a, &b, 0)
        } }
        return to.withUnsafeBytes { Data($0) }
    }

    init(data: Data) {
        let n = Self.edgeCount + Self.colorCount
        var from = [UInt16](repeating: 0, count: n), to = [Float](repeating: 0, count: n)
        _ = from.withUnsafeMutableBytes { data.copyBytes(to: $0) }
        from.withUnsafeMutableBytes { f in to.withUnsafeMutableBytes { t in
            var a = vImage_Buffer(data: f.baseAddress!, height: 1, width: vImagePixelCount(n), rowBytes: n * 2)
            var b = vImage_Buffer(data: t.baseAddress!, height: 1, width: vImagePixelCount(n), rowBytes: n * 4)
            vImageConvert_Planar16FtoPlanarF(&a, &b, 0)
        } }
        (edges, colors) = (Array(to[..<Self.edgeCount]), Array(to[Self.edgeCount...]))
    }

    static func compute(_ path: String) -> ImageFeatures? {
        guard let image = try? ImageLoader.decode(path, scale: { 2 * Double(full) / min($0, $1) }), let pixels = Pixels(image) else { return nil }
        return from(pixels.resized(full, full).data)
    }

    private static func from(_ bgra: [UInt8]) -> ImageFeatures {
        var light = [Float](repeating: 0, count: full * full), colors = [Float](repeating: 0, count: colorCount)
        for y in 0..<full {
            for x in 0..<full {
                let i = y * full + x, lab = oklab(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4])
                light[i] = lab.x
                let c = (y * grid / full * grid + x * grid / full) * 3
                colors[c] += lab.x; colors[c + 1] += lab.y; colors[c + 2] += lab.z
            }
        }
        let perRegion = Float(full * full) / Float(grid * grid)
        for i in colors.indices { colors[i] /= perRegion }

        var edges = [Float](repeating: 0, count: edgeCount)
        for y in 0..<size {
            for x in 0..<size {
                let i = (y + border) * full + x + border
                let gx = light[i + 1] - light[i - 1], gy = light[i + full] - light[i - full], magnitude = (gx * gx + gy * gy).squareRoot()
                // Direction modulo 180 degrees: a dark-to-light edge equals a light-to-dark one (day versus night).
                var angle = atan2(gy, gx) / Float.pi
                if angle < 0 { angle += 1 }
                let bin = angle * Float(bins), b0 = Int(bin) % bins, f = bin - bin.rounded(.down)
                let cell = (y / cellSize * cells + x / cellSize) * bins
                edges[cell + b0] += magnitude * (1 - f)
                edges[cell + (b0 + 1) % bins] += magnitude * f
            }
        }
        // Normalize per cell for light independence. The constant keeps noise in flat areas (sky) small.
        for c in stride(from: 0, to: edges.count, by: bins) {
            let norm = edges[c..<c + bins].reduce(0) { $0 + $1 * $1 }.squareRoot() + 0.6
            for i in c..<c + bins { edges[i] /= norm }
        }
        // Remove what every image has in common, so unrelated images score around zero.
        for b in 0..<bins {
            let range = stride(from: b, to: edges.count, by: bins), mean = range.reduce(0) { $0 + edges[$1] } / Float(cells * cells)
            for i in range { edges[i] -= mean }
        }
        return ImageFeatures(edges, colors)
    }

    /// Similarity from 0 (nothing alike) to 1 (identical).
    func compare(to other: ImageFeatures, _ mode: MatchMode) -> Double {
        func composition() -> Double {
            // Try small shifts, so a handheld photo of the same scene still matches.
            var best = 0.0
            for dy in -1...1 { for dx in -1...1 { best = max(best, Self.correlate(edges, other.edges, dx, dy)) } }
            return best.squareRoot() // Spread the useful range over the slider.
        }
        func color() -> Double {
            var sum = 0.0
            for i in stride(from: 0, to: colors.count, by: 3) {
                // Brightness counts less than hue: it changes with the weather and time of day.
                let l = Double(colors[i] - other.colors[i]) * 0.35, a = Double(colors[i + 1] - other.colors[i + 1]), b = Double(colors[i + 2] - other.colors[i + 2])
                sum += (l * l + a * a + b * b).squareRoot()
            }
            return exp(-sum / Double(Self.grid * Self.grid) * 12)
        }
        let score = switch mode {
        case .composition: composition()
        case .colors: color()
        case .balanced: 0.7 * composition() + 0.3 * color()
        }
        return min(max(score, 0), 1)
    }

    private static func correlate(_ a: [Float], _ b: [Float], _ dx: Int, _ dy: Int) -> Double {
        var dot = 0.0, na = 0.0, nb = 0.0
        let width = vDSP_Length((cells - abs(dx)) * bins)
        a.withUnsafeBufferPointer { a in b.withUnsafeBufferPointer { b in
            for y in max(0, -dy)..<cells - max(0, dy) {
                let ra = a.baseAddress! + (y * cells + max(0, -dx)) * bins, rb = b.baseAddress! + ((y + dy) * cells + max(0, dx)) * bins
                var d: Float = 0, sa: Float = 0, sb: Float = 0
                vDSP_dotpr(ra, 1, rb, 1, &d, width)
                vDSP_svesq(ra, 1, &sa, width)
                vDSP_svesq(rb, 1, &sb, width)
                dot += Double(d); na += Double(sa); nb += Double(sb)
            }
        } }
        // Two images without any detail are equal as far as composition goes.
        if na < 1e-6 && nb < 1e-6 { return 1 }
        return na < 1e-6 || nb < 1e-6 ? 0 : dot / (na * nb).squareRoot()
    }

    private static func oklab(_ r8: UInt8, _ g8: UInt8, _ b8: UInt8) -> SIMD3<Float> {
        let r = linear[Int(r8)], g = linear[Int(g8)], b = linear[Int(b8)]
        let l = cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
        let m = cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
        let s = cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        return SIMD3(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                     0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s)
    }

    private static let linear: [Float] = (0..<256).map { let c = Float($0) / 255; return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4) }
}

enum SimilarityScorer {
    /// Computes missing fingerprints on all cores. Returns them in the order of the images.
    static func features(_ paths: [String], progress: Progress?, token: Token) throws -> [ImageFeatures?] {
        let done = Counter(), lock = NSLock()
        var result = [ImageFeatures?](repeating: nil, count: paths.count)
        try result.withUnsafeMutableBufferPointer { slots in
            nonisolated(unsafe) let slots = slots
            try parallel(paths.count, token: token) { i in
                let features = ImageFeatures.compute(paths[i])
                lock.withLock { slots[i] = features }
                let d = done.add()
                if d % 10 == 0 || d == paths.count { progress?(d, paths.count) }
            }
        }
        return result
    }

    /// Scores each image against its best matching reference.
    static func score(_ images: [ImageItem], _ references: [ImageItem], _ mode: MatchMode, useLocation: Bool) {
        for item in images {
            item.similarity = references.isEmpty || item.features == nil ? nil : references.map { compare($0, item, mode, useLocation: useLocation) }.max()
        }
    }

    static func compare(_ reference: ImageItem, _ item: ImageItem, _ mode: MatchMode, useLocation: Bool) -> Double {
        guard let a = reference.features, let b = item.features else { return 0 }
        let visual = a.compare(to: b, mode)
        guard useLocation, let from = reference.location, let to = item.location else { return visual }
        // The same spot makes the same view likely, even when a building site has changed beyond recognition.
        // The picture must still agree: location closes only part of the gap to a perfect score.
        let distance = from.distance(to: to), nearby = 10.0, bonus = 0.35, elsewhere = 150.0, penalty = 0.85
        return distance > elsewhere ? visual * penalty : visual + (1 - visual) * bonus * exp(-pow(distance / nearby, 2))
    }
}
