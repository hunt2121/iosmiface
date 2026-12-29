// SPDX-License-Identifier: LicenseRef-BandFace
// «Схід і захід» у «Змінюється сам» (BETA): у проєкті це один елемент із двома варіантами («Удень: захід», «Вночі: схід»),
// а під час збирання він розгортається в кілька слотів-умов один поверх одного (SunLayers).
// Окремий файл: видалення функції = видалити файл і гілки .sunEvent.

import UIKit
import FaceCompiler

/// Одна умова з точністю до хвилини задовга для браслета (понад ~30 гілок ненадійно), тому вона розрізана на короткі частини,
/// які малюються одна поверх одної (перевірено на Band 11, тест 14). Нижній шар показує захід; кожна частина,
/// коли її умова вірна, малює поверх свій блок. Те саме, що FaceKit/SunLayers.cs у Windows.
enum SunLayers {
    static let maxBranches = 30
    typealias Leaf = (source: String, op: String, value: Int)
    struct Layer { let rise: Bool; let branches: [[Leaf]] }

    static func build() -> [Layer] {
        let h = "timeHour", m = "timeMinute"
        let rh = "weatherCurrentSunRiseHour", rm = "weatherCurrentSunRiseMinute"
        let sh = "weatherCurrentSunSetHour", sm = "weatherCurrentSunSetMinute"
        var res: [Layer] = []
        func add(_ rise: Bool, _ all: [[Leaf]]) {
            var i = 0
            while i < all.count {
                res.append(Layer(rise: rise, branches: Array(all[i..<min(i + maxBranches, all.count)])))
                i += maxBranches
            }
        }
        let morning = Array(2...11), evening = Array(13...23)
        // ранок: хвилина менша за хвилину сходу — схід; години після сходу — захід; години до сходу — схід
        add(true, (1...59).map { x in [(m, "<", x), (rm, ">=", x), (h, "<", 13)] })
        add(false, morning.map { x in [(rh, "==", x), (h, ">=", x + 1)] })
        add(true, morning.map { x in [(rh, "==", x), (h, "<", x)] })
        // вечір: хвилина не менша за хвилину заходу (від 13-ї) — схід; години до заходу — захід; після — схід
        add(true, (0...59).map { x in [(m, ">=", x), (sm, "<", x + 1), (h, ">=", 13)] })
        add(false, evening.map { x in [(sh, "==", x), (h, "<", x), (h, ">=", 13)] })
        add(true, evening.map { x in [(sh, "==", x), (h, ">=", x + 1)] })
        return res
    }
}

enum SunEvent {
    // MARK: Додавання

    /// Два варіанти «значок + година:хвилина» і слот по центру
    static func add(_ p: FaceProject, theme: Int, center: (Int, Int)) {
        let preset = ConditionPreset.sunEvent
        let day = variant(p, title: preset.yesTitle, rise: false)
        let night = variant(p, title: preset.noTitle, rise: true)
        let cond = XNode("Condition")
        cond.set("name", p.uniqueName("cond")).set("logic_op", "or").set("preset", preset.rawValue)
        let cmp = cond.add("Compare")
        cmp.set("logic_op", "and").set("type", "data")
        for lf in preset.leaves { cmp.add("Param").set("value", int: lf.value).set("source", lf.source).set("operators", lf.op) }
        p.resources.kids.append(cond)
        let cn = "@" + (cond.string("name") ?? "")
        let slot = XNode("Slot")
        slot.set("name", p.uniqueName("slot")).set("type", "condition").set("condRef", cn)
        slot.add("Item").set("ref", "@" + (day.string("name") ?? "")).set("condition", cn).set("selectMethod", "inOrder")
        slot.add("Item").set("ref", "@" + (night.string("name") ?? ""))
        p.resources.kids.append(slot)
        ElementFactory.addLayout(p, ref: slot.string("name") ?? "", theme: theme, x: center.0 - Int(day.int("w")) / 2, y: center.1 - Int(day.int("h")) / 2)
        if let layout = p.layouts(theme).last { WidgetSlots.setAutoSlot(p, WidgetSlots.widgets(p, slot), layout: layout) }
    }

    private static func variant(_ p: FaceProject, title: String, rise: Bool) -> XNode {
        let w = WidgetSlots.newWidget(p, title: title, w: 130, h: 40)
        w.set("jumpApp", "weather")
        let src = rise ? "weatherCurrentSunRise" : "weatherCurrentSunSet"
        func item(_ name: String) { w.add("Item").set("ref", "@" + name).set("x", int: 0).set("y", int: 0) }
        item(ElementFactory.addImageResource(p, icon(rise: rise), base: rise ? "sunrise" : "sunset"))
        item(number(p, source: src + "Hour"))
        item(ElementFactory.addImageResource(p, colon(), base: "colon"))
        item(number(p, source: src + "Minute"))
        WidgetSlots.fit(p, w, layout: nil, shrink: true)
        return w
    }

