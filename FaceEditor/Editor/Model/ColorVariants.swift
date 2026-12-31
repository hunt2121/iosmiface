// SPDX-License-Identifier: LicenseRef-BandFace
// Кольорові варіанти циферблата (як у Mi Fitness: користувач вибирає колір циферблата на браслеті).
//
// Формат маніфесту:
//  • <Watchface colorGroupTable="#C0,#C1,…"> — кольори; перший — основний вигляд;
//  • <Theme colorGroup="#C0,#C1,…"> — які з них доступні в темі (у кожного стилю свій список; основний завжди перший);
//  • картинка елемента (Image / ImageArray) без colorGroup — основний вигляд, а її варіанти — елементи з тим самим
//    іменем і colorGroup="#Ci" зі своїми файлами. Елементи без варіантів браслет показує однаково в усіх кольорах.
//
// Варіант можна зробити не для кожного елемента: цифри, дуги, лінії й стрілки, створені редактором, малюються
// заново потрібним кольором; одноколірні картинки (наприклад, білі значки) перефарбовуються; багатоколірні
// картинки й текст (його малює браслет своїм шрифтом) — ні.

import Foundation
import UIKit
import FaceCompiler

enum ColorVariants {
    /// Найбільше кольорів у стилі: основний + 9 додаткових (кольори різних стилів можуть повторюватися)
    static let maxColors = 10
    /// Найбільше різних кольорів у спільній таблиці циферблата (індекс варіанта займає 5 біт)
    static let maxTotal = 32

    enum Availability: Equatable {
        /// Малюється редактором (цифри, дуга, лінія, стрілка) — у варіанті просто інший колір
        case generator
        /// Одноколірна картинка — перефарбовується
        case tint
        /// Недоступно, з поясненням
        case unavailable(String)

        var isAvailable: Bool { if case .unavailable = self { return false }; return true }
    }

    // MARK: Кольори

    /// Кольори циферблата («#RRGGBB»); порожньо — варіантів немає
    static func colors(_ p: FaceProject) -> [String] {
        // перефарбування браслетом (recolorTable, як в офіційному Gallery) — той самий вибір кольору в превʼю
        guard let raw = p.root.string("colorGroupTable") ?? p.root.string("recolorTable") else { return [] }
        return raw.split(separator: ",").map { normalize(String($0)) }.filter { !$0.isEmpty }
    }

    static func isEnabled(_ p: FaceProject) -> Bool { colors(p).count > 1 }

    static func normalize(_ s: String) -> String {
        let t = s.trimmingCharacters(in: .whitespaces).uppercased()
        let hex = t.hasPrefix("#") ? String(t.dropFirst()) : t.hasPrefix("0X") ? String(t.dropFirst(2)) : t
        guard hex.count == 6, Int(hex, radix: 16) != nil else { return "" }
        return "#" + hex
    }

    /// Вмикає варіанти: основний колір і ще один для початку
    static func enable(_ p: FaceProject, base: String, first: String) {
        write(p, [normalize(base), normalize(first)])
    }

    /// Нові кольори: таблиці оновлюються. Чіпаємо лише те, що справді змінилося: варіанти кольорів, що лишились,
    /// не перемальовуються (готові варіанти чужих циферблатів і раніше намальовані лишаються як є);
    /// варіанти прибраних кольорів видаляються, для нових і змінених — малюються. Перший колір — основний вигляд,
    /// його зміна варіантів не зачіпає.
    static func setColors(_ p: FaceProject, _ list: [String]) {
        let old = colors(p)
        let new = Array(list.map(normalize).filter { !$0.isEmpty }.prefix(maxTotal))
        guard new != old else { return }
        // варіанти беремо до запису таблиці: «основним» ще вважається старий перший колір
        let existing = targetsWithVariants(p, colors: old).map { ($0, variants(p, of: $0)) }
        guard new.count > 1 else { write(p, new); return }
        let oldFirst = old.first
        // ресурси, що позначені як основний колір, переходять на новий основний
        if let o = old.first, let n = new.first, o != n {
            for r in p.resources.elements where (r.tag == "Image" || r.tag == "ImageArray") && normalize(r.string("colorGroup") ?? "") == o {
                r.set("colorGroup", n)
            }
        }
        write(p, new, oldFirst: oldFirst)
        let keep = Set(new.dropFirst())
        for (t, vs) in existing {
            var have = Set<String>()
            for v in vs {
                let c = normalize(v.string("colorGroup") ?? "")
                if keep.contains(c) { have.insert(c) } else { drop(p, v) }
            }
            let missing = keep.subtracting(have)
            if !missing.isEmpty, canRedraw(p, t) { rebuild(p, target: t, colorsOnly: missing) }
        }
        // елементи з галочкою, у яких варіантів ще не було (кольори щойно з'явилися)
        for n in p.meta.colorFollow {
            guard let el = p.resource(named: n), availability(p, element: el).isAvailable else { continue }
            for t in targets(p, element: el) where variants(p, of: t).isEmpty { rebuild(p, target: t, element: el) }
        }
    }

