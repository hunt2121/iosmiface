// SPDX-License-Identifier: MIT
// Обмеження Xiaomi Smart Band 10 / 11, знайдені на справжніх циферблатах (Б-1: циферблат із фото-фоном зламав прошивку):
//  • у 11 циферблатах Band 10 (14 382 картинки) усі зображення — indexed8; RGB565A8 і RGBA32 не трапляються жодного разу;
//  • DataItemText немає в жодному з 400+ відомих циферблатів — на браслеті не перевірено.
// Тут: зменшення до 256 кольорів (разом із прозорістю), виправлення сховища перед збиранням і перелік ризиків.

import Foundation

public enum Band10 {
    @inline(__always) static func key(_ p: [UInt8], _ o: Int) -> Int {
        Int(p[o] >> 3) << 13 | Int(p[o + 1] >> 3) << 8 | Int(p[o + 2] >> 3) << 3 | Int(p[o + 3] >> 5)
    }
    @inline(__always) static func ch(_ k: Int, _ c: Int) -> Int {
        c == 0 ? k >> 13 : c == 1 ? (k >> 8) & 31 : c == 2 ? (k >> 3) & 31 : k & 7
    }

    /// RGBA w×h, що вміщається в indexed8 (≤ 256 різних RGBA). Якщо вже вміщається — ті самі пікселі.
    /// Медіанний поділ у просторі R5 G5 B5 A3; майже прозорі пікселі (альфа < 8) — один прозорий колір.
    /// Пам'ять — лише по зайнятих комірках простору (раніше 6 масивів по 262 144 Int на кожен виклик); результат той самий.
    public static func to256(_ px: [UInt8], _ w: Int, _ h: Int) -> [UInt8] {
        let n = w * h
        guard n > 0, FaceCatalog.colorCount(px) > 256 else { return px }
        // зайняті комірки: компактний індекс; ключ комірки, кількість і суми каналів
        var slot = [Int: Int32](minimumCapacity: 4096)
        var keyOf: [Int] = [], count: [Int] = [], sr: [Int] = [], sg: [Int] = [], sb: [Int] = [], sa: [Int] = []
        var cell = [Int32](repeating: -1, count: n)          // комірка кожного пікселя (-1 — прозорий)
        var clear = false
        for i in 0..<n {
            let o = i * 4, a = Int(px[o + 3])
            if a < 8 { clear = true; continue }
            let k = key(px, o)
            var c: Int32
            if let e = slot[k] { c = e } else {
                c = Int32(keyOf.count); slot[k] = c
                keyOf.append(k); count.append(0); sr.append(0); sg.append(0); sb.append(0); sa.append(0)
            }
            let ci = Int(c)
            count[ci] += 1; sr[ci] += Int(px[o]); sg[ci] += Int(px[o + 1]); sb[ci] += Int(px[o + 2]); sa[ci] += a
            cell[i] = c
        }
        // перший поділ — усі зайняті комірки за зростанням ключа (як при обході всього простору)
        var boxes: [[Int]] = [Array(keyOf.indices).sorted { keyOf[$0] < keyOf[$1] }]
        let colors = clear ? 255 : 256
        while boxes.count < colors {
            var best = -1, bestScore = 0, bestCh = 0
            for (i, box) in boxes.enumerated() where box.count > 1 {
                var lo = [99, 99, 99, 99], hi = [-1, -1, -1, -1], weight = 0
                for c in box {
                    let k = keyOf[c]
                    for q in 0..<4 { let v = ch(k, q); if v < lo[q] { lo[q] = v }; if v > hi[q] { hi[q] = v } }
                    weight += count[c]
                }
                var c0 = 0, span = -1
                // альфа має 8 рівнів проти 32 у кольорів — зважуємо, щоб її різниця важила так само
                for q in 0..<4 { let s = (hi[q] - lo[q]) * (q == 3 ? 4 : 1); if s > span { span = s; c0 = q } }
                let score = span * weight
                if score > bestScore { bestScore = score; best = i; bestCh = c0 }
            }
            guard best >= 0 else { break }
            let bc = bestCh
            // стабільне сортування за каналом: за рівності лишається попередній порядок (так само в C#)
            let sorted = boxes[best].enumerated().sorted { (ch(keyOf[$0.element], bc), $0.offset) < (ch(keyOf[$1.element], bc), $1.offset) }.map { $0.element }
            let total = sorted.reduce(0) { $0 + count[$1] }
            var acc = 0, cut = 1
            for (j, c) in sorted.enumerated() {
                acc += count[c]
                if acc * 2 >= total { cut = max(1, min(sorted.count - 1, j + 1)); break }
            }
            boxes[best] = Array(sorted[..<cut])
            boxes.append(Array(sorted[cut...]))
        }
        var map = [Int](repeating: 0, count: keyOf.count)
        var pal = [UInt8](repeating: 0, count: boxes.count * 4)
        for (i, box) in boxes.enumerated() {
            var r = 0, g = 0, b = 0, a = 0, weight = 0
            for c in box { r += sr[c]; g += sg[c]; b += sb[c]; a += sa[c]; weight += count[c]; map[c] = i }
            weight = max(weight, 1)
            pal[i * 4] = UInt8(r / weight); pal[i * 4 + 1] = UInt8(g / weight); pal[i * 4 + 2] = UInt8(b / weight); pal[i * 4 + 3] = UInt8(a / weight)
        }
        var out = [UInt8](repeating: 0, count: px.count)
        for i in 0..<n {
            let c = Int(cell[i])
            if c < 0 { continue }   // прозорий: 0,0,0,0
            let o = i * 4, q = map[c] * 4
            out[o] = pal[q]; out[o + 1] = pal[q + 1]; out[o + 2] = pal[q + 2]; out[o + 3] = pal[q + 3]
        }
        return out
    }

    /// Перед збиранням для Band 10/11: кожне Image / ImageArray не у форматі indexed8 стає indexed8
    /// (кадри зменшуються до 256 кольорів алгоритмом to256; якщо кольорів ≤ 256 — результат точний). Змінює лише передане сховище.
    /// Повертає кількість перетворених ресурсів.
    @discardableResult
    public static func fixImages(_ st: MemoryStorage) -> Int {
        guard let xml = st.files["manifest.xml"], let root = try? XML.parse([UInt8](xml)),
              let res = root.first("Resources") else { return 0 }
        var fixed = 0
        for e in res.elements where (e.tag == "Image" || e.tag == "ImageArray") && e.string("format") != "indexed8" {
            let srcs = e.tag == "Image" ? [e.string("src")].compactMap { $0 } : e.all("Image").compactMap { $0.string("src") }
            for s in srcs {
                guard let d = st.read(s), let img = ImageDecoder.decode([UInt8](d)) else { continue }
                try? st.write(s, Data(PNG.encode(img.w, img.h, to256(img.rgba, img.w, img.h))))
            }
            e.set("format", "indexed8")
            fixed += 1
        }
        if fixed > 0 { st.files["manifest.xml"] = Data(XML.print(root)) }
        return fixed
    }

    /// Елементи, яких немає в жодному відомому циферблаті Band 10 (не перевірені на браслеті): тег → кількість.
    public static func untested(_ root: XNode) -> [String: Int] {
        var o: [String: Int] = [:]
        for e in root.first("Resources")?.elements ?? [] where e.tag == "DataItemText" { o[e.tag, default: 0] += 1 }
        return o
    }
}
