// SPDX-License-Identifier: LicenseRef-BandFace
// Превʼю циферблата, написаного на Lua: виконує його код і повертає список того, що намалювати (див. BandLua/preview.lua).

import Foundation
import BandLua

public enum LuaPreview {
    public enum Item {
        public struct Box { public let x, y, w, h, radius, color, opa, border, borderColor, borderOpa: Int }
        public struct Image { public let x, y, opa, angle, zoom, pivotX, pivotY, tint, tintOpa: Int; public let path: String }
        /// x, y — точка привʼязки; alignX, alignY: 0 — початок, 1 — середина, 2 — кінець
        public struct Label { public let x, y, w, size: Int; public let weight: String; public let color, opa, alignX, alignY: Int; public let text: String }
        case box(Box)
        case image(Image)
        case label(Label)
        /// Далі до `end` — лише всередині рамки
        case clip(x: Int, y: Int, w: Int, h: Int, radius: Int)
        case end
    }

    /// nil — код не вдалося виконати або в ньому є те, чого превʼю не вміє; порожньо — на екрані нічого немає.
    /// `color` — номер вибраного кольору; `language` — мова, яку «має» браслет; `value` — пробне значення джерела. `key` — той самий список одним рядком (для кешу).
    public static func run(_ main: String, files: [String: Data], width: Int, height: Int, color: Int, language: String, value: (String) -> Int) -> (items: [Item], key: String)? {
        var input: [(String, Data)] = [("main", Data(main.utf8)), ("w", Data("\(width)".utf8)), ("h", Data("\(height)".utf8)), ("index", Data("\(color)".utf8)), ("lang", Data(language.utf8))]
        // від картинок потрібен лише розмір
        for (path, d) in files { input.append(("f:" + path, path.hasSuffix(".png") ? Data(d.prefix(24)) : d)) }
        // код сам каже, яких значень йому бракує
        for _ in 0..<4 {
            guard let out = call(input) else { return nil }
            if out == "EMPTY" { return ([], out) }
            guard out.hasPrefix("NEED ") else { return parse(out).map { ($0, out) } }
            for n in out.split(separator: " ").dropFirst() { input.append(("v:" + n, Data("\(value(String(n)))".utf8))) }
        }
        return nil
    }

    private static func call(_ input: [(String, Data)]) -> String? {
        let keys = input.map { strdup($0.0) }
        let values = input.map { e -> UnsafeMutablePointer<CChar>? in
            let p = UnsafeMutablePointer<CChar>.allocate(capacity: max(1, e.1.count))
            e.1.withUnsafeBytes { b in if let a = b.baseAddress { memcpy(p, a, e.1.count) } }
            return p
        }
        defer { keys.forEach { free($0) }; values.forEach { $0?.deallocate() } }
        let k = keys.map { $0.map { UnsafePointer($0) } }, v = values.map { $0.map { UnsafePointer($0) } }, n = input.map(\.1.count)
        var out: UnsafeMutablePointer<CChar>?
        var len = 0
        let rc = bandlua_preview(k, v, n, Int32(input.count), &out, &len)
        guard let out else { return nil }
        defer { bandlua_free(out) }
        return rc == 0 ? String(decoding: UnsafeRawBufferPointer(start: out, count: len), as: UTF8.self) : nil
    }

    private static func parse(_ s: String) -> [Item]? {
        var r: [Item] = []
        for line in s.split(separator: "\n") {
            let t = line.split(separator: " ", omittingEmptySubsequences: false)
            func i(_ n: Int) -> Int { Int(t[n]) ?? 0 }
            switch t[0] {
            case "B" where t.count == 11:
                r.append(.box(.init(x: i(1), y: i(2), w: i(3), h: i(4), radius: i(5), color: i(6), opa: i(7), border: i(8), borderColor: i(9), borderOpa: i(10))))
            case "I" where t.count >= 11:
                r.append(.image(.init(x: i(1), y: i(2), opa: i(3), angle: i(4), zoom: i(5), pivotX: i(6), pivotY: i(7), tint: i(8), tintOpa: i(9),
                                      path: t[10...].joined(separator: " "))))
            case "T" where t.count == 11:
                r.append(.label(.init(x: i(1), y: i(2), w: i(3), size: i(4), weight: String(t[5]), color: i(6), opa: i(7), alignX: i(8), alignY: i(9),
                                      text: String(t[10]).removingPercentEncoding ?? "")))
            case "C" where t.count == 6: r.append(.clip(x: i(1), y: i(2), w: i(3), h: i(4), radius: i(5)))
            case "E": r.append(.end)
            default: return nil
            }
        }
        return r
    }
}
