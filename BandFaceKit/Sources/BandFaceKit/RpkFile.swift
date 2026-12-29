// SPDX-License-Identifier: LicenseRef-BandFace
import Foundation
import zlib

/// Typed failures; user-facing text lives in the app (localised there).
public enum RpkError: Error, Sendable {
    /// Not a valid .rpk; the payload is a short technical detail (English, for logs only)
    case invalidFile(String)
    case alreadyInstalled(String)
    /// The band rejected a command or the install request with this status
    case rejected(Int)
    case transferDenied
    case tooManyParts
    case missingSha
    /// Unexpected or malformed answer; short technical detail
    case badResponse(String)
    /// Браслет сам повідомив, що не прийняв застосунок (код із 20/2)
    case installFailed(Int)
    case installUnconfirmed
    case deleteUnconfirmed
}

/// How well a package matches what is known about the band (informational, never blocks installation).
public enum RpkCompatibility: Sendable { case compatible, notGuaranteed, notForBand }

/// Reads only the manifest (and the icon); the original signed archive is transmitted unchanged.
public struct RpkFile: Sendable {
    public let data: [UInt8]
    public let id: String
    public let name: String
    public let versionName: String
    public let versionCode: UInt32
    /// PNG of the app icon from the package, if any
    public let icon: [UInt8]?
    public let features: [String]
    public let deviceTypes: [String]
    public let minAPILevel: Int?
    public let minPlatformVersion: Int?
    public var size: Int { data.count }
    public var md5: [UInt8] { BandCrypto.md5(data) }

    /// Modules the band firmware is known to provide, and the newest platform / API level seen on working packages.
    static let knownModules: Set<String> = [
        "system.fetch", "system.request", "system.uploadtask", "system.sensor", "system.geolocation", "system.router",
        "system.app", "system.configuration", "system.folme", "system.battery", "system.brightness", "system.interconnect",
        "system.vibrator", "system.cipher", "system.crypto", "system.device", "system.event", "system.file",
        "system.internal.messagecenter", "system.storage", "system.media", "system.prompt", "system.audio", "system.record",
    ]
    static let knownPlatformVersion = 1200
    static let knownAPILevel = 1

    public var compatibility: RpkCompatibility {
        guard deviceTypes.contains("watch") else { return deviceTypes.isEmpty ? .notGuaranteed : .notForBand }
        if features.contains(where: { !Self.knownModules.contains($0) }) { return .notGuaranteed }
        if let api = minAPILevel, api > Self.knownAPILevel { return .notGuaranteed }
        if let platform = minPlatformVersion, platform > Self.knownPlatformVersion { return .notGuaranteed }
        return .compatible
    }

    public init(data: Data) throws {
        guard data.count >= 22, data.count <= 64 * 1024 * 1024 else {
            throw RpkError.invalidFile("size must be 22 bytes to 64 MB")
        }
        let original = [UInt8](data)
        let manifest = try RpkZIP.manifest(in: original)
        struct Feature: Decodable { let name: String? }
        struct Manifest: Decodable {
            let package: String; let name: String; let versionName: String?; let versionCode: UInt32?
            let icon: String?; let features: [Feature]?; let deviceTypeList: [String]?
            let minAPILevel: Int?; let minPlatformVersion: Int?
        }
        let parsed: Manifest
        do { parsed = try JSONDecoder().decode(Manifest.self, from: Data(manifest)) }
        catch { throw RpkError.invalidFile("cannot read manifest.json") }
        guard !parsed.package.isEmpty, parsed.package.utf8.count <= 255,
              parsed.package.range(of: "^[A-Za-z0-9_][A-Za-z0-9_.-]*$", options: .regularExpression) != nil,
              !parsed.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            throw RpkError.invalidFile("manifest.json has no valid package or name")
        }
        self.data = original; id = parsed.package; name = parsed.name
        versionName = parsed.versionName ?? ""; versionCode = parsed.versionCode ?? 1
        features = (parsed.features ?? []).compactMap { $0.name }
        deviceTypes = parsed.deviceTypeList ?? []
        minAPILevel = parsed.minAPILevel; minPlatformVersion = parsed.minPlatformVersion
        // The icon is optional: any problem reading it just means no icon.
        if let path = parsed.icon?.drop(while: { $0 == "/" }), !path.isEmpty,
           let png = try? RpkZIP.entry(named: String(path), maxSize: 512 * 1024, in: original),
           png.starts(with: [0x89, 0x50, 0x4E, 0x47]) {
            icon = png
        } else {
            icon = nil
        }
    }
}

