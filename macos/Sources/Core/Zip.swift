import Foundation
import zlib

private let chunk = 1 << 20

/// Writes a ZIP file, also larger than 4 GB in total.
final class ZipWriter {
    private let file: FileHandle
    private var directory = Data(), count = 0, offset: UInt64 = 0

    init(_ url: URL) throws {
        guard FileManager.default.createFile(atPath: url.path, contents: nil) else { throw AppError(L.savingFailedFile) }
        file = try FileHandle(forWritingTo: url)
    }

    /// Copies a file without compressing it: photos are compressed already.
    func add(_ name: String, copying input: FileHandle, token: Token) throws {
        let start = offset
        try write(header(name, method: 0, crc: 0, packed: 0, size: 0))
        var crc = crc32(0, nil, 0), size: UInt64 = 0
        while true {
            try token.check()
            let more = try autoreleasepool { () -> Bool in
                guard let data = try input.read(upToCount: chunk), !data.isEmpty else { return false }
                crc = data.withUnsafeBytes { crc32(crc, $0.bindMemory(to: UInt8.self).baseAddress, uInt(data.count)) }
                size += UInt64(data.count)
                try write(data)
                return true
            }
            if !more { break }
        }
        guard size < 0xFFFF_FFFF else { throw AppError("Too large: \(name)") }
        // The checksum was not known before.
        try file.seek(toOffset: start)
        try file.write(contentsOf: header(name, method: 0, crc: UInt32(crc), packed: UInt32(size), size: UInt32(size)))
        try file.seek(toOffset: offset)
        list(name, method: 0, crc: UInt32(crc), packed: UInt32(size), size: UInt32(size), at: start)
    }

    func add(_ name: String, compressing data: Data) throws {
        let start = offset, packed = try deflated(data)
        let crc = UInt32(data.withUnsafeBytes { crc32(0, $0.bindMemory(to: UInt8.self).baseAddress, uInt(data.count)) })
        try write(header(name, method: 8, crc: crc, packed: UInt32(packed.count), size: UInt32(data.count)))
        try write(packed)
        list(name, method: 8, crc: crc, packed: UInt32(packed.count), size: UInt32(data.count), at: start)
    }

    func finish() throws {
        let start = offset, size = UInt64(directory.count)
        try write(directory)
        var end = Data()
        if start >= 0xFFFF_FFFF || count >= 0xFFFF {
            let at = offset
            end.put(UInt32(0x0606_4B50), UInt64(44), UInt16(45), UInt16(45), UInt32(0), UInt32(0), UInt64(count), UInt64(count), size, start)
            end.put(UInt32(0x0706_4B50), UInt32(0), at, UInt32(1))
        }
        let few = UInt16(min(count, 0xFFFF))
        end.put(UInt32(0x0605_4B50), UInt16(0), UInt16(0), few, few, UInt32(min(size, 0xFFFF_FFFF)), UInt32(min(start, 0xFFFF_FFFF)), UInt16(0))
        try write(end)
        try file.close()
    }

    private func write(_ data: Data) throws {
        try file.write(contentsOf: data)
        offset += UInt64(data.count)
    }

    // Flag 0x800: names are UTF-8. The fixed date is 1 January 1980, the first one possible.
    private func header(_ name: String, method: UInt16, crc: UInt32, packed: UInt32, size: UInt32) -> Data {
        var h = Data()
        h.put(UInt32(0x0403_4B50), UInt16(20), UInt16(0x800), method, UInt16(0), UInt16(0x21), crc, packed, size, UInt16(name.utf8.count), UInt16(0))
        return h + Data(name.utf8)
    }