    /// Вимикає варіанти повністю: прибираються таблиці й усі картинки варіантів
    static func disable(_ p: FaceProject) {
        let cols = colors(p)
        for t in targetsWithVariants(p, colors: cols) { removeVariants(p, of: t) }
        p.root.remove("colorGroupTable")
        for th in p.themes { th.remove("colorGroup"); th.remove("colorGroupTable") }
        for r in p.resources.elements where r.tag == "Image" || r.tag == "ImageArray" { r.remove("colorGroup") }
    }

    /// Таблиці тем за поточними кольорами: тема без списку отримує всі кольори, у решти список лише звіряється з таблицею
    static func syncThemes(_ p: FaceProject) {
        // перефарбування браслетом (recolorTable) таблиці колірних груп не створює (інакше в заголовку зʼявляється зайвий colorGroupTable)
        if p.root.string("colorGroupTable") == nil, p.root.string("recolorTable") != nil { return }
        let c = colors(p)
        guard c.count > 1 else { return }
        p.root.set("colorGroupTable", c.joined(separator: ","))
        let plain = hasPlainStyle(p)
        for th in p.themes where !(plain && th.string("colorGroup") == nil) {
            let j = themeList(th, all: c, oldFirst: nil)
            if th.string("colorGroup") != j { th.set("colorGroup", j) }
        }
    }

    // MARK: Кольори стилю (у кожного стилю свій список; таблиця циферблата — їх об'єднання)

    /// Списки кольорів є не в усіх стилів: на браслеті стиль без списку кольору не вибирає
    private static func hasPlainStyle(_ p: FaceProject) -> Bool {
        let own = p.styleThemes.filter { p.theme($0)?.string("colorGroup") != nil }.count
        return own > 0 && own < p.styleThemes.count
    }

    /// Кольори стилю: основний перший, далі ті, що вибрані для цього стилю. Без списку — усі, а якщо він є в іншого стилю — лише основний
    static func colors(_ p: FaceProject, style: Int) -> [String] {
        let all = colors(p)
        guard all.count > 1, let th = p.theme(style) else { return all }
        if th.string("colorGroup") == nil, hasPlainStyle(p) { return [all[0]] }
        return themeList(th, all: all, oldFirst: nil).split(separator: ",").map(String.init)
    }

    /// Задає кольори стилю (і його «Завжди на екрані»). Нові кольори потрапляють у спільну таблицю (варіанти
    /// малюються), колір, який більше не потрібен жодному стилю, прибирається з таблиці разом з варіантами.
    static func setColors(_ p: FaceProject, style: Int, _ list: [String]) {
        let all = colors(p)
        guard all.count > 1, let main = all.first else { return }
        // у стилі — основний і до 9 додаткових; у спільній таблиці — до maxTotal різних
        let new0 = Array(unique(list.map(normalize).filter { !$0.isEmpty && $0 != main }).prefix(maxColors - 1))
        // кольори, які потрібні іншим стилям (колір, що був лише в цьому стилі й прибраний, звільняє місце в таблиці)
        let mine = [p.theme(style), p.aodTheme(forStyle: style).flatMap { p.theme($0) }].compactMap { $0 }
        var others = Set<String>()
        for th in p.themes where !mine.contains(where: { $0 === th }) {
            others.formUnion(themeList(th, all: all, oldFirst: nil).split(separator: ",").map(String.init))
        }
        var global = all.filter { $0 == main || others.contains($0) || new0.contains($0) }
        for c in new0 where !global.contains(c) && global.count < maxTotal { global.append(c) }
        let new = new0.filter { global.contains($0) }
        if global != all { setColors(p, global) }
        let value = ([main] + new).joined(separator: ",")
        p.theme(style)?.set("colorGroup", value)
        if let aod = p.aodTheme(forStyle: style) { p.theme(aod)?.set("colorGroup", value) }
    }

