import CoreImage
import ImageIO
import UniformTypeIdentifiers

/// Upright, premultiplied BGRA pixels in the sRGB color space.
struct Pixels {
    var data: [UInt8], width: Int, height: Int

    init(data: [UInt8], width: Int, height: Int) { (self.data, self.width, self.height) = (data, width, height) }

    init?(_ image: CGImage) {
        (width, height) = (image.width, image.height)
        data = [UInt8](repeating: 0, count: width * height * 4)
        let (w, h) = (width, height)
        let drawn = data.withUnsafeMutableBytes { Self.draw(image, into: $0.baseAddress!, width: w, height: h, rowBytes: w * 4) }
        if !drawn { return nil }
    }

    /// Converts to sRGB as well.
    static func draw(_ image: CGImage, into memory: UnsafeMutableRawPointer, width: Int, height: Int, rowBytes: Int) -> Bool {
        guard let context = CGContext(data: memory, width: width, height: height, bitsPerComponent: 8, bytesPerRow: rowBytes, space: .srgb,
                                      bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue) else { return false }
        context.interpolationQuality = .high
        context.setBlendMode(.copy)
        context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        return true
    }

    /// Scales by averaging, for fingerprints and aligning.
    func resized(_ nw: Int, _ nh: Int) -> Pixels {
        var result = [UInt8](repeating: 0, count: nw * nh * 4)
        data.withUnsafeBufferPointer { from in
            result.withUnsafeMutableBufferPointer { to in
                for y in 0..<nh {
                    let y0 = y * height / nh, y1 = max(y0 + 1, (y + 1) * height / nh)
                    for x in 0..<nw {
                        let x0 = x * width / nw, x1 = max(x0 + 1, (x + 1) * width / nw)
                        var sum = SIMD4<Int>.zero
                        for sy in y0..<y1 {
                            for i in stride(from: (sy * width + x0) * 4, to: (sy * width + x1) * 4, by: 4) {
                                sum &+= SIMD4(Int(from[i]), Int(from[i + 1]), Int(from[i + 2]), Int(from[i + 3]))
                            }
                        }
                        let n = (y1 - y0) * (x1 - x0), o = (y * nw + x) * 4
                        for c in 0..<4 { to[o + c] = UInt8(sum[c] / n) }
                    }
                }
            }
        }
        return Pixels(data: result, width: nw, height: nh)
    }
}

enum ImageLoader {
    static let maxTexture = 16384.0

