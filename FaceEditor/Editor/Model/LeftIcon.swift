// SPDX-License-Identifier: LicenseRef-BandFace
// Іконка ліворуч від числа (серцебиття, кроки, календар…) і знаки набору цифр зі своїх картинок.
// Іконка тримається біля цифр: для числа з різною кількістю цифр редактор готує по картинці на кожну кількість
// (так зроблено в ARCH), а браслет вибирає потрібну за значенням (DataItemImageValues, пороги 0, 10, 100…).

import Foundation
import UIKit
import FaceCompiler

enum LeftIcon {
    static func decodeImage(_ p: FaceProject, _ src: String?) -> RGBAImage? {
        guard let src, let d = p.file(src), let png = PNG.decode([UInt8](d)) else { return nil }
        return RGBAImage(w: png.w, h: png.h, px: png.rgba)
    }

    static func image(_ p: FaceProject, _ number: XNode) -> RGBAImage? {
        let n = number.string("name") ?? ""
        guard let e = p.meta.extras[n], !e.iconRes.isEmpty, let r = p.resource(named: e.iconRes) else { return nil }
        return decodeImage(p, r.string("src"))
    }

    /// Нова картинка іконки (замінює попередню) й перебудова
    static func setImage(_ p: FaceProject, _ number: XNode, _ img: RGBAImage) {
        let n = number.string("name") ?? ""
        var e = p.meta.extras[n] ?? DigitExtras()
        teardown(p, number, &e)
        if !e.iconRes.isEmpty, p.resource(named: e.iconRes) != nil { ElementFactory.collect(p, ref: "@" + e.iconRes) }
        e.iconRes = ElementFactory.addImageResource(p, img, base: n + "_lefticon")
        p.meta.extras[n] = e
        rebuild(p, number)
    }

    static func setShow(_ p: FaceProject, _ number: XNode, _ on: Bool) {
        let n = number.string("name") ?? ""
        var e = p.meta.extras[n] ?? DigitExtras()
        e.showLeft = on
        p.meta.extras[n] = e
        rebuild(p, number)
    }

    /// Прибрати саму іконку (клітинка стає порожньою)
    static func removeIcon(_ p: FaceProject, _ number: XNode) {
        let n = number.string("name") ?? ""
        var e = p.meta.extras[n] ?? DigitExtras()
        teardown(p, number, &e)
        if !e.iconRes.isEmpty, p.resource(named: e.iconRes) != nil { ElementFactory.collect(p, ref: "@" + e.iconRes) }
        e.iconRes = ""
        p.meta.extras[n] = e
    }

    /// Тимчасово прибрати іконку (перед зміною вирівнювання); refresh поверне її
    static func suspend(_ p: FaceProject, _ number: XNode) {
        let n = number.string("name") ?? ""
        guard var e = p.meta.extras[n], !e.built.isEmpty || e.shift != 0 else { return }
        teardown(p, number, &e)
        p.meta.extras[n] = e
    }

    /// Перебудова після зміни числа (розмір цифр, відступ, вирівнювання, кількість цифр)
    static func refresh(_ p: FaceProject, _ number: XNode) {
        guard let e = p.meta.extras[number.string("name") ?? ""], e.showLeft || !e.built.isEmpty else { return }
        rebuild(p, number)
    }

    /// Прибрати створені елементи й повернути x числа
    private static func teardown(_ p: FaceProject, _ number: XNode, _ e: inout DigitExtras) {
        for name in e.built {
            for t in 0..<p.themes.count {
                guard let th = p.theme(t) else { continue }
                th.kids.removeAll { $0.tag == "Layout" && $0.string("ref") == "@" + name }
            }
            ElementFactory.collect(p, ref: "@" + name)
        }
        e.built = []
        if e.shift != 0 {
            for l in ElementFactory.layouts(of: number, in: p) { l.set("x", int: Int(l.int("x")) - e.shift) }
            e.shift = 0
        }
    }

