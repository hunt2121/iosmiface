// SPDX-License-Identifier: MIT
// RLE «RLEReversed» і формати пікселів (порт 0x140042ec0 / кодеків зображень WatchfaceCompiler).

enum RLE {
    static let magic: UInt32 = 0x5AA5_21E0

    /// Розпакування потоку: c&0x80 — c&0x7F літеральних елементів, інакше повтор елемента c&0x7F разів.
    static func decompress(_ src: [UInt8], from start: Int, outSize: Int, elem E: Int) -> [UInt8] {
        var out: [UInt8] = []
        out.reserveCapacity(outSize)
        var i = start
        let n = src.count
        while i < n {
            let c = Int(src[i]); i += 1
            let k = c & 0x7F
            if c & 0x80 != 0 {
                let m = k * E
                out.append(contentsOf: src.slice(i, min(m, max(0, n - i))))
                i += m
            } else {
                if k > 0 {
                    let el = src.slice(i, E)
                    for _ in 0..<k { out.append(contentsOf: el) }
                }
                i += E
            }
        }
        if out.count >= outSize { return Array(out.prefix(outSize)) }
        return out + [UInt8](repeating: 0, count: outSize - out.count)
    }

    /// Розбір потоку на токени як в оригінальних циферблатах (ULTRA, CHRONO: збіг на всіх унікальних блоках):
    /// серія [k, елемент] (k = minRun...127) або літерал [0x80|k, k елементів] (k = 1...127), мінімальна довжина всього потоку.
    /// Серія починається лише з початку максимальної серії однакових елементів (або продовжує її) і береться
    /// жадібними шматками (127, 127, ..., залишок). При рівній вазі береться менше k.
    static func compress(_ src: [UInt8], elem E: Int, minRun: Int = 3) -> [UInt8] {
        let n = src.count
        if n == 0 { return [] }
        let N = (n + E - 1) / E
        var s = src                                   // неповний останній елемент доповнюється нулями
        s += [UInt8](repeating: 0, count: N * E - n)
        func same(_ a: Int, _ b: Int) -> Bool {
            for k in 0..<E where s[a * E + k] != s[b * E + k] { return false }
            return true
        }
        // rl[i] — довжина серії, що закінчується на елементі i-1; rs[j] — довжина серії, що починається з j
        var rl = [Int](repeating: 0, count: N + 1)
        if N >= 1 { for i in 1...N { rl[i] = (i >= 2 && same(i - 1, i - 2)) ? rl[i - 1] + 1 : 1 } }
        var rs = [Int](repeating: 1, count: N + 1)
        if N >= 2 { for j in stride(from: N - 2, through: 0, by: -1) { rs[j] = same(j, j + 1) ? rs[j + 1] + 1 : 1 } }
        let INF = 1 << 29
        // стан 0: останній токен — літерал (або початок), стан 1: останній токен — серія
        var g = [[Int]](repeating: [Int](repeating: INF, count: N + 1), count: 2)
        var pk = [[Int]](repeating: [Int](repeating: 0, count: N + 1), count: 2)
        var ps = [[Int]](repeating: [Int](repeating: 0, count: N + 1), count: 2)
        g[0][0] = 0; g[1][0] = 0
        for i in 1...N {
            var best = INF, bk = 0, bs = 0
            for k in 1...min(127, i) {
                let prev = min(g[0][i - k], g[1][i - k])
                if prev >= INF { continue }
                let c = prev + 1 + k * E
                if c < best { best = c; bk = k; bs = g[0][i - k] <= g[1][i - k] ? 0 : 1 }
            }
            g[0][i] = best; pk[0][i] = bk; ps[0][i] = bs
            best = INF; bk = 0; bs = 0
            let maxRun = min(127, rl[i])
            if maxRun >= minRun {
                for k in minRun...maxRun {
                    let j = i - k
                    if k != min(127, rs[j]) { continue }                       // жадібні шматки
                    let start = j == 0 || !same(j - 1, j)
                    for st in 0..<2 {
                        if g[st][j] >= INF { continue }
                        if !(start || (st == 1 && same(j - 1, j))) { continue }   // не всередині серії, крім продовження ланцюга
                        let c = g[st][j] + 1 + E
                        if c < best { best = c; bk = k; bs = st }
                    }
                }
            }
            g[1][i] = best; pk[1][i] = bk; ps[1][i] = bs
        }
        var toks: [(Int, Bool)] = []
        var p = N
        var state = g[1][N] < g[0][N] ? 1 : 0
        while p > 0 {
            let k = pk[state][p]
            toks.append((k, state == 1))
            let ns = ps[state][p]
            p -= k; state = ns
        }
        var out: [UInt8] = []
        out.reserveCapacity(min(g[0][N], g[1][N]))
        var q = 0
        for (k, run) in toks.reversed() {
            if run {
                out.append(UInt8(k)); out.append(contentsOf: s[(q * E)..<(q * E + E)]); q += k
            } else {
                out.append(UInt8(0x80 | k)); out.append(contentsOf: s[(q * E)..<((q + k) * E)]); q += k
            }
        }
        return out
    }