    /// - Parameter scale: Gives the wanted scale for the upright width and height. The result is never enlarged.
    static func decode(_ path: String, scale: (Double, Double) -> Double) throws -> CGImage {
        try autoreleasepool {
            let url = URL(fileURLWithPath: path)
            guard let source = CGImageSourceCreateWithURL(url as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary) else { throw AppError("Unreadable: \(path)") }
            if isRaw(path), let image = RawImage.develop(url, scale: scale) { return image }
            guard let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
                  var w = properties[kCGImagePropertyPixelWidth] as? Double, var h = properties[kCGImagePropertyPixelHeight] as? Double, w > 0, h > 0 else {
                throw AppError("Unreadable: \(path)")
            }
            if (properties[kCGImagePropertyOrientation] as? Int ?? 1) >= 5 { swap(&w, &h) }
            // ImageIO decodes a JPEG at a reduced size straight away, which matters for the 48 megapixel photos of drones and phones.
            let longest = max(1, (max(w, h) * min(1, scale(w, h))).rounded())
            let options = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true,
                           kCGImageSourceShouldCacheImmediately: true, kCGImageSourceThumbnailMaxPixelSize: longest] as CFDictionary
            guard let image = CGImageSourceCreateThumbnailAtIndex(source, 0, options) else { throw AppError("Unreadable: \(path)") }
            return image
        }
    }

    /// The size of the upright photo, without decoding it when possible.
    static func size(_ path: String) throws -> CGSize {
        if isRaw(path) {
            var size: CGSize?
            _ = try decode(path) { size = CGSize(width: $0, height: $1); return 0.05 }
            if let size { return size }
        }
        guard let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary),
              let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let w = properties[kCGImagePropertyPixelWidth] as? Double, let h = properties[kCGImagePropertyPixelHeight] as? Double, w > 0, h > 0 else { throw AppError("Unreadable: \(path)") }
        return (properties[kCGImagePropertyOrientation] as? Int ?? 1) >= 5 ? CGSize(width: h, height: w) : CGSize(width: w, height: h)
    }

    static func isRaw(_ path: String) -> Bool { (path as NSString).pathExtension.lowercased() == "dng" }

    /// Loads a photo for drawing, not much larger than needed for the given frame. Nil when unreadable.
    static func load(_ path: String, frame: CGSize, fit: FitMode) -> CIImage? {
        let image = try? decode(path) { w, h in
            let sx = frame.width / w, sy = frame.height / h
            return min(fit == .fill ? max(sx, sy) : min(sx, sy), maxTexture / max(w, h))
        }
        return image.flatMap(drawable)
    }

    /// Puts the pixels in memory that the graphics processor reads directly.
    static func drawable(_ image: CGImage) -> CIImage? {
        var buffer: CVPixelBuffer?
        let options = [kCVPixelBufferIOSurfacePropertiesKey: [:], kCVPixelBufferMetalCompatibilityKey: true] as CFDictionary
        guard CVPixelBufferCreate(nil, image.width, image.height, kCVPixelFormatType_32BGRA, options, &buffer) == kCVReturnSuccess, let buffer else { return nil }
        CVPixelBufferLockBaseAddress(buffer, [])
        defer { CVPixelBufferUnlockBaseAddress(buffer, []) }
        guard Pixels.draw(image, into: CVPixelBufferGetBaseAddress(buffer)!, width: image.width, height: image.height, rowBytes: CVPixelBufferGetBytesPerRow(buffer)) else { return nil }
        return CIImage(cvPixelBuffer: buffer, options: [.colorSpace: CGColorSpace.srgb])
    }
}

/// Develops DNG photos with the raw engine of macOS.
enum RawImage {
    private static let context = CIContext(options: [.cacheIntermediates: false])

    static func develop(_ url: URL, scale: (Double, Double) -> Double) -> CGImage? {
        guard let filter = CIRAWFilter(imageURL: url) else { return nil }
        let size = filter.nativeSize
        guard size.width > 0, size.height > 0 else { return nil }
        // Whether the photo is sideways is not certain here, so the size has to be enough either way.
        let wanted = min(1, max(scale(size.width, size.height), scale(size.height, size.width)))
        filter.scaleFactor = Float(wanted)
        // Plain light without automatic corrections: brightness per photo would make a timelapse flicker.
        filter.boostAmount = 0
        filter.boostShadowAmount = 0
        filter.baselineExposure = 0
        filter.exposure = 0
        filter.isGamutMappingEnabled = false
        filter.extendedDynamicRangeAmount = 0
        if filter.isLocalToneMapSupported { filter.localToneMapAmount = 0 }
        guard let output = filter.outputImage, !output.extent.isInfinite, !output.extent.isEmpty else { return nil }
        let bounds = output.extent.integral, w = Int(bounds.width), h = Int(bounds.height)
        var light = [UInt16](repeating: 0, count: w * h * 4)
        light.withUnsafeMutableBytes {
            context.render(output, toBitmap: $0.baseAddress!, rowBytes: w * 8, bounds: bounds, format: .RGBA16, colorSpace: CGColorSpace(name: CGColorSpace.linearSRGB)!)
        }
        var pixels = [UInt8](repeating: 255, count: w * h * 4)
        for i in stride(from: 0, to: pixels.count, by: 4) {
            for c in 0..<3 { pixels[i + c] = toneCurve[Int(light[i + c])] }
        }
        guard let data = CGDataProvider(data: Data(pixels) as CFData) else { return nil }
        return CGImage(width: w, height: h, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: w * 4, space: .srgb,
                       bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipLast.rawValue), provider: data, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
    }

