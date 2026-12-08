// SPDX-License-Identifier: MIT
// Знаки до цифр: мапінг, розкладка рядка, вирівнювання в 212 px, прочерк, безпечна заміна; кадри знаків (висота, позиції).
import XCTest
@testable import BandFace

final class GlyphLayoutTests: XCTestCase {
    let screen = 212
    /// Набір зі змінними ширинами (вузькі «1», «.», «:»)
    func prop(_ f: Int) -> Int {
        if f == 1 { return 14 }
        if (0...9).contains(f) { return 24 }
        switch f {
        case Glyphs.minus: return 14
        case Glyphs.dot, Glyphs.colon: return 9
        case Glyphs.slash: return 18
        case Glyphs.percent: return 34
        case Glyphs.degree: return 14
        case Glyphs.plus: return 20
        case Glyphs.dash: return 30
        case Glyphs.blank: return 10
        default: return 26
        }
    }
    func full(_ f: Int) -> Int { (0..<Glyphs.count).contains(f) ? prop(f) : 0 }
    func onlyDigits(_ f: Int) -> Int { (0...11).contains(f) ? prop(f) : 0 }
    func uniform(_ f: Int) -> Int { (0..<Glyphs.count).contains(f) ? 24 : 0 }

    func testMapping() {
        for i in 0...9 { XCTAssertEqual(Glyphs.index(Character("\(i)")), i) }
        let m: [(Character, Int)] = [("-", 10), ("\u{2212}", 10), (".", 11), (":", 12), ("/", 13), ("%", 14), ("\u{00B0}", 15), ("+", 16),
                                     ("C", 17), ("F", 18), ("K", 19), ("k", 20), ("M", 21), ("m", 22), (" ", 24)]
        for (c, f) in m { XCTAssertEqual(Glyphs.index(c), f, "\(c)") }
        XCTAssertNil(Glyphs.index("Z"))
        XCTAssertEqual(Glyphs.extra.count, Glyphs.count - 12)
    }

    func testPercentFollowsDigits() {
        for s in ["5%", "42%", "100%", "11%", "88%"] {
            let l = GlyphLayout.layout(s, frameWidth: full, spacing: 0, container: screen, align: 1)
            XCTAssertTrue(l.missing.isEmpty); XCTAssertFalse(l.overflow)
            for i in 1..<l.items.count { XCTAssertEqual(l.items[i - 1].x + l.items[i - 1].w, l.items[i].x) }
            XCTAssertEqual(l.width, s.reduce(0) { $0 + prop(Glyphs.index($1)!) })
        }
        XCTAssertLessThan(GlyphLayout.layout("11%", frameWidth: full, spacing: 0, container: screen, align: 1).width,
                          GlyphLayout.layout("88%", frameWidth: full, spacing: 0, container: screen, align: 1).width)
    }

    func testLinesFitAndKeepOrder() {
        for s in ["-1\u{00B0}", "-15\u{00B0}", "0\u{00B0}", "+5\u{00B0}", "0.5", "12.8K", "10/25", "9:05", "12:48", "-4\u{00B0}", "24\u{00B0}"] {
            for align in 0...2 {
                let l = GlyphLayout.layout(s, frameWidth: full, spacing: 0, container: screen, align: align)
                XCTAssertTrue(l.missing.isEmpty, s); XCTAssertFalse(l.overflow, s)
                XCTAssertEqual(String(l.items.map { $0.ch }), s)
                XCTAssertGreaterThanOrEqual(l.items.first!.x, 0)
                XCTAssertLessThanOrEqual(l.items.last!.x + l.items.last!.w, screen)
                let free = screen - l.width
                XCTAssertEqual(l.left, align == 0 ? 0 : align == 1 ? free / 2 : free)
            }
        }
    }

    func testSpacingBetweenGlyphsOnly() {
        let l = GlyphLayout.layout("42", frameWidth: full, spacing: 3, container: screen, align: 0)
        XCTAssertEqual(l.width, 24 + 3 + 24); XCTAssertEqual(l.items[1].x, 27)
    }

    func testNoDataShowsDash() {
        for s in [nil, ""] as [String?] {
            let d = GlyphLayout.layout(s, frameWidth: full, spacing: 0, container: screen, align: 1)
            XCTAssertEqual(d.items.count, 1); XCTAssertEqual(d.items[0].frame, Glyphs.dash); XCTAssertTrue(d.missing.isEmpty)
        }
        let m = GlyphLayout.layout(nil, frameWidth: onlyDigits, spacing: 0, container: screen, align: 1)
        XCTAssertEqual(m.items.map { $0.frame }, [Glyphs.minus, Glyphs.minus])
    }