    static func rebuild(_ p: FaceProject, _ number: XNode) {
        let n = number.string("name") ?? ""
        var e = p.meta.extras[n] ?? DigitExtras()
        teardown(p, number, &e)
        defer { p.meta.extras[n] = e }
        guard e.showLeft, let icon = image(p, number),
              let arr = p.resource(ref: number.string("ref")), let digit = ElementFactory.firstOf(p, arr) else { return }
        let space = Int(number.int("space"))
        let count = max(1, Int(number.int("totalDigits")))
        let fixed = number.bool("leadingZero") && number.int("totalDigits") > 0
        let align = number.string("align") ?? "left"
        let gap = e.gap, iw = icon.w, ih = icon.h
        func width(_ k: Int) -> Int { k * digit.w + (k - 1) * space }
        let layouts = ElementFactory.layouts(of: number, in: p)
        let centerGroup = align == "center" && e.group
        let shift = centerGroup ? (iw + gap) / 2 : 0
        // Відсутні теми з числом — нічого будувати
        guard !layouts.isEmpty else { return }
        let genBase = n + "_left"
        // 1) число з фіксованою кількістю цифр або вирівняне ліворуч: іконка стоїть на одному місці
        if fixed || align == "left" {
            let name = ElementFactory.addImageResource(p, icon, base: genBase)
            e.built.append(name)
            for l in layouts {
                let x0 = Int(l.int("x")), y0 = Int(l.int("y"))
                let total = width(fixed ? count : 1)
                let leftEdge: Int
                switch align {
                case "center": leftEdge = x0 + shift - total / 2
                case "right": leftEdge = x0 - total
                default: leftEdge = x0
                }
                if let th = themeOf(p, l) { addLayout(th, name, leftEdge - gap - iw, y0 + (digit.h - ih) / 2, after: l) }
                if shift != 0 { l.set("x", int: x0 + shift) }
            }
            e.shift = shift
            return
        }
        // 2) число змінної довжини: заготовка на кожну кількість цифр, вибір за значенням
        let N = min(count, 9)
        // положення іконки відносно лівого краю заготовок: перше положення k = N (найлівіше)
        func relLeft(_ k: Int) -> Int {
            switch align {
            case "center": return (width(N) - width(k)) / 2
            default: return width(N) - width(k)   // right
            }
        }
        let tw = relLeft(1) + iw
        var hasher = Hasher(); hasher.combine(icon.px)
        let key = "\(iw)x\(ih)|\(hasher.finalize())|\(tw)|" + (1...N).map { String(relLeft($0)) }.joined(separator: ",")
        var tiles: [RGBAImage]
        if let cached = tileCache[key] { tiles = cached } else {
            tiles = []
            for k in 1...N {
                let ox = relLeft(k)
                tiles.append(AssetFactory.render(tw, ih) { _ in
                    if let cg = icon.cgImage { UIImage(cgImage: cg).draw(in: CGRect(x: ox, y: 0, width: iw, height: ih)) }
                })
            }
            if tileCache.count > 6 { tileCache.removeAll() }
            tileCache[key] = tiles
        }
        let arrName = ElementFactory.addFrames(p, tiles, base: genBase + "_tiles")
        let name = p.uniqueName(genBase)
        let v = XNode("DataItemImageValues")
        v.set("name", name).set("source", number.string("source") ?? "").set("ref", "@" + arrName).set("renderRule", "alwaysShow").set("rotation", int: 0)
        for k in 1...N { v.add("Param").set("value", int: k == 1 ? 0 : Int(pow(10.0, Double(k - 1)))) }
        p.resources.kids.append(v)
        e.built.append(name)
        for l in layouts {
            let x0 = Int(l.int("x")), y0 = Int(l.int("y"))
            // x лівого краю заготовок: де стоїть іконка при N цифрах
            let leftN: Int
            switch align {
            case "center": leftN = centerGroup ? x0 - (iw + gap + width(N)) / 2 : x0 - width(N) / 2 - gap - iw
            default: leftN = x0 - width(N) - gap - iw   // right
            }
            if let th = themeOf(p, l) { addLayout(th, name, leftN, y0 + (digit.h - ih) / 2, after: l) }
            if shift != 0 { l.set("x", int: x0 + shift) }
        }
        e.shift = shift
    }