    /// Linear light to sRGB with the contrast cameras give their own JPEGs. Measured for the Windows app on pairs of a
    /// DNG and JPEG that a drone made of the same scene.
    private static let toneCurve: [UInt8] = {
        let x = [0, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.35, 0.5, 0.8, 1].map { $0.squareRoot() }
        let value = [0.0, 9, 18, 34, 73, 121, 170, 215, 237, 250, 255]
        // Interpolates between square roots, where the points are evenly spread, with a monotone cubic.
        let n = x.count, slope = (0..<n - 1).map { (value[$0 + 1] - value[$0]) / (x[$0 + 1] - x[$0]) }
        let tangent = (0..<n).map { $0 == 0 ? slope[0] : $0 == n - 1 ? slope[n - 2] : 2 * slope[$0 - 1] * slope[$0] / (slope[$0 - 1] + slope[$0]) }
        var k = 0
        return (0..<65536).map { v in
            let p = (Double(v) / 65535).squareRoot()
            while k < n - 2 && p > x[k + 1] { k += 1 }
            let h = x[k + 1] - x[k], t = (p - x[k]) / h, t2 = t * t, t3 = t2 * t
            let start = (2 * t3 - 3 * t2 + 1) * value[k] + (t3 - 2 * t2 + t) * h * tangent[k]
            let end = (3 * t2 - 2 * t3) * value[k + 1] + (t3 - t2) * h * tangent[k + 1]
            return UInt8(min(max((start + end).rounded(), 0), 255))
        }
    }()
}

enum ImageScanner {
    static let extensions: Set<String> = ["jpg", "jpeg", "jpe", "jfif", "png", "bmp", "gif", "tif", "tiff", "webp", "heic", "heif", "avif", "dng"]
    static let types = [UTType.jpeg, .png, .bmp, .gif, .tiff, .webP, .heic, .heif] + ["public.avif", "com.adobe.raw-image"].compactMap { UTType($0) }

    static func isImage(_ path: String) -> Bool { extensions.contains((path as NSString).pathExtension.lowercased()) }

    static func isFolder(_ path: String) -> Bool {
        var folder: ObjCBool = false
        return FileManager.default.fileExists(atPath: path, isDirectory: &folder) && folder.boolValue
    }