    private func list(_ name: String, method: UInt16, crc: UInt32, packed: UInt32, size: UInt32, at start: UInt64) {
        let far = start >= 0xFFFF_FFFF
        directory.put(UInt32(0x0201_4B50), UInt16(45), UInt16(far ? 45 : 20), UInt16(0x800), method, UInt16(0), UInt16(0x21), crc, packed, size)
        directory.put(UInt16(name.utf8.count), UInt16(far ? 12 : 0), UInt16(0), UInt16(0), UInt16(0), UInt32(0), far ? UInt32.max : UInt32(start))
        directory.append(contentsOf: name.utf8)
        if far { directory.put(UInt16(1), UInt16(8), start) }
        count += 1
    }

    private func deflated(_ data: Data) throws -> Data {
        var z = z_stream()
        guard deflateInit2_(&z, Z_DEFAULT_COMPRESSION, Z_DEFLATED, -15, 8, Z_DEFAULT_STRATEGY, ZLIB_VERSION, Int32(MemoryLayout<z_stream>.size)) == Z_OK else { throw AppError("zlib") }
        defer { deflateEnd(&z) }
        var input = data, output = Data(count: Int(deflateBound(&z, uLong(data.count))))
        let size = output.count
        let status = input.withUnsafeMutableBytes { i in
            output.withUnsafeMutableBytes { o in
                (z.next_in, z.avail_in) = (i.bindMemory(to: UInt8.self).baseAddress, uInt(i.count))
                (z.next_out, z.avail_out) = (o.bindMemory(to: UInt8.self).baseAddress, uInt(size))
                return deflate(&z, Z_FINISH)
            }
        }
        guard status == Z_STREAM_END else { throw AppError("zlib") }
        return output.prefix(Int(z.total_out))
    }
}

/// Reads the files in a ZIP by name.
final class ZipReader {
    struct Damaged: Error {}
    private struct Entry { let method: UInt16, crc: UInt32, packed: UInt64, size: UInt64, offset: UInt64 }

    private let file: FileHandle
    private var entries: [String: Entry] = [:]

    init(_ url: URL) throws {
        file = try FileHandle(forReadingFrom: url)
        let length = try file.seekToEnd()
        let tail = try read(length - min(length, 65_557 + 20), Int(min(length, 65_557 + 20)))
        guard tail.count >= 22, let end = (0...tail.count - 22).reversed().first(where: { tail.u32($0) == 0x0605_4B50 }) else { throw Damaged() }
        var count = UInt64(tail.u16(end + 10)), size = UInt64(tail.u32(end + 12)), start = UInt64(tail.u32(end + 16))
        if end >= 20, tail.u32(end - 20) == 0x0706_4B50 {
            let more = try read(tail.u64(end - 12), 56)
            guard more.u32(0) == 0x0606_4B50 else { throw Damaged() }
            (count, size, start) = (more.u64(32), more.u64(40), more.u64(48))
        }
        guard size <= length, start <= length - size, count <= size / 46 else { throw Damaged() }
        let list = try read(start, Int(size))
        var at = 0
        for _ in 0..<count {
            guard at + 46 <= list.count, list.u32(at) == 0x0201_4B50 else { throw Damaged() }
            let name = Int(list.u16(at + 28)), extra = Int(list.u16(at + 30)), comment = Int(list.u16(at + 32)), next = at + 46 + name + extra + comment
            guard next <= list.count else { throw Damaged() }
            var packed = UInt64(list.u32(at + 20)), full = UInt64(list.u32(at + 24)), offset = UInt64(list.u32(at + 42))
            var e = at + 46 + name
            while e + 4 <= at + 46 + name + extra { // Large values are in an extra field, only when they do not fit.
                let id = list.u16(e), end = e + 4 + Int(list.u16(e + 2))
                guard end <= list.count else { throw Damaged() }
                var v = e + 4
                func large(_ value: inout UInt64) { if value == 0xFFFF_FFFF, v + 8 <= end { value = list.u64(v); v += 8 } }
                if id == 1 { large(&full); large(&packed); large(&offset) }
                e = end
            }
            entries[String(decoding: list[at + 46..<at + 46 + name], as: UTF8.self)] =
                Entry(method: list.u16(at + 10), crc: list.u32(at + 16), packed: packed, size: full, offset: offset)
            at = next
        }
    }