    // MARK: Число й іконка як одне ціле

    /// Шари іконки ліворуч, що належать цьому шару числа (у тій самій темі)
    static func iconLayouts(_ p: FaceProject, _ layout: XNode) -> [XNode] {
        guard let res = p.element(of: layout), res.tag == "DataItemImageNumber",
              let e = p.meta.extras[res.string("name") ?? ""], !e.built.isEmpty, let th = themeOf(p, layout) else { return [] }
        let refs = Set(e.built.map { "@" + $0 })
        return th.kids.filter { $0.tag == "Layout" && refs.contains($0.string("ref") ?? "") }
    }

    /// Для шару іконки — шар числа, до якого вона прив'язана; для решти — nil
    static func ownerLayout(_ p: FaceProject, _ layout: XNode) -> XNode? {
        guard let ref = layout.string("ref"), ref.hasPrefix("@"), let th = themeOf(p, layout) else { return nil }
        let name = String(ref.dropFirst())
        guard let owner = p.meta.extras.first(where: { $0.value.built.contains(name) }) else { return nil }
        let num = owner.key
        return th.kids.first { $0.tag == "Layout" && p.element(of: $0)?.string("name") == num }
    }

    /// Рамка числа разом з іконкою
    static func groupRect(_ p: FaceProject, _ layout: XNode, _ boxes: [LayerBox]) -> CGRect? {
        guard var r = boxes.first(where: { $0.layout === layout })?.rect else { return nil }
        for l in iconLayouts(p, layout) { if let b = boxes.first(where: { $0.layout === l })?.rect { r = r.union(b) } }
        return r
    }

    /// Зсунути число й іконку разом
    static func move(_ p: FaceProject, _ layout: XNode, dx: Int, dy: Int) {
        guard dx != 0 || dy != 0 else { return }
        for l in [layout] + iconLayouts(p, layout) {
            l.set("x", int: Int(l.int("x")) + dx).set("y", int: Int(l.int("y")) + dy)
        }
    }

    /// Поставити число в точку, іконка їде разом
    static func move(_ p: FaceProject, _ layout: XNode, toX x: Int, toY y: Int) {
        move(p, layout, dx: x - Int(layout.int("x")), dy: y - Int(layout.int("y")))
    }

    /// Готові заготовки іконки під різну кількість цифр: повторна перебудова з тими самими даними нічого не малює
    private static var tileCache: [String: [RGBAImage]] = [:]

    private static func themeOf(_ p: FaceProject, _ layout: XNode) -> XNode? {
        p.themes.first { $0.kids.contains { $0 === layout } }
    }

    private static func addLayout(_ th: XNode, _ ref: String, _ x: Int, _ y: Int, after l: XNode) {
        let n = XNode("Layout")
        n.set("ref", "@" + ref).set("x", int: x).set("y", int: y)
        if let i = th.kids.firstIndex(where: { $0 === l }) { th.kids.insert(n, at: i + 1) } else { th.kids.append(n) }
    }
}

/// Мінус і крапка для набору цифр зі своїх картинок: кадри 10 і 11 (браслет бере їх сам)
enum DigitSigns {
    static func frames(_ p: FaceProject, _ arr: XNode) -> [RGBAImage] {
        arr.all("Image").compactMap { LeftIcon.decodeImage(p, $0.string("src")) }
    }