    /// Lists the images in a folder without opening them. Throws when the folder itself cannot be read.
    static func list(_ folder: String, recursive: Bool, token: Token? = nil) throws -> [String] {
        // Paths must start with the folder as it was given, also when that is a link to another place. Otherwise the same
        // photo would seem to be a new one next time.
        let root = URL(fileURLWithPath: folder, isDirectory: true).resolvingSymlinksInPath(), base = folder.hasSuffix("/") ? folder : folder + "/"
        let keys: [URLResourceKey] = [.isRegularFileKey], options: FileManager.DirectoryEnumerationOptions = [.skipsHiddenFiles, .skipsPackageDescendants]
        let top = try FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: keys, options: options)
        func image(_ url: URL, _ relative: String) throws -> String? {
            try token?.check()
            guard isImage(relative), (try? url.resourceValues(forKeys: Set(keys)))?.isRegularFile == true else { return nil }
            return base + relative
        }
        guard recursive, let all = FileManager.default.enumerator(at: root, includingPropertiesForKeys: keys, options: options.union(.producesRelativePathURLs), errorHandler: { _, _ in true }) else {
            return try top.compactMap { try image($0, $0.lastPathComponent) }
        }
        return try all.lazy.compactMap { $0 as? URL }.compactMap { try image($0, $0.relativePath) }
    }

    static func readAll(_ files: [String], progress: Progress? = nil, token: Token) throws -> (images: [ImageItem], unreadable: Int) {
        let done = Counter(), lock = NSLock()
        var found = [ImageItem?](repeating: nil, count: files.count)
        try found.withUnsafeMutableBufferPointer { slots in
            nonisolated(unsafe) let slots = slots
            try parallel(files.count, token: token) { i in
                let item = read(files[i])
                lock.withLock { slots[i] = item }
                let d = done.add()
                if d % 25 == 0 || d == files.count { progress?(d, files.count) }
            }
        }
        let images = found.compactMap { $0 }
        return (images, files.count - images.count)
    }

    /// Reads one image's dates, or returns nil when it is not a readable image.
    static func read(_ path: String) -> ImageItem? {
        let url = URL(fileURLWithPath: path)
        guard let source = CGImageSourceCreateWithURL(url as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary), CGImageSourceGetCount(source) > 0,
              let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any], (properties[kCGImagePropertyPixelWidth] as? Int ?? 0) > 0,
              let file = fileInfo(path) else { return nil }
        let exif = properties[kCGImagePropertyExifDictionary] as? [CFString: Any] ?? [:], tiff = properties[kCGImagePropertyTIFFDictionary] as? [CFString: Any] ?? [:]
        var dates = [exif[kCGImagePropertyExifDateTimeOriginal], exif[kCGImagePropertyExifDateTimeDigitized]]
        if ImageLoader.isRaw(path) { dates.append(tiff[kCGImagePropertyTIFFDateTime]) }
        return ImageItem(path: path, dateTaken: dates.lazy.compactMap { ($0 as? String).flatMap(exifDate) }.first, fileNameDate: dateFromFileName(url.lastPathComponent),
                         fileCreated: file.created, fileModified: file.modified, fileSize: file.size,
                         location: (properties[kCGImagePropertyGPSDictionary] as? [CFString: Any]).flatMap(location))
    }

    static func fileInfo(_ path: String) -> (size: Int64, created: Date, modified: Date)? {
        guard let a = try? FileManager.default.attributesOfItem(atPath: path), let size = a[.size] as? Int64, let modified = a[.modificationDate] as? Date else { return nil }
        return (size, a[.creationDate] as? Date ?? modified, modified)
    }

    private static func location(_ gps: [CFString: Any]) -> GeoPoint? {
        guard let latitude = gps[kCGImagePropertyGPSLatitude] as? Double, let longitude = gps[kCGImagePropertyGPSLongitude] as? Double else { return nil }
        let below = (gps[kCGImagePropertyGPSAltitudeRef] as? Int) == 1
        return GeoPoint(checking: gps[kCGImagePropertyGPSLatitudeRef] as? String == "S" ? -latitude : latitude,
                        gps[kCGImagePropertyGPSLongitudeRef] as? String == "W" ? -longitude : longitude,
                        (gps[kCGImagePropertyGPSAltitude] as? Double).map { below ? -$0 : $0 })
    }

    private static func exifDate(_ text: String) -> Date? {
        // The camera's own clock, without a time zone.
        guard let m = text.firstMatch(of: /^\s*(\d{4}):(\d\d):(\d\d) (\d\d):(\d\d):(\d\d)/) else { return nil }
        let t = WallTime(Int(m.1)!, Int(m.2)!, Int(m.3)!, Int(m.4)!, Int(m.5)!, Int(m.6)!)
        return t.isValid && (1900..<2200).contains(t.year) ? t.date : nil
    }

    private static let nameDate = try! NSRegularExpression(pattern:
        #"(?<!\d)((?:19|20)\d\d)([-_.]?)(0[1-9]|1[0-2])\2(0[1-9]|[12]\d|3[01])(?:(?:[-_. T]{0,3}|\s(?:at|om)\s)([01]\d|2[0-3])[-_.]?([0-5]\d)[-_.]?([0-5]\d)(?=\D|\d{3}(?:\D|$)|$)|(?!\d))"#)

    /// Recognizes names such as IMG_20240131_142530.jpg, IMG-20240131-WA0001.jpg and 2024-01-31 14.25.30.png.
    static func dateFromFileName(_ name: String) -> Date? {
        let text = name as NSString
        guard let m = nameDate.firstMatch(in: name, range: NSRange(location: 0, length: text.length)) else { return nil }
        func get(_ group: Int) -> Int { let r = m.range(at: group); return r.location == NSNotFound ? 0 : Int(text.substring(with: r)) ?? 0 }
        let t = WallTime(get(1), get(3), get(4), get(5), get(6), get(7))
        return t.isValid ? t.date : nil
    }
}
