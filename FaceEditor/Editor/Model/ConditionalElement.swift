// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA, лише Band 11): слот-умова. Браслет сам показує один із двох віджетів за умовою (AM/PM, заряд…).
// У маніфесті це <Condition> (гілки АБО з листками І) і <Slot type="condition">; перший віджет — «умова вірна», другий — «інакше».
// Лише умови, перевірені на Band 11: операції ==, >=, <, <=; не більше двох листків в одній умові, джерело в умові одне;
// вкладення умов у віджети не робимо (на браслеті не показується).

import UIKit
import FaceCompiler

/// Значення, які можна міняти в готових прикладах
struct PresetValues: Equatable {
    var from = 9
    var to = 18
    var battery = 20
}

/// Готові приклади: що перевіряє браслет і що показуємо за замовчуванням
enum ConditionPreset: String, CaseIterable, Identifiable {
    case amPm, dayNight, sunEvent, workHours, lowBattery, charging, noConnection, weekday, tempUnit, stepGoal
    var id: String { rawValue }

    var title: String {
        switch self {
        case .amPm: return loc("Ранок і вечір")
        case .dayNight: return loc("День і ніч")
        case .sunEvent: return loc("Схід і захід")
        case .workHours: return loc("Робочі години")
        case .lowBattery: return loc("Заряд низький")
        case .charging: return loc("Йде зарядка")
        case .noConnection: return loc("Немає зв'язку з телефоном")
        case .weekday: return loc("Будні й вихідні")
        case .tempUnit: return loc("Градуси: °C або °F")
        case .stepGoal: return loc("Ціль кроків")
        }
    }
    var caption: String {
        switch self {
        case .amPm: return loc("До і після 12:00. Лише при 12-годинному часі")
        case .dayNight: return loc("Від світанку до сутінків, і решта. Межі визначає браслет")
        case .sunEvent: return loc("Від сходу до заходу — час заходу, решту доби — час сходу. Перемикається в ту саму хвилину")
        case .workHours: return loc("З 9:00 до 18:00")
        case .lowBattery: return loc("Менше ніж 20%")
        case .charging: return loc("Показується, поки йде зарядка")
        case .noConnection: return loc("Показується, коли втрачено зв'язок")
        case .weekday: return loc("Пн–Пт і субота з неділею")
        case .tempUnit: return loc("Залежить від одиниці, яку вибрано на браслеті")
        case .stepGoal: return loc("Показується, коли ціль кроків досягнута")
        }
    }
    /// Назви варіантів: «умова вірна» і «інакше»
    var yesTitle: String {
        switch self {
        case .amPm: return loc("Вранці")
        case .dayNight: return loc("Удень")
        case .sunEvent: return loc("Удень: захід")
        case .workHours: return loc("У робочий час")
        case .lowBattery: return loc("Низький заряд")
        case .charging: return loc("Заряджається")
        case .noConnection: return loc("Немає зв'язку")
        case .weekday: return loc("Будній день")
        case .tempUnit: return loc("Цельсій")
        case .stepGoal: return loc("Ціль досягнута")
        }
    }
    var noTitle: String {
        switch self {
        case .amPm: return loc("Ввечері")
        case .dayNight: return loc("Вночі")
        case .sunEvent: return loc("Вночі: схід")
        case .workHours: return loc("Поза роботою")
        case .lowBattery, .charging, .stepGoal: return loc("Інакше")
        case .weekday: return loc("Вихідний")
        case .tempUnit: return loc("Фаренгейт")
        case .noConnection: return loc("Є зв'язок")
        }
    }
    var symbol: String {
        switch self {
        case .amPm: return "circle.lefthalf.filled"
        case .dayNight: return "sun.max"
        case .sunEvent: return "sunrise"
        case .workHours: return "briefcase"
        case .lowBattery: return "battery.25"
        case .charging: return "bolt"
        case .noConnection: return "link"
        case .weekday: return "calendar"
        case .tempUnit: return "thermometer"
        case .stepGoal: return "flag"
        }
    }
    /// Короткий підпис на плитці
    var short: String {
        switch self {
        case .amPm: return loc("до і після 12:00")
        case .dayNight: return loc("світанок — сутінки")
        case .sunEvent: return loc("наступна подія")
        case .workHours: return loc("з 9 до 18")
        case .lowBattery: return loc("менше 20 %")
        case .charging: return loc("поки заряджається")
        case .noConnection: return loc("з телефоном")
        case .weekday: return loc("будні й вихідні")
        case .tempUnit: return loc("одиниця")
        case .stepGoal: return loc("досягнуто")
        }
    }
    var hasValues: Bool { self == .workHours || self == .lowBattery }
    /// Перед додаванням відкривається окремий екран (значення або пояснення)
    var hasScreen: Bool { hasValues || self == .sunEvent }
    func rules(_ v: PresetValues) -> [(source: String, op: String, value: Int)] {
        switch self {
        case .workHours: return [("timeHour", ">=", v.from), ("timeHour", "<", v.to)]
        case .lowBattery: return [("systemStatusBattery", "<", v.battery)]
        default: return leaves
        }
    }
    /// Умова словами з вибраними значеннями
    func describe(_ v: PresetValues) -> String {
        switch self {
        case .workHours: return String(format: loc("З %d:00 до %d:00"), v.from, v.to)
        case .lowBattery: return String(format: loc("Менше ніж %d %%"), v.battery)
        default: return caption
        }
    }
    /// Листки умови (І): (джерело, операція, значення) — лише перевірене на Band 11
    var leaves: [(source: String, op: String, value: Int)] {
        switch self {
        case .amPm: return [("miscIsAM", "==", 1)]
        case .sunEvent: return [("weatherCurrentSunSetHour", ">=", 0)]   // позначка; справжні умови пише SunEvent.expand
        case .dayNight: return [("miscTimeSection", ">=", 1), ("miscTimeSection", "<", 7)]
        case .workHours: return [("timeHour", ">=", 9), ("timeHour", "<", 18)]
        case .lowBattery: return [("systemStatusBattery", "<", 20)]
        case .charging: return [("systemStatusCharge", "==", 1)]
        case .noConnection: return [("systemStatusBluetooth", "==", 0)]
        case .weekday: return [("dateWeek", ">=", 1), ("dateWeek", "<=", 5)]
        case .tempUnit: return [("weatherTemperatureUnit", "==", 0)]
        case .stepGoal: return [("healthStepProgress", ">=", 100)]
        }
    }
}