    func contains(_ name: String) -> Bool { entries[name] != nil }

    func data(_ name: String, limit: Int = 1 << 30) throws -> Data {
        guard let e = entries[name], e.size <= limit else { throw Damaged() }
        var result = Data()
        try extract(name, token: Token()) { result.append($0) }
        return result
    }

    /// Passes on the contents in parts, and checks them at the end.
    func extract(_ name: String, token: Token, _ write: (Data) throws -> Void) throws {
        guard let entry = entries[name] else { throw Damaged() }
        let header = try read(entry.offset, 30)
        guard header.u32(0) == 0x0403_4B50 else { throw Damaged() }
        try file.seek(toOffset: entry.offset + 30 + UInt64(header.u16(26)) + UInt64(header.u16(28)))
        var left = entry.packed, crc = crc32(0, nil, 0), written: UInt64 = 0
        func pass(_ data: Data) throws {
            written += UInt64(data.count)
            guard written <= entry.size else { throw Damaged() }
            crc = data.withUnsafeBytes { crc32(crc, $0.bindMemory(to: UInt8.self).baseAddress, uInt(data.count)) }
            try write(data)
        }
        func input() throws -> Data {
            try token.check()
            guard left > 0, let data = try file.read(upToCount: Int(min(left, UInt64(chunk)))), !data.isEmpty else { throw Damaged() }
            left -= UInt64(data.count)
            return data
        }
        switch entry.method {
        case 0: while left > 0 { try autoreleasepool { try pass(try input()) } }
        case 8:
            var z = z_stream()
            guard inflateInit2_(&z, -15, ZLIB_VERSION, Int32(MemoryLayout<z_stream>.size)) == Z_OK else { throw Damaged() }
            defer { inflateEnd(&z) }
            var output = [UInt8](repeating: 0, count: chunk), status = Z_OK
            while status != Z_STREAM_END {
                var data = try input()
                try data.withUnsafeMutableBytes { bytes in
                    (z.next_in, z.avail_in) = (bytes.bindMemory(to: UInt8.self).baseAddress, uInt(bytes.count))
                    repeat {
                        let made = output.withUnsafeMutableBufferPointer { o -> Int in
                            (z.next_out, z.avail_out) = (o.baseAddress, uInt(chunk))
                            status = inflate(&z, Z_NO_FLUSH)
                            return chunk - Int(z.avail_out)
                        }
                        guard status == Z_OK || status == Z_STREAM_END || status == Z_BUF_ERROR else { throw Damaged() }
                        try pass(Data(output[..<made]))
                    } while status != Z_STREAM_END && z.avail_out == 0
                }
            }
        default: throw Damaged()
        }
        guard written == entry.size, UInt32(crc) == entry.crc else { throw Damaged() }
    }

    private func read(_ offset: UInt64, _ count: Int) throws -> Data {
        guard offset <= UInt64(Int64.max) else { throw Damaged() }
        try file.seek(toOffset: offset)
        let data = count == 0 ? Data() : try file.read(upToCount: count) ?? Data()
        guard data.count == count else { throw Damaged() }
        return data
    }
}

private extension Data {
    mutating func put(_ values: any FixedWidthInteger...) {
        for value in values { func add<T: FixedWidthInteger>(_ v: T) { Swift.withUnsafeBytes(of: v.littleEndian) { append(contentsOf: $0) } }; add(value) }
    }
    func u16(_ at: Int) -> UInt16 { UInt16(self[startIndex + at]) | UInt16(self[startIndex + at + 1]) << 8 }
    func u32(_ at: Int) -> UInt32 { UInt32(u16(at)) | UInt32(u16(at + 2)) << 16 }
    func u64(_ at: Int) -> UInt64 { UInt64(u32(at)) | UInt64(u32(at + 4)) << 32 }
}