    /// Чи вміщується список кольорів стилю в таблицю (до maxTotal різних): новий колір при повній таблиці не приймається
    static func accepts(_ p: FaceProject, style: Int, _ list: [String]) -> Bool {
        let all = colors(p)
        guard all.count > 1, let main = all.first else { return false }
        let new0 = Array(unique(list.map(normalize).filter { !$0.isEmpty && $0 != main }).prefix(maxColors - 1))
        let mine = [p.theme(style), p.aodTheme(forStyle: style).flatMap { p.theme($0) }].compactMap { $0 }
        var others = Set<String>()
        for th in p.themes where !mine.contains(where: { $0 === th }) {
            others.formUnion(themeList(th, all: all, oldFirst: nil).split(separator: ",").map(String.init))
        }
        let kept = all.filter { $0 == main || others.contains($0) || new0.contains($0) }
        return kept.count + new0.filter { !kept.contains($0) }.count <= maxTotal
    }

    private static func unique(_ l: [String]) -> [String] {
        var seen = Set<String>()
        return l.filter { seen.insert($0).inserted }
    }

    /// Список кольорів теми: без списку — усі; решта звіряється з таблицею (основний завжди перший)
    private static func themeList(_ th: XNode, all: [String], oldFirst: String?) -> String {
        guard let raw = th.string("colorGroup") else { return all.joined(separator: ",") }
        var l = raw.split(separator: ",").map { normalize(String($0)) }.filter { !$0.isEmpty }
        if let o = oldFirst, let n = all.first, o != n { l = l.map { $0 == o ? n : $0 } }
        l = unique(l.filter { all.contains($0) })
        l = [all[0]] + l.filter { $0 != all[0] }
        return l.joined(separator: ",")
    }

    private static func write(_ p: FaceProject, _ list: [String], oldFirst: String? = nil) {
        guard list.count > 1 else { disable(p); return }
        p.root.set("colorGroupTable", list.joined(separator: ","))
        // у кожної теми свій список (підмножина таблиці); тема без списку отримує всі кольори
        let plain = hasPlainStyle(p)
        for th in p.themes where !(plain && th.string("colorGroup") == nil) { th.set("colorGroup", themeList(th, all: list, oldFirst: oldFirst)) }
    }

    // MARK: Пошук

    /// Версія картинки `base` для кольору з індексом `index` (nil — варіанта немає)
    static func variant(_ p: FaceProject, of base: XNode, index: Int) -> XNode? {
        let cols = colors(p)
        guard index > 0, index < cols.count, let name = base.string("name") else { return nil }
        let c = cols[index]
        return p.resources.elements.first {
            $0.tag == base.tag && $0.string("name") == name && normalize($0.string("colorGroup") ?? "") == c
        }
    }

    /// Усі варіанти картинки (крім основної)
    static func variants(_ p: FaceProject, of base: XNode) -> [XNode] {
        guard let name = base.string("name") else { return [] }
        let first = colors(p).first
        return p.resources.elements.filter {
            $0 !== base && $0.tag == base.tag && $0.string("name") == name
                && $0.has("colorGroup") && normalize($0.string("colorGroup") ?? "") != first
        }
    }

    private static func targetsWithVariants(_ p: FaceProject, colors: [String]) -> [XNode] {
        var seen = Set<String>()
        var out: [XNode] = []
        for r in p.resources.elements where (r.tag == "Image" || r.tag == "ImageArray") {
            guard let name = r.string("name"), !seen.contains(name) else { continue }
            seen.insert(name)
            if let base = p.resource(named: name), !variants(p, of: base).isEmpty { out.append(base) }
        }
        return out
    }