    /// Блок «E0 21 A5 5A, (E | size<<4), потік».
    static func block(_ raw: [UInt8], elem E: Int) -> [UInt8] {
        var w = ByteWriter()
        w.u32(magic)
        w.u32(Int((UInt32(E) & 0xF) | ((UInt32(truncatingIfNeeded: raw.count) << 4) & 0x0FFF_FFFF)))
        w.append(compress(raw, elem: E))
        return w.bytes
    }
}

/// Формати пікселів: 0 — RGBA32 (BGRA у файлі), 6 — RGB565A8, 0x10 — indexed8.
enum PixelFormat {
    static func name(_ f: UInt8) -> String? {
        switch f { case 0: return "RGBA32"; case 6: return "RGB565A8"; case 0x10: return "indexed8"; default: return nil }
    }
    static func bpp(_ f: UInt8) -> Int { f == 0 ? 4 : (f == 6 ? 3 : 1) }

    /// Сирі дані -> RGBA8888.
    static func decode(_ fmt: UInt8, _ raw: [UInt8], _ w: Int, _ h: Int) throws -> [UInt8] {
        let n = w * h
        var out = [UInt8](repeating: 0, count: n * 4)
        switch fmt {
        case 0:
            for i in 0..<n {
                out[i * 4] = raw.u8(i * 4 + 2); out[i * 4 + 1] = raw.u8(i * 4 + 1)
                out[i * 4 + 2] = raw.u8(i * 4); out[i * 4 + 3] = raw.u8(i * 4 + 3)
            }
        case 6:
            for i in 0..<n {
                let v = Int(raw.u16(i * 3))
                let r5 = v >> 11, g6 = (v >> 5) & 0x3F, b5 = v & 0x1F
                out[i * 4] = UInt8((r5 * 255 + 15) / 31)
                out[i * 4 + 1] = UInt8((g6 * 255 + 31) / 63)
                out[i * 4 + 2] = UInt8((b5 * 255 + 15) / 31)
                out[i * 4 + 3] = raw.u8(i * 3 + 2)
            }
        case 0x10:
            for i in 0..<n {
                let p = Int(raw.u8(1024 + i)) * 4
                out[i * 4] = raw.u8(p + 2); out[i * 4 + 1] = raw.u8(p + 1)
                out[i * 4 + 2] = raw.u8(p); out[i * 4 + 3] = raw.u8(p + 3)
            }
        default:
            throw FaceCompilerError("Unknown color format: \(fmt) (\(hexUpper(UInt32(fmt), width: 2)))")
        }
        return out
    }

    /// RGBA8888 -> сирі дані формату.
    static func encode(_ fmt: UInt8, _ rgba: [UInt8], _ w: Int, _ h: Int) throws -> [UInt8] {
        let n = w * h
        switch fmt {
        case 0:
            var out = [UInt8](repeating: 0, count: n * 4)
            for i in 0..<n {
                out[i * 4] = rgba[i * 4 + 2]; out[i * 4 + 1] = rgba[i * 4 + 1]
                out[i * 4 + 2] = rgba[i * 4]; out[i * 4 + 3] = rgba[i * 4 + 3]
            }
            return out
        case 6:
            var out = [UInt8](repeating: 0, count: n * 3)
            for i in 0..<n {
                let r = Int(Double(rgba[i * 4]) * 31.0 / 255.0)
                let g = Int(Double(rgba[i * 4 + 1]) * 63.0 / 255.0)
                let b = Int(Double(rgba[i * 4 + 2]) * 31.0 / 255.0)
                let v = ((r << 6 | g) << 5 | b) & 0xFFFF
                out[i * 3] = UInt8(v & 0xFF); out[i * 3 + 1] = UInt8(v >> 8); out[i * 3 + 2] = rgba[i * 4 + 3]
            }
            return out
        case 0x10:
            var index: [UInt32: Int] = [:]
            var cols: [UInt32] = []
            var idx = [UInt8](repeating: 0, count: n)
            for i in 0..<n {
                let c = UInt32(rgba[i * 4]) | UInt32(rgba[i * 4 + 1]) << 8 | UInt32(rgba[i * 4 + 2]) << 16 | UInt32(rgba[i * 4 + 3]) << 24
                if let k = index[c] { idx[i] = UInt8(k); continue }
                if cols.count >= 256 { throw FaceCompilerError("Image has more than 256 colors!") }
                index[c] = cols.count; idx[i] = UInt8(cols.count); cols.append(c)
            }
            // доповнення нулями: якщо колір 0 трапився пізніше — індекс першої появи
            var pal = [UInt8](repeating: 0, count: 1024)
            for (k, c) in cols.enumerated() {
                pal[k * 4] = UInt8((c >> 16) & 0xFF); pal[k * 4 + 1] = UInt8((c >> 8) & 0xFF)
                pal[k * 4 + 2] = UInt8(c & 0xFF); pal[k * 4 + 3] = UInt8(c >> 24)
            }
            return pal + idx
        default:
            throw FaceCompilerError("Unknown color format: \(fmt) (\(hexUpper(UInt32(fmt), width: 2)))")
        }
    }
}
