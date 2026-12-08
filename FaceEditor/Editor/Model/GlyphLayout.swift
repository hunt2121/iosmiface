// SPDX-License-Identifier: MIT
// Знаки до цифр: мапінг символів на кадри набору цифр і розкладка рядка (еталонна модель для редактора, перегляду й тестів).
// Кадри набору: 0–9 цифри, 10 мінус, 11 крапка (їх бере браслет сам), 12 і далі — додаткові знаки.
import Foundation

enum Glyphs {
    static let minus = 10, dot = 11, colon = 12, slash = 13, percent = 14, degree = 15, plus = 16,
               capC = 17, capF = 18, capK = 19, smallK = 20, capM = 21, smallM = 22, dash = 23, blank = 24
    /// Кількість кадрів повного набору (0–24)
    static let count = 25
    /// Знаки після мінуса й крапки: кадри 12…24
    static let extra = [":", "/", "%", "\u{00B0}", "+", "C", "F", "K", "k", "M", "m", "\u{2212}\u{2212}", " "]

    /// Кадр для символу; nil, якщо символу в наборі немає
    static func index(_ c: Character) -> Int? {
        if let d = c.wholeNumberValue, c.isASCII, (0...9).contains(d) { return d }
        switch c {
        case "-", "\u{2212}", "\u{2013}": return minus
        case ".", ",": return dot
        case ":": return colon
        case "/": return slash
        case "%": return percent
        case "\u{00B0}": return degree
        case "+": return plus
        case "C": return capC
        case "F": return capF
        case "K": return capK
        case "k": return smallK
        case "M": return capM
        case "m": return smallM
        case " ": return blank
        default: return nil
        }
    }
}

struct GlyphPlacement { var ch: Character; var frame: Int; var x: Int; var w: Int }

struct GlyphLine {
    var items: [GlyphPlacement] = []
    /// Символи, яких немає в наборі (замінені на запасний кадр або пропущені)
    var missing: [Character] = []
    var width = 0
    /// Лівий край рядка в контейнері після вирівнювання
    var left = 0
    /// Рядок ширший за контейнер (обрізатиметься)
    var overflow = false
}

enum GlyphLayout {
    /// Розкладка рядка в потоці: X наступного = X поточного + ширина гліфа + інтервал (ширина кожного своя, не найбільшої цифри).
    /// frameWidth(i) — ширина кадру i або ≤0, якщо кадру нема. Порожнє значення (nil/"") дає прочерк.
    /// Символ без кадру замінюється запасним (мінус) або пропускається. align: 0 — ліворуч, 1 — по центру, 2 — праворуч.
    static func layout(_ s: String?, frameWidth: (Int) -> Int, spacing: Int, container: Int, align: Int) -> GlyphLine {
        var line = GlyphLine()
        func has(_ f: Int) -> Bool { f >= 0 && frameWidth(f) > 0 }
        var chars = Array(s ?? "")
        let dashMark: Character = "\u{0001}"
        if chars.isEmpty { chars = has(Glyphs.dash) ? [dashMark] : ["-", "-"] }
        var x = 0
        for ch in chars {
            var f = ch == dashMark ? Glyphs.dash : (Glyphs.index(ch) ?? -1)
            if !has(f) {
                line.missing.append(ch)
                if has(Glyphs.minus) { f = Glyphs.minus } else { continue }
            }
            let w = frameWidth(f)
            line.items.append(GlyphPlacement(ch: ch, frame: f, x: x, w: w))
            x += w + spacing
        }
        line.width = line.items.isEmpty ? 0 : x - spacing
        line.overflow = line.width > container
        let free = container - line.width
        line.left = max(0, align == 1 ? free / 2 : align == 2 ? free : 0)
        for i in line.items.indices { line.items[i].x += line.left }
        return line
    }
}
