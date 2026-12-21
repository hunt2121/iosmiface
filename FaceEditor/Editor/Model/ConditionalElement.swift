// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA, лише Band 11): слот-умова. Браслет сам показує один із двох віджетів за умовою (AM/PM, заряд…).
// У маніфесті це <Condition> (гілки АБО з листками І) і <Slot type="condition">; перший віджет — «умова вірна», другий — «інакше».
// Лише умови, перевірені на Band 11: операції ==, >=, <, <=; не більше двох листків в одній умові, джерело в умові одне;
// вкладення умов у віджети не робимо (на браслеті не показується).

import UIKit
import FaceCompiler

/// Готові приклади: що перевіряє браслет і що показуємо за замовчуванням
enum ConditionPreset: String, CaseIterable, Identifiable {
    case amPm, dayNight, workHours, lowBattery, charging, noConnection, weekday, tempUnit
    var id: String { rawValue }

    var title: String {
        switch self {
        case .amPm: return loc("Ранок і вечір")
        case .dayNight: return loc("День і ніч")
        case .workHours: return loc("Робочі години")
        case .lowBattery: return loc("Заряд низький")
        case .charging: return loc("Йде зарядка")
        case .noConnection: return loc("Немає зв'язку з телефоном")
        case .weekday: return loc("Будні й вихідні")
        case .tempUnit: return loc("Градуси: °C або °F")
        }
    }
    var caption: String {
        switch self {
        case .amPm: return loc("До і після 12:00. Лише при 12-годинному часі")
        case .dayNight: return loc("Від світанку до сутінків, і решта. Межі визначає браслет")
        case .workHours: return loc("З 9:00 до 18:00")
        case .lowBattery: return loc("Менше ніж 20%")
        case .charging: return loc("Показується, поки йде зарядка")
        case .noConnection: return loc("Показується, коли втрачено зв'язок")
        case .weekday: return loc("Пн–Пт і субота з неділею")
        case .tempUnit: return loc("Залежить від одиниці, яку вибрано на браслеті")
        }
    }
    /// Назви варіантів: «умова вірна» і «інакше»
    var yesTitle: String {
        switch self {
        case .amPm: return loc("Вранці")
        case .dayNight: return loc("Удень")
        case .workHours: return loc("У робочий час")
        case .lowBattery: return loc("Низький заряд")
        case .charging: return loc("Заряджається")
        case .noConnection: return loc("Немає зв'язку")
        case .weekday: return loc("Будній день")
        case .tempUnit: return loc("Цельсій")
        }
    }
    var noTitle: String {
        switch self {
        case .amPm: return loc("Ввечері")
        case .dayNight: return loc("Вночі")
        case .workHours: return loc("Поза роботою")
        case .lowBattery, .charging: return loc("Інакше (порожньо)")
        case .weekday: return loc("Вихідний")
        case .tempUnit: return loc("Фаренгейт")
        case .noConnection: return loc("Є зв'язок (порожньо)")
        }
    }
    /// Напис у варіанті за замовчуванням; nil — порожній варіант
    var yesText: String {
        switch self {
        case .amPm: return "AM"
        case .dayNight: return loc("ДЕНЬ")
        case .workHours: return loc("РОБОТА")
        case .lowBattery: return loc("МАЛО")
        case .charging: return loc("ЗАРЯДКА")
        case .noConnection: return loc("НЕМАЄ ЗВ'ЯЗКУ")
        case .weekday: return loc("БУДНІ")
        case .tempUnit: return "°C"
        }
    }
    var noText: String? {
        switch self {
        case .amPm: return "PM"
        case .dayNight: return loc("НІЧ")
        case .workHours: return loc("ВІЛЬНО")
        case .weekday: return loc("ВИХІДНІ")
        case .tempUnit: return "°F"
        case .lowBattery, .charging, .noConnection: return nil
        }
    }
    /// Листки умови (І): (джерело, операція, значення) — лише перевірене на Band 11
    var leaves: [(source: String, op: String, value: Int)] {
        switch self {
        case .amPm: return [("miscIsAM", "==", 1)]
        case .dayNight: return [("miscTimeSection", ">=", 1), ("miscTimeSection", "<", 7)]
        case .workHours: return [("timeHour", ">=", 9), ("timeHour", "<", 18)]
        case .lowBattery: return [("systemStatusBattery", "<", 20)]
        case .charging: return [("systemStatusCharge", "==", 1)]
        case .noConnection: return [("systemStatusBluetooth", "==", 0)]
        case .weekday: return [("dateWeek", ">=", 1), ("dateWeek", "<=", 5)]
        case .tempUnit: return [("weatherTemperatureUnit", "==", 0)]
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

    /// Напис картинкою (білий, жирний); розмір по тексту
    private static func labelImage(_ text: String) -> RGBAImage {
        let font = UIFont.systemFont(ofSize: 22, weight: .bold)
        let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: UIColor.white]
        let size = (text as NSString).size(withAttributes: attrs)
        let w = Int(ceil(size.width)) + 4, h = Int(ceil(size.height)) + 2
        return AssetFactory.render(w, h) { _ in (text as NSString).draw(at: CGPoint(x: 2, y: 1), withAttributes: attrs) }
    }

    /// Порожній варіант: прозора картинка 2×2 (віджет без елементів на браслеті не перевірявся)
    private static func emptyImage() -> RGBAImage { AssetFactory.render(2, 2) { _ in } }

    private static func variant(_ p: FaceProject, title: String, img: RGBAImage, w: Int, h: Int) -> XNode {
        let name = ElementFactory.addImageResource(p, img, base: "cond_label")
        let wd = WidgetSlots.newWidget(p, title: title, w: w, h: h)
        wd.add("Item").set("ref", "@" + name).set("x", int: 0).set("y", int: 0)
        return wd
    }

    /// Додає елемент «Змінюється сам» по центру: умова, два варіанти й слот
    static func add(_ p: FaceProject, preset: ConditionPreset, theme: Int, center: (Int, Int)) {
        let yesImg = labelImage(preset.yesText)
        let noImg = preset.noText.map { labelImage($0) } ?? emptyImage()
        let w = max(yesImg.w, noImg.w), h = max(yesImg.h, noImg.h)
        let yes = variant(p, title: preset.yesTitle, img: yesImg, w: w, h: h)
        let no = variant(p, title: preset.noTitle, img: noImg, w: w, h: h)
        let cond = XNode("Condition")
        cond.set("name", p.uniqueName("cond")).set("logic_op", "or").set("preset", preset.rawValue)
        let cmp = cond.add("Compare")
        cmp.set("logic_op", "and").set("type", "data")
        for lf in preset.leaves { cmp.add("Param").set("value", int: lf.value).set("source", lf.source).set("operators", lf.op) }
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
            guard let name = s.string("name"), let dflt = s.all("Item").last?.string("ref") else { continue }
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