    /// Файл з перефарбуванням браслетом (recolorTable + recolorEnable, Band 11, Gallery) → наші колірні варіанти:
    /// браслет множить картинку на колір таблиці, тут те саме робиться наперед — копії на кожен колір (colorGroup).
    /// Викликати лише при відкритті чужого .bin.
    static func fromRecolor(_ p: FaceProject) {
        guard p.root.string("colorGroupTable") == nil, let raw = p.root.string("recolorTable") else { return }
        let cols = raw.split(separator: ",").map { normalize(String($0)) }
        // порожній чи повторний колір не відобразити колірними групами — файл лишається як є
        guard cols.count > 1, !cols.contains(""), Set(cols).count == cols.count else { return }
        p.root.set("colorGroupTable", cols.joined(separator: ","))
        p.root.remove("recolorTable")
        for base in p.resources.elements where (base.tag == "Image" || base.tag == "ImageArray")
            && base.string("recolorEnable") == "true" && !base.has("colorGroup") {
            let src = frames(p, base)
            guard !src.isEmpty else { continue }
            // основний вигляд — перший колір таблиці (білий множення не змінює)
            if cols[0] != "#FFFFFF" {
                let own = base.tag == "Image" ? [base] : base.all("Image")
                for (n, node) in own.enumerated() where n < src.count {
                    if let path = node.string("src") { p.setFile(path, multiplied(src[n], by: cols[0]).png) }
                }
            }
            rebuild(p, target: base, images: { frames, c in frames.map { multiplied($0, by: c) } })
            base.set("recolorEnable", bool: false)
        }
        syncThemes(p)
    }

    /// Картинка, помножена на колір (так перефарбовує браслет): біла стає кольоровою, прозорість зберігається
    private static func multiplied(_ img: RGBAImage, by hex: String) -> RGBAImage {
        let c = AssetFactory.color(hex)
        var r: CGFloat = 0, g: CGFloat = 0, b: CGFloat = 0, a: CGFloat = 0
        c.getRed(&r, green: &g, blue: &b, alpha: &a)
        var px = img.px
        var i = 0
        while i < px.count {
            px[i] = UInt8((CGFloat(px[i]) * r).rounded())
            px[i + 1] = UInt8((CGFloat(px[i + 1]) * g).rounded())
            px[i + 2] = UInt8((CGFloat(px[i + 2]) * b).rounded())
            i += 4
        }
        return RGBAImage(w: img.w, h: img.h, px: px)
    }

    // MARK: Елемент

    /// Елементи всередині віджета (і всіх його вкладених віджетів) або слота (усі його віджети); для решти — порожньо
    static func members(_ p: FaceProject, _ res: XNode, depth: Int = 0) -> [XNode] {
        guard depth < 6, res.tag == "Widget" || res.tag == "Slot" else { return [] }
        var out: [XNode] = []
        for it in res.all("Item") {
            guard let c = p.resource(ref: it.string("ref")) else { continue }
            if c.tag == "Widget" || c.tag == "Slot" { out += members(p, c, depth: depth + 1) } else { out.append(c) }
        }
        return out
    }

    /// Ресурс елемента (на який посилається шар) → картинки, що міняють колір.
    /// Для дуги й лінії — лише заповнення, фон шкали лишається.
    static func targets(_ p: FaceProject, element res: XNode) -> [XNode] {
        switch res.tag {
        case "Image", "ImageArray": return [res]
        case "DataItemImageNumber", "DataItemImageValues", "Sprite", "DataItemPointer",
             "DataItemArcProgressBar", "DataItemLineProgressBar":
            return p.resource(ref: res.string("ref")).map { [$0] } ?? []
        default: return []
        }
    }

    static func availability(_ p: FaceProject, element res: XNode) -> Availability {
        switch res.tag {
        case "DataItemText":
            return .unavailable(loc("Текст малює сам браслет своїм шрифтом — кольорових варіантів для нього немає."))
        case "Widget", "Slot":
            let ms = members(p, res)
            if ms.isEmpty { return .unavailable(loc("У віджеті немає елементів.")) }
            if let ok = ms.map({ availability(p, element: $0) }).first(where: { $0.isAvailable }) { return ok }
            return .unavailable(loc("Елементи віджета не можна перефарбувати — вони без картинок або багатоколірні."))
        default: break
        }
        let ts = targets(p, element: res)
        guard !ts.isEmpty else { return .unavailable(loc("Для цього елемента кольорових варіантів немає.")) }
        if let g = generator(p, element: res), g.kind != .image, g.kind != .frames { return .generator }
        for t in ts where !frames(p, t).allSatisfy({ tintBase($0) != nil }) {
            return .unavailable(loc("Картинка багатоколірна — перефарбувати її в інший колір не вийде."))
        }
        return .tint
    }

    /// Чи змінюється елемент разом із кольором циферблата
    static func isOn(_ p: FaceProject, element res: XNode) -> Bool {
        if res.tag == "Widget" || res.tag == "Slot" { return members(p, res).contains { isOn(p, element: $0) } }
        return targets(p, element: res).contains { !variants(p, of: $0).isEmpty }
    }