    private static func number(_ p: FaceProject, source: String) -> String {
        let gen = Generator(kind: .digits, color: "#FFFFFF", fontSize: 30, weight: 700, style: "rounded")
        let arr = ElementFactory.addFrames(p, AssetFactory.digitFrames(gen), base: "digits")
        let name = p.uniqueName(source)
        let e = XNode("DataItemImageNumber")
        e.set("name", name).set("source", source).set("ref", "@" + arr).set("totalDigits", int: 2).set("decimalDigits", int: 0)
            .set("align", "left").set("leadingZero", bool: true).set("trailingZero", bool: false).set("renderRule", "alwaysShow")
            .set("rotation", int: 0).set("decimalOffsetX", int: 0).set("space", int: 0)
        p.resources.kids.append(e)
        p.meta.generators[name] = gen
        return name
    }

    /// Значок: пів сонця над горизонтом і стрілка вгору (схід) чи вниз (захід)
    static func icon(rise: Bool) -> RGBAImage {
        AssetFactory.render(32, 32) { c in
            c.setFillColor(AssetFactory.color(rise ? "#FFCC00" : "#FF8C28").cgColor)
            c.move(to: CGPoint(x: 6, y: 27))
            c.addArc(center: CGPoint(x: 16, y: 27), radius: 10, startAngle: .pi, endAngle: 2 * .pi, clockwise: false)
            c.closePath()
            c.fillPath()
            c.fill(CGRect(x: 2, y: 28, width: 28, height: 2))
            c.move(to: CGPoint(x: 16, y: rise ? 1 : 14))
            c.addLine(to: CGPoint(x: rise ? 22 : 10, y: rise ? 8 : 7))
            c.addLine(to: CGPoint(x: rise ? 10 : 22, y: rise ? 8 : 7))
            c.closePath()
            c.fillPath()
            c.fill(CGRect(x: 14.5, y: rise ? 7 : 1, width: 3, height: 7))
        }
    }

    private static func colon() -> RGBAImage {
        AssetFactory.render(10, 32) { c in
            c.setFillColor(UIColor.white.cgColor)
            c.fill(CGRect(x: 3, y: 10, width: 4, height: 4))
            c.fill(CGRect(x: 3, y: 20, width: 4, height: 4))
        }
    }

    // MARK: Збирання