enum ConditionalElement {
    static func isCond(_ n: XNode?) -> Bool { n?.tag == "Slot" && n?.string("type") == "condition" }

    /// Який готовий приклад задає умову слота
    static func preset(of p: FaceProject, _ slot: XNode) -> ConditionPreset? {
        guard let c = p.resource(ref: slot.string("condRef")), let id = c.string("preset") else { return nil }
        return ConditionPreset(rawValue: id)
    }

    /// Чинні значення умови слота (для «Змінити»)
    static func values(_ p: FaceProject, _ slot: XNode) -> PresetValues {
        var v = PresetValues()
        guard let c = p.resource(ref: slot.string("condRef")), let params = c.first("Compare")?.all("Param") else { return v }
        for q in params {
            let x = Int(q.string("value") ?? "") ?? 0
            switch (q.string("source") ?? "", q.string("operators") ?? "") {
            case ("timeHour", ">="): v.from = x
            case ("timeHour", "<"): v.to = x
            case ("systemStatusBattery", "<"): v.battery = x
            default: break
            }
        }
        return v
    }

    /// Варіанти міняються місцями: той, що був «інакше», стає «умова вірна»
    static func swapVariants(_ p: FaceProject, _ slot: XNode) {
        let items = slot.all("Item")
        guard items.count == 2, let a = items[0].string("ref"), let b = items[1].string("ref") else { return }
        items[0].set("ref", b)
        items[1].set("ref", a)
    }

    /// Прибирає з варіанта все (лишається прозора заглушка)
    static func clearVariant(_ p: FaceProject, _ w: XNode) {
        for i in w.all("Item").indices.reversed() where !isPlaceholder(w.all("Item")[i]) { WidgetSlots.deleteItem(p, w, i) }
        WidgetSlots.refit(p, w)
    }

    /// Вміст одного варіанта копіюється в інший (замість того, що там було)
    static func copyVariant(_ p: FaceProject, _ slot: XNode, from i: Int) {
        let ws = WidgetSlots.widgets(p, slot)
        guard ws.count == 2, i >= 0, i < 2 else { return }
        let src = ws[i], dst = ws[1 - i]
        let old = dst.all("Item").compactMap { $0.string("ref") }
        dst.kids.removeAll { $0.tag == "Item" }
        for r in old { ElementFactory.collect(p, ref: r) }
        for k in ["flex_direction", "justify_content", "align_content", "align_items", "gap"] {
            if let v = src.string(k) { dst.set(k, v) } else { dst.remove(k) }
        }
        for it in src.all("Item") {
            let c = it.copy()
            if let res = p.resource(ref: it.string("ref")) { c.set("ref", "@" + ElementFactory.clone(p, res)) }
            dst.kids.append(c)
        }
        WidgetSlots.refit(p, dst)
    }

