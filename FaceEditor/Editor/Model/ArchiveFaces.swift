// SPDX-License-Identifier: LicenseRef-BandFace
// Файли циферблатів у zip-архіві. Архів визначається за вмістом (підпис PK), а не за розширенням:
// файл із розширенням .zip, який насправді не архів, відкривається як звичайний.
// Мінімальний читач: збережені (stored) і стиснуті (deflate) файли; шифровані, zip64 і вкладені архіви пропускаються.

import Foundation
import Compression

enum ArchiveFaces {
    struct Item: Identifiable {
        let id = UUID()
        /// Ім'я файла в архіві без теки
        let name: String
        let data: Data
        let faceID: String
        var size: Int { data.count }
    }

    enum Resolution {
        /// Не архів: відкривається як звичайний файл
        case plain
        /// Рівно один файл циферблата: відкривається одразу
        case single(Item)
        /// Кілька: користувач вибирає
        case choose([Item])
        case failed(String)
    }

    /// Не більше, ніж приймає сервер магазину
    private static let maxFile = 4 << 20

    static func resolve(_ data: Data) -> Resolution {
        guard isZip(data) else { return .plain }
        guard let items = faces(in: data) else { return .failed(loc("Архів пошкоджено")) }
        switch items.count {
        case 0: return .failed(loc("В архіві немає файлів циферблата (.bin, .face)"))
        case 1: return .single(items[0])
        default: return .choose(items)
        }
    }

    /// Підпис zip: PK 03 04 (з файлами) або PK 05 06 (порожній)
    static func isZip(_ d: Data) -> Bool {
        guard d.count >= 4 else { return false }
        let s = d.startIndex
        return d[s] == 0x50 && d[s + 1] == 0x4B && ((d[s + 2] == 3 && d[s + 3] == 4) || (d[s + 2] == 5 && d[s + 3] == 6))
    }

    /// ID циферблата з заголовка (підпис 5A A5, цифри з 0x28); nil — це не файл циферблата
    static func faceID(_ d: Data) -> String? {
        guard d.count >= 0x7C else { return nil }
        let b = [UInt8](d.prefix(0x68))
        guard b[0] == 0x5A, b[1] == 0xA5 else { return nil }
        var s = ""
        for i in 0x28..<0x68 {
            if b[i] == 0 { break }
            guard (0x30...0x39).contains(b[i]) else { return nil }
            s.append(Character(UnicodeScalar(b[i])))
        }
        return s.isEmpty ? nil : s
    }

    /// Файли циферблатів в архіві (.bin, .face з правильним заголовком). nil — архів пошкоджено
    static func faces(in data: Data) -> [Item]? {
        let b = [UInt8](data)
        guard b.count >= 22 else { return nil }
        var eocd = -1
        var i = b.count - 22
        let lowest = max(0, b.count - 22 - 65535)
        while i >= lowest {
            if le32(b, i) == 0x06054B50 { eocd = i; break }
            i -= 1
        }
        guard eocd >= 0 else { return nil }
        let count = Int(le16(b, eocd + 10))
        let cdOffset = Int(le32(b, eocd + 16))
        guard cdOffset <= b.count else { return nil }
        var p = cdOffset
        var items: [Item] = []
        for _ in 0..<count {
            guard p + 46 <= b.count, le32(b, p) == 0x02014B50 else { return nil }
            let flags = le16(b, p + 8), method = le16(b, p + 10)
            let csize = Int(le32(b, p + 20)), usize = Int(le32(b, p + 24))
            let nlen = Int(le16(b, p + 28)), xlen = Int(le16(b, p + 30)), clen = Int(le16(b, p + 32))
            let local = Int(le32(b, p + 42))
            guard p + 46 + nlen <= b.count else { return nil }
            let nameBytes = Array(b[(p + 46)..<(p + 46 + nlen)])
            p += 46 + nlen + xlen + clen
            let name = String(bytes: nameBytes, encoding: .utf8) ?? String(bytes: nameBytes, encoding: .isoLatin1) ?? ""
            let lower = name.lowercased()
            let short = name.split(separator: "/").last.map(String.init) ?? name
            guard !name.hasSuffix("/"), lower.hasSuffix(".bin") || lower.hasSuffix(".face"),
                  !lower.hasPrefix("__macosx/"), !short.hasPrefix("._"),
                  flags & 1 == 0, usize > 0, usize <= maxFile, csize > 0, csize < 0xFFFF_FFFF,
                  let file = extract(b, local: local, method: method, csize: csize, usize: usize),
                  let id = faceID(file) else { continue }
            items.append(Item(name: short, data: file, faceID: id))
        }
        return items
    }

    private static func extract(_ b: [UInt8], local: Int, method: UInt16, csize: Int, usize: Int) -> Data? {
        guard local + 30 <= b.count, le32(b, local) == 0x04034B50 else { return nil }
        let start = local + 30 + Int(le16(b, local + 26)) + Int(le16(b, local + 28))
        guard start + csize <= b.count else { return nil }
        let packed = Array(b[start..<(start + csize)])
        switch method {
        case 0:
            return csize == usize ? Data(packed) : nil
        case 8:
            var out = [UInt8](repeating: 0, count: usize)
            let n = packed.withUnsafeBufferPointer { src in
                out.withUnsafeMutableBufferPointer { dst in
                    compression_decode_buffer(dst.baseAddress!, usize, src.baseAddress!, csize, nil, COMPRESSION_ZLIB)
                }
            }
            return n == usize ? Data(out) : nil
        default:
            return nil
        }
    }

    private static func le16(_ b: [UInt8], _ i: Int) -> UInt16 { UInt16(b[i]) | UInt16(b[i + 1]) << 8 }
    private static func le32(_ b: [UInt8], _ i: Int) -> UInt32 {
        UInt32(b[i]) | UInt32(b[i + 1]) << 8 | UInt32(b[i + 2]) << 16 | UInt32(b[i + 3]) << 24
    }
}