    /// Замінює кожен елемент «Схід і захід» у маніфесті збірки на нижній блок і частини поверх нього.
    /// Працює на копії (st); живий проєкт не змінюється.
    static func expand(_ st: MemoryStorage, _ p: FaceProject) {
        guard let xml = st.files["manifest.xml"], let root = try? XML.parse([UInt8](xml)), let res = root.first("Resources") else { return }
        let slots = res.elements.filter { ConditionalElement.isCond($0) && ConditionalElement.preset(of: p, $0) == .sunEvent }
        if slots.isEmpty { return }
        var byRef: [String: XNode] = [:]
        for s in slots { byRef["@" + (s.string("name") ?? "")] = s }
        let layers = SunLayers.build()
        var used = Set(res.elements.compactMap { $0.string("name") })
        func unique(_ base: String) -> String {
            var i = 0
            while true {
                let n = "\(base)_\(i)"
                if st.files["\(n).png"] == nil, used.insert(n).inserted { return n }
                i += 1
            }
        }
        func image(_ img: RGBAImage) -> String {
            let n = unique("sunfill")
            st.files["\(n).png"] = img.png
            let e = XNode("Image")
            e.set("name", n).set("src", "\(n).png").set("compressMethod", "RLEReversed").set("format", img.bestFormat).set("recolorEnable", bool: false)
            res.kids.append(e)
            return n
        }
        let emptyImage = image(ConditionalElement.emptyImage())
        let emptyName = unique("sunempty")
        let empty = XNode("Widget")
        empty.set("name", emptyName).set("widgetName", emptyName).set("groupType", "general").set("w", int: 2).set("h", int: 2)
        empty.add("Item").set("ref", "@" + emptyImage).set("x", int: 0).set("y", int: 0)
        res.kids.append(empty)

        for (t, theme) in root.all("Theme").enumerated() {
            for (i, layout) in theme.all("Layout").enumerated() {
                guard let slot = byRef[layout.string("ref") ?? ""] else { continue }
                let items = slot.all("Item")
                guard items.count == 2, let dayRef = items[0].string("ref"),
                      let day = p.resource(ref: dayRef), let night = p.resource(ref: items[1].string("ref")) else { continue }
                let lx = Int(layout.int("x")), ly = Int(layout.int("y"))
                let w = Int(max(day.int("w"), night.int("w"))), h = Int(max(day.int("h"), night.int("h")))
                let fill = image(background(p, theme: t, below: i, x: lx, y: ly, w: w, h: h))
                var at = theme.kids.firstIndex { $0 === layout } ?? theme.kids.count - 1
                layout.set("ref", dayRef)   // нижній шар — «Удень: захід», як є
                for layer in layers {
                    let wd = part(p, res, layer.rise ? night : day, unique: unique, fill: fill, w: w, h: h)
                    let cn = unique("suncond")
                    let cond = XNode("Condition")
                    cond.set("name", cn).set("logic_op", "or")
                    for br in layer.branches {
                        let cmp = cond.add("Compare")
                        cmp.set("logic_op", "and").set("type", "data")
                        for lf in br { cmp.add("Param").set("value", int: lf.value).set("source", lf.source).set("operators", lf.op) }
                    }
                    res.kids.append(cond)
                    let sn = unique("sunslot")
                    let sl = XNode("Slot")
                    sl.set("name", sn).set("type", "condition").set("condRef", "@" + cn)
                    sl.add("Item").set("ref", "@" + wd).set("condition", "@" + cn).set("selectMethod", "inOrder")
                    sl.add("Item").set("ref", "@" + emptyName)
                    res.kids.append(sl)
                    let l = XNode("Layout")
                    l.set("ref", "@" + sn).set("x", int: lx).set("y", int: ly)
                    at += 1
                    theme.kids.insert(l, at: at)
                }
            }
        }
        // самі слоти-заготовки й їхні умови браслету не потрібні
        for s in slots {
            if let c = s.string("condRef") { res.kids.removeAll { $0.tag == "Condition" && "@" + ($0.string("name") ?? "") == c } }
            res.kids.removeAll { $0 === s }
        }
        st.files["manifest.xml"] = Data(XML.print(root))
    }

    /// Непрозорий блок поверх нижнього: заливка, а на ній елементи варіанта на тих самих місцях.
    /// Розташування — «вільне» (x, y), щоб заливка не зсувала елементи в ряду.
    private static func part(_ p: FaceProject, _ res: XNode, _ source: XNode, unique: (String) -> String, fill: String, w: Int, h: Int) -> String {
        let offs = FaceRenderer(p).widgetOffsets(source)
        let name = unique("sunpart")
        let wd = XNode("Widget")
        wd.set("name", name).set("widgetName", name).set("groupType", "general").set("w", int: w).set("h", int: h)
        if let jump = source.string("jumpApp") { wd.set("jumpApp", jump) }
        wd.add("Item").set("ref", "@" + fill).set("x", int: 0).set("y", int: 0)
        for (j, original) in source.all("Item").enumerated() where j < offs.count {
            let item = original.copy()
            if let r = p.resource(ref: item.string("ref")), r.tag.hasPrefix("DataItem") {
                // у кожної частини свій запис числа (картинки цифр спільні)
                let copy = r.copy()
                let cn = unique("sunnum")
                copy.set("name", cn)
                res.kids.append(copy)
                item.set("ref", "@" + cn)
            }
            item.set("x", int: Int(offs[j].x.rounded())).set("y", int: Int(offs[j].y.rounded()))
            wd.kids.append(item)
        }
        res.kids.append(wd)
        return name
    }

    /// Шматок фону циферблата під блоком: колір фону й картинки, що лежать нижче
    private static func background(_ p: FaceProject, theme: Int, below index: Int, x: Int, y: Int, w: Int, h: Int) -> RGBAImage {
        let layouts = p.layouts(theme)
        let (back, _) = FaceRenderer(p).render(theme: theme, scale: 1, layers: { j in
            j < index && j < layouts.count && p.resource(ref: layouts[j].string("ref"))?.tag == "Image"
        })
        let color = p.theme(theme)?.string("bgColor") ?? "#000000"
        return AssetFactory.render(max(1, w), max(1, h)) { c in
            c.setFillColor(AssetFactory.color(color).cgColor)
            c.fill(CGRect(x: 0, y: 0, width: w, height: h))
            back.draw(at: CGPoint(x: -x, y: -y))
        }
    }
}