    func testMissingSpriteNeverCrashes() {
        for s in ["12%", "-5\u{00B0}C", "8.4K", "Z9", "\u{2603}"] {
            let l = GlyphLayout.layout(s, frameWidth: onlyDigits, spacing: 0, container: screen, align: 1)
            XCTAssertEqual(l.missing.count, s.filter { (Glyphs.index($0) ?? 99) > 11 }.count, s)
            XCTAssertTrue(l.items.allSatisfy { (0...11).contains($0.frame) })
        }
        let none = GlyphLayout.layout("12", frameWidth: { _ in 0 }, spacing: 0, container: screen, align: 1)
        XCTAssertTrue(none.items.isEmpty); XCTAssertEqual(none.width, 0)
    }

    func testBlankKeepsGrid() {
        let a = GlyphLayout.layout(" 8", frameWidth: uniform, spacing: 0, container: screen, align: 0)
        let b = GlyphLayout.layout("08", frameWidth: uniform, spacing: 0, container: screen, align: 0)
        XCTAssertEqual(a.items[1].x, b.items[1].x)
    }

    func testWideLineFlagged() {
        let l = GlyphLayout.layout("1234567890", frameWidth: full, spacing: 0, container: 100, align: 1)
        XCTAssertTrue(l.overflow); XCTAssertEqual(l.left, 0)
    }

    // MARK: кадри знаків (рендер)
    func ink(_ im: RGBAImage) -> (l: Int, t: Int, r: Int, b: Int)? {
        var l = im.w, t = im.h, r = -1, b = -1
        for y in 0..<im.h { for x in 0..<im.w where im.px[(y * im.w + x) * 4 + 3] > 24 { l = min(l, x); r = max(r, x); t = min(t, y); b = max(b, y) } }
        return r < 0 ? nil : (l, t, r, b)
    }

    func withSigns() -> Generator {
        var g = Generator(kind: .digits, color: "#FFFFFF", fontSize: 48, weight: 700, style: "rounded")
        g.minus = true; g.dot = true; g.signs = true
        return g
    }

    func testSignFramesFollowSpec() {
        let fr = AssetFactory.digitFrames(withSigns())
        XCTAssertEqual(fr.count, Glyphs.count)
        XCTAssertTrue(fr.allSatisfy { $0.w == fr[0].w && $0.h == fr[0].h })
        let inks = fr.map { ink($0) }
        let dig = inks.prefix(10).compactMap { $0 }
        let top = dig.map { $0.t }.min()!, bot = dig.map { $0.b }.max()!
        let mid = Double(top + bot) / 2, h = Double(bot - top + 1)
        func m(_ i: Int) -> Double { Double(inks[i]!.t + inks[i]!.b) / 2 }
        for i in [Glyphs.minus, Glyphs.plus, Glyphs.dash] { XCTAssertEqual(m(i), mid, accuracy: 0.15 * h, "кадр \(i)") }
        XCTAssertEqual(m(Glyphs.colon), mid, accuracy: 0.12 * h)
        XCTAssertLessThanOrEqual(Double(abs(inks[Glyphs.dot]!.b - bot)), max(1, 0.025 * h))
        XCTAssertLessThanOrEqual(Double(inks[Glyphs.degree]!.b), mid + 0.1 * h)
        XCTAssertLessThanOrEqual(Double(inks[Glyphs.degree]!.t), Double(top) + max(1, 0.05 * h))
        for i in 0..<Glyphs.blank { XCTAssertNotNil(inks[i], "кадр \(i) порожній"); XCTAssertTrue(inks[i]!.t >= 0 && inks[i]!.b < fr[i].h) }
        XCTAssertNil(inks[Glyphs.blank])
    }

    func testBaseDigitsUnchangedBySigns() {
        let a = AssetFactory.digitFrames(Generator(kind: .digits, color: "#FFFFFF", fontSize: 48, weight: 700, style: "rounded"))
        let b = AssetFactory.digitFrames(withSigns())
        for i in 0..<10 { XCTAssertEqual(a[i].w, b[i].w); XCTAssertEqual(a[i].px, b[i].px) }
    }
}