    /// Напис картинкою (білий, жирний); розмір по тексту
    static func labelImage(_ text: String) -> RGBAImage {
        let font = UIFont.systemFont(ofSize: 22, weight: .bold)
        let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: UIColor.white]
        let size = (text as NSString).size(withAttributes: attrs)
        let w = Int(ceil(size.width)) + 4, h = Int(ceil(size.height)) + 2
        return AssetFactory.render(w, h) { _ in (text as NSString).draw(at: CGPoint(x: 2, y: 1), withAttributes: attrs) }
    }

    /// Порожній варіант: прозора картинка 2×2 (віджет без елементів на браслеті не перевірявся). Ім'я починається з cond_empty
    static func emptyImage() -> RGBAImage { AssetFactory.render(2, 2) { _ in } }

    static func isPlaceholder(_ it: XNode) -> Bool { (it.string("ref") ?? "").hasPrefix("@cond_empty") }
    /// У варіанті немає нічого, крім прихованої прозорої заглушки
    static func isEmptyVariant(_ w: XNode) -> Bool { w.all("Item").allSatisfy { isPlaceholder($0) } }

    static func emptyVariants(_ p: FaceProject, yes: String, no: String) -> (XNode, XNode) {
        (variant(p, title: yes, img: emptyImage(), w: 2, h: 2, base: "cond_empty"), variant(p, title: no, img: emptyImage(), w: 2, h: 2, base: "cond_empty"))
    }

    static func variant(_ p: FaceProject, title: String, img: RGBAImage, w: Int, h: Int, base: String = "cond_label") -> XNode {
        let name = ElementFactory.addImageResource(p, img, base: base)
        let wd = WidgetSlots.newWidget(p, title: title, w: w, h: h)
        wd.add("Item").set("ref", "@" + name).set("x", int: 0).set("y", int: 0)
        return wd
    }

    /// Додає елемент «Змінюється сам» по центру: умова, два варіанти й слот
    static func add(_ p: FaceProject, preset: ConditionPreset, leaves: [(source: String, op: String, value: Int)]? = nil, theme: Int, center: (Int, Int)) {
        if preset == .sunEvent { SunEvent.add(p, theme: theme, center: center); return }
        let (yes, no) = emptyVariants(p, yes: preset.yesTitle, no: preset.noTitle)
        let w = 40, h = 40
        let cond = XNode("Condition")
        cond.set("name", p.uniqueName("cond")).set("logic_op", "or").set("preset", preset.rawValue)
        let cmp = cond.add("Compare")
        cmp.set("logic_op", "and").set("type", "data")
        for lf in leaves ?? preset.leaves { cmp.add("Param").set("value", int: lf.value).set("source", lf.source).set("operators", lf.op) }
        p.resources.kids.append(cond)
        let cn = "@" + (cond.string("name") ?? "")
        let slot = XNode("Slot")
        slot.set("name", p.uniqueName("slot")).set("type", "condition").set("condRef", cn)
        slot.add("Item").set("ref", "@" + (yes.string("name") ?? "")).set("condition", cn).set("selectMethod", "inOrder")
        slot.add("Item").set("ref", "@" + (no.string("name") ?? ""))
        p.resources.kids.append(slot)
        ElementFactory.addLayout(p, ref: slot.string("name") ?? "", theme: theme, x: center.0 - w / 2, y: center.1 - h / 2)
    }

    /// Для Band 10 (умов там немає): слот-умова замінюється на свій другий («інакше») віджет, умова зникає.
    /// Працює на маніфесті збірки, живий проєкт не змінюється.
    static func flattenForBand10(_ st: MemoryStorage) {
        guard let xml = st.files["manifest.xml"], let root = try? XML.parse([UInt8](xml)), let res = root.first("Resources") else { return }
        let slots = res.elements.filter { isCond($0) }
        guard !slots.isEmpty else { return }
        for s in slots {
            // «Схід і захід» на Band 10 показує захід (перший варіант), решта умов — «інакше»
            let cond = res.elements.first { $0.tag == "Condition" && "@" + ($0.string("name") ?? "") == s.string("condRef") }
            let items = s.all("Item")
            let item = cond?.string("preset") == ConditionPreset.sunEvent.rawValue ? items.first : items.last
            guard let name = s.string("name"), let dflt = item?.string("ref") else { continue }
            for th in root.all("Theme") {
                for l in th.all("Layout") where l.string("ref") == "@" + name { l.set("ref", dflt) }
            }
            if let c = s.string("condRef") {
                res.kids.removeAll { $0.tag == "Condition" && "@" + ($0.string("name") ?? "") == c }
            }
            res.kids.removeAll { $0 === s }
        }
        st.files["manifest.xml"] = Data(XML.print(root))
    }
}