    /// index: 10 — мінус, 11 — крапка. Відсутній мінус перед крапкою заповнюється прозорим кадром.
    static func set(_ p: FaceProject, _ number: XNode, index: Int, image: RGBAImage) {
        guard let arr = p.resource(ref: number.string("ref")) else { return }
        var fr = frames(p, arr)
        guard let f0 = fr.first else { return }
        let blank = RGBAImage(w: f0.w, h: f0.h, px: [UInt8](repeating: 0, count: f0.w * f0.h * 4))
        while fr.count < index { fr.append(blank) }
        let fitted = ElementFactory.fit(image, w: f0.w, h: f0.h)
        if fr.count == index { fr.append(fitted) } else { fr[index] = fitted }
        ImageSets.replaceAll(p, arr, fr)
        LeftIcon.refresh(p, number)
    }

    /// Прибрати кадр: останній зникає, середній стає прозорим
    static func remove(_ p: FaceProject, _ number: XNode, index: Int) {
        guard let arr = p.resource(ref: number.string("ref")) else { return }
        var fr = frames(p, arr)
        guard fr.count > index, let f0 = fr.first else { return }
        let slots = arr.all("Image")
        if index == fr.count - 1 {
            if let s = slots[index].string("src") { p.removeFile(s) }
            arr.kids.removeAll { $0 === slots[index] }
            while arr.all("Image").count > 10, let last = arr.all("Image").last, let img = LeftIcon.decodeImage(p, last.string("src")),
                  img.px.allSatisfy({ $0 == 0 }) {
                if let s = last.string("src") { p.removeFile(s) }
                arr.kids.removeAll { $0 === last }
            }
            return
        }
        fr[index] = RGBAImage(w: f0.w, h: f0.h, px: [UInt8](repeating: 0, count: f0.w * f0.h * 4))
        ImageSets.replaceAll(p, arr, fr)
    }
}

/// Відступ одиниці виміру від цифр: браслет ставить картинку впритул до числа,
/// тож відступ — це прозора смуга ліворуч у самій картинці.
enum UnitGap {
    static func padded(_ img: RGBAImage, _ gap: Int) -> RGBAImage {
        guard gap > 0 else { return img }
        let w = img.w + gap
        var px = [UInt8](repeating: 0, count: w * img.h * 4)
        for y in 0..<img.h {
            for x in 0..<img.w * 4 { px[(y * w + gap) * 4 + x] = img.px[y * img.w * 4 + x] }
        }
        return RGBAImage(w: w, h: img.h, px: px)
    }

    private static func stripped(_ img: RGBAImage, _ pad: Int) -> RGBAImage {
        guard pad > 0, pad < img.w else { return img }
        let w = img.w - pad
        var px = [UInt8](repeating: 0, count: w * img.h * 4)
        for y in 0..<img.h {
            for x in 0..<w * 4 { px[y * w * 4 + x] = img.px[(y * img.w + pad) * 4 + x] }
        }
        return RGBAImage(w: w, h: img.h, px: px)
    }

    /// Змінити відступ: зняти стару смугу, додати нову
    static func set(_ p: FaceProject, _ number: XNode, _ gap: Int) {
        let n = number.string("name") ?? ""
        var e = p.meta.extras[n] ?? DigitExtras()
        e.unitGap = max(0, gap)
        let attached = number.string("unitIcon")
        guard let old = attached ?? (e.unitRes.isEmpty ? nil : "@" + e.unitRes),
              let r = p.resource(named: String(old.dropFirst())),
              let img = LeftIcon.decodeImage(p, r.string("src")) else {
            p.meta.extras[n] = e
            return
        }
        let base = stripped(img, e.unitPad)
        number.remove("unitIcon")
        ElementFactory.collect(p, ref: old)
        e.unitPad = e.unitGap
        let name = ElementFactory.addImageResource(p, padded(base, e.unitGap), base: n + "_unit")
        if attached != nil { number.set("unitIcon", "@" + name); e.unitRes = "" } else { e.unitRes = name }
        p.meta.extras[n] = e
    }
}