// Bounded ZIP central-directory reader. Supports stored/deflate entries and data
// descriptors, including signed archives with a signing block before the directory.
// ZIP64, split archives and encrypted manifests are deliberately rejected.
enum RpkZIP {
    static func manifest(in bytes: [UInt8]) throws -> [UInt8] {
        guard let result = try entry(named: "manifest.json", maxSize: 1024 * 1024, in: bytes) else {
            throw RpkError.invalidFile("manifest.json missing")
        }
        return result
    }

    /// Contents of one archive entry (nil if absent); size-limited, checksum-verified.
    static func entry(named target: String, maxSize: Int, in bytes: [UInt8]) throws -> [UInt8]? {
        func fail(_ message: String) -> RpkError { .invalidFile(message) }
        func u16(_ at: Int) -> Int { Int(bytes[at]) | Int(bytes[at + 1]) << 8 }
        func u32(_ at: Int) -> Int { u16(at) | u16(at + 2) << 16 }
        guard bytes.count >= 22 else { throw fail("truncated ZIP") }
        let floor = max(0, bytes.count - 65557)
        guard let end = stride(from: bytes.count - 22, through: floor, by: -1).first(where: {
            u32($0) == 0x06054b50 && $0 + 22 + u16($0 + 20) == bytes.count
        }) else { throw fail("ZIP directory not found") }
        let count = u16(end + 10), length = u32(end + 12), start = u32(end + 16)
        guard u16(end + 4) == 0, u16(end + 6) == 0, u16(end + 8) == count,
              count < 65535, start <= end, length <= end - start else { throw fail("ZIP64 or split ZIP unsupported") }
        var at = start
        var result: [UInt8]?
        for _ in 0..<count {
            guard at + 46 <= start + length, u32(at) == 0x02014b50 else { throw fail("corrupt ZIP directory") }
            let flags = u16(at + 8), method = u16(at + 10), crc = UInt32(u32(at + 16))
            let packed = u32(at + 20), size = u32(at + 24), nameLength = u16(at + 28)
            let next = at + 46 + nameLength + u16(at + 30) + u16(at + 32)
            guard next <= start + length else { throw fail("truncated ZIP entry") }
            let name = String(bytes: bytes[(at + 46)..<(at + 46 + nameLength)], encoding: .utf8)
            if name == target {
                guard result == nil else { throw fail("several entries \(target)") }
                guard flags & 1 == 0, [0, 8].contains(method), size > 0, size <= maxSize, packed <= 2 * maxSize else {
                    throw fail("unsupported or oversized \(target)")
                }
                let local = u32(at + 42)
                guard local + 30 <= start, u32(local) == 0x04034b50,
                      u16(local + 8) == method, u16(local + 6) & 1 == 0 else { throw fail("bad \(target) header") }
                let dataStart = local + 30 + u16(local + 26) + u16(local + 28)
                guard dataStart <= start, packed <= start - dataStart else { throw fail("truncated \(target)") }
                let localName = bytes[(local + 30)..<(local + 30 + u16(local + 26))]
                guard Array(localName) == Array(target.utf8) else { throw fail("\(target) name mismatch") }
                let compressed = Array(bytes[dataStart..<(dataStart + packed)])
                let output = method == 0 ? compressed : try inflate(compressed, size: size)
                guard output.count == size, Checksum.crc32(output) == crc else { throw fail("\(target) checksum mismatch") }
                result = output
            }
            at = next
        }
        guard at == start + length else { throw fail("corrupt ZIP directory") }
        return result
    }

    private static func inflate(_ source: [UInt8], size: Int) throws -> [UInt8] {
        var stream = z_stream()
        guard inflateInit2_(&stream, -MAX_WBITS, ZLIB_VERSION, Int32(MemoryLayout<z_stream>.size)) == Z_OK else {
            throw RpkError.invalidFile("ZIP decoder error")
        }
        defer { inflateEnd(&stream) }
        var input = source, output = [UInt8](repeating: 0, count: size)
        let status = input.withUnsafeMutableBufferPointer { inputBuffer in
            output.withUnsafeMutableBufferPointer { outputBuffer in
                stream.next_in = inputBuffer.baseAddress; stream.avail_in = uInt(inputBuffer.count)
                stream.next_out = outputBuffer.baseAddress; stream.avail_out = uInt(outputBuffer.count)
                return zlib.inflate(&stream, Z_FINISH)
            }
        }
        guard status == Z_STREAM_END, stream.total_out == size, stream.total_in == source.count else {
            throw RpkError.invalidFile("corrupt compressed manifest.json")
        }
        return output
    }
}