    /// Увімкнути або вимкнути варіанти для елемента
    static func set(_ p: FaceProject, element res: XNode, on: Bool) {
        if res.tag == "Widget" || res.tag == "Slot" {
            if on { p.meta.colorFollow.insert(res.string("name") ?? "") } else { p.meta.colorFollow.remove(res.string("name") ?? "") }
            for m in members(p, res) where !on || availability(p, element: m).isAvailable { set(p, element: m, on: on) }
            return
        }
        let n = res.string("name") ?? ""
        if on { p.meta.colorFollow.insert(n) } else { p.meta.colorFollow.remove(n) }
        for t in targets(p, element: res) {
            if on { rebuild(p, target: t, element: res) } else { removeVariants(p, of: t) }
        }
    }

    /// Після зміни картинок елемента (шрифт, розмір, нове фото) — варіанти малюються заново
    static func refresh(_ p: FaceProject, element res: XNode) {
        guard isEnabled(p), isOn(p, element: res) else { return }
        if availability(p, element: res).isAvailable { set(p, element: res, on: true) } else { set(p, element: res, on: false) }
    }

    // MARK: Малювання варіантів

    private static func generator(_ p: FaceProject, element res: XNode) -> Generator? {
        p.meta.generators[res.string("name") ?? ""]
    }

    /// Елемент, якому належить картинка (щоб знайти його параметри малювання)
    private static func owner(_ p: FaceProject, of target: XNode) -> XNode? {
        guard let name = target.string("name") else { return nil }
        let ref = "@" + name
        return p.resources.elements.first { $0.string("ref") == ref && p.meta.generators[$0.string("name") ?? ""] != nil }
    }

    /// Прибирає всі варіанти картинки (коли саму картинку видаляють)
    static func removeAll(_ p: FaceProject, of base: XNode) { removeVariants(p, of: base) }

    private static func removeVariants(_ p: FaceProject, of base: XNode) {
        for v in variants(p, of: base) { drop(p, v) }
    }

    private static func drop(_ p: FaceProject, _ v: XNode) {
        if let s = v.string("src") { p.removeFile(s) }
        for i in v.all("Image") { if let s = i.string("src") { p.removeFile(s) } }
        p.resources.kids.removeAll { $0 === v }
    }

    /// Чи може редактор сам намалювати варіанти картинки (параметри малювання або одноколірна)
    private static func canRedraw(_ p: FaceProject, _ base: XNode) -> Bool {
        if let el = owner(p, of: base), let g = generator(p, element: el), g.kind != .image, g.kind != .frames { return true }
        let fr = frames(p, base)
        return !fr.isEmpty && fr.allSatisfy { tintBase($0) != nil }
    }

    /// Малює варіанти картинки для всіх кольорів, крім основного (старі прибираються)
    /// `colorsOnly` — намалювати лише ці кольори, решту варіантів не чіпати
    private static func rebuild(_ p: FaceProject, target base: XNode, element: XNode? = nil, colorsOnly: Set<String>? = nil,
                                images custom: (([RGBAImage], String) -> [RGBAImage])? = nil) {
        if colorsOnly == nil { removeVariants(p, of: base) }
        let cols = colors(p)
        guard cols.count > 1, let name = base.string("name") else { return }
        let el = element ?? owner(p, of: base)
        let gen = el.flatMap { generator(p, element: $0) }
        let src = frames(p, base)
        guard !src.isEmpty else { return }
        // нові вузли — одразу після основного й попередніх варіантів
        var insertAt = (([base] + variants(p, of: base)).compactMap { n in p.resources.kids.firstIndex { $0 === n } }.max()
                        ?? p.resources.kids.count - 1) + 1
        for (i, c) in cols.enumerated() where i > 0 {
            if let only = colorsOnly, !only.contains(c) { continue }
            var images: [RGBAImage] = []
            if let custom {
                images = custom(src, c)
            } else if let gen, gen.kind != .image, gen.kind != .frames {
                var g = gen; g.color = c
                switch gen.kind {
                case .digits: images = AssetFactory.digitFrames(g)
                case .texts: images = AssetFactory.textFrames(g, g.texts)
                // дуга й лінія — тієї ж форми (кут, кінці), лише іншого кольору
                case .arc: images = [ElementFactory.arcImage(el.map { ElementFactory.synced($0, g) } ?? g, c)]
                case .line: images = [ElementFactory.lineImage(el.map { ElementFactory.synced($0, g) } ?? g, c).0]
                case .pointer: images = [AssetFactory.hand(length: g.length, width: g.width, color: c)]
                case .label: images = AssetFactory.labelImage(g).map { [$0] } ?? []
                default: images = []
                }
            } else {
                images = src.compactMap { tint($0, to: c) }
            }
            guard images.count == src.count || base.tag == "ImageArray", !images.isEmpty else { continue }
            let tag = c.dropFirst().lowercased()
            let v = XNode(base.tag)
            v.set("name", name).set("compressMethod", base.string("compressMethod") ?? "RLEReversed")
            if base.tag == "Image", let img = images.first {
                let file = "\(name)_\(tag).png"
                p.setFile(file, img.png)
                v.set("src", file).set("format", img.bestFormat)
            } else {
                v.set("format", images.contains { $0.bestFormat == "RGB565A8" } ? "RGB565A8" : "indexed8")
            }
            v.set("recolorEnable", bool: false).set("colorGroup", c)
            if base.tag == "ImageArray" {
                for (k, img) in images.enumerated() {
                    let file = "\(name)_\(tag)/\(k).png"
                    p.setFile(file, img.png)
                    v.add("Image").set("src", file)
                }
            }
            p.resources.kids.insert(v, at: min(insertAt, p.resources.kids.count))
            insertAt += 1
        }
    }

    /// Кадри картинки (Image — один)
    private static func frames(_ p: FaceProject, _ res: XNode) -> [RGBAImage] {
        let srcs = res.tag == "Image" ? [res.string("src")].compactMap { $0 } : res.all("Image").compactMap { $0.string("src") }
        return srcs.compactMap { s in
            guard let d = p.file(s), let png = PNG.decode([UInt8](d)) else { return nil }
            return RGBAImage(w: png.w, h: png.h, px: png.rgba)
        }
    }

    // MARK: Перефарбування

    /// Колір одноколірної картинки (найяскравіший піксель), якщо всі видимі пікселі — його відтінки; інакше nil
    private static func tintBase(_ img: RGBAImage) -> (Int, Int, Int)? {
        let px = img.px
        var best = (0, 0, 0), bestL = -1
        var i = 0
        while i < px.count {
            if px[i + 3] > 32 {
                let l = Int(px[i]) + Int(px[i + 1]) + Int(px[i + 2])
                if l > bestL { bestL = l; best = (Int(px[i]), Int(px[i + 1]), Int(px[i + 2])) }
            }
            i += 4
        }
        guard bestL > 30 else { return nil }   // порожня або майже чорна картинка
        i = 0
        while i < px.count {
            if px[i + 3] > 32 {
                // піксель ≈ k × базовий колір (допуск на згладжування)
                let r = Int(px[i]), g = Int(px[i + 1]), b = Int(px[i + 2])
                let k = Double(r + g + b) / Double(bestL)
                if abs(Double(best.0) * k - Double(r)) > 28 || abs(Double(best.1) * k - Double(g)) > 28
                    || abs(Double(best.2) * k - Double(b)) > 28 { return nil }
            }
            i += 4
        }
        return best
    }

    /// Перефарбовує одноколірну картинку: відтінок → новий колір тієї ж яскравості відносно базового
    static func tint(_ img: RGBAImage, to hex: String) -> RGBAImage? {
        guard let base = tintBase(img) else { return nil }
        let c = AssetFactory.color(hex)
        var r: CGFloat = 0, g: CGFloat = 0, b: CGFloat = 0, a: CGFloat = 0
        c.getRed(&r, green: &g, blue: &b, alpha: &a)
        let baseL = Double(base.0 + base.1 + base.2)
        var out = img.px
        var i = 0
        while i < out.count {
            if out[i + 3] > 0 {
                let k = min(1, Double(Int(out[i]) + Int(out[i + 1]) + Int(out[i + 2])) / baseL)
                out[i] = UInt8(min(255, (Double(r) * 255 * k).rounded()))
                out[i + 1] = UInt8(min(255, (Double(g) * 255 * k).rounded()))
                out[i + 2] = UInt8(min(255, (Double(b) * 255 * k).rounded()))
            }
            i += 4
        }
        return RGBAImage(w: img.w, h: img.h, px: out)
    }
}
