// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA): власні правила й опис умови словами. Окремий файл: видалення функції = видалити файл
// і рядок «Свої правила…» у ConditionPresetSheet.swift. Лише перевірене на Band 11: ==, >=, <, <=; одне джерело, до двох перевірок (І).

import Foundation
import FaceCompiler

/// Параметри, для яких умови перевірено на Band 11
enum RuleSource: String, CaseIterable, Identifiable {
    case timeHour, miscTimeSection, dateWeek, systemStatusBattery, healthStepProgress
    var id: String { rawValue }
    var title: String {
        switch self {
        case .timeHour: return loc("Година")
        case .miscTimeSection: return loc("Частина доби")
        case .dateWeek: return loc("День тижня")
        case .systemStatusBattery: return loc("Заряд, %")
        case .healthStepProgress: return loc("Кроки до цілі, %")
        }
    }
    var range: ClosedRange<Int> {
        switch self {
        case .timeHour: return 0...23
        case .miscTimeSection: return 0...8
        case .dateWeek: return 0...6
        case .systemStatusBattery, .healthStepProgress: return 0...100
        }
    }
    var hint: String? {
        switch self {
        case .miscTimeSection: return loc("0 глибока ніч, 1 світанок, 2 ранній ранок, 3 перша половина дня, 4 полудень, 5 по обіді, 6 вечір до заходу, 7 сутінки, 8 вечір і ніч. Точні межі визначає браслет.")
        case .dateWeek: return loc("0 неділя, 1 понеділок … 6 субота")
        default: return nil
        }
    }
    static func title(of source: String) -> String { RuleSource(rawValue: source)?.title ?? source }
}

enum RuleOp {
    static let all = ["==", ">=", "<", "<="]
    static func title(_ op: String) -> String {
        switch op {
        case "==": return loc("дорівнює")
        case ">=": return loc("не менше")
        case "<": return loc("менше ніж")
        default: return loc("не більше")
        }
    }
}

struct CustomRule {
    var source: RuleSource = .timeHour
    var op1 = ">="
    var val1 = 9
    var useSecond = false
    var op2 = "<"
    var val2 = 18

    var leaves: [(source: String, op: String, value: Int)] {
        var l = [(source.rawValue, op1, val1)]
        if useSecond { l.append((source.rawValue, op2, val2)) }
        return l
    }
    var sentence: String { ConditionalElement.sentence(leaves: leaves) }

    /// Чи є хоч одне значення, що проходить обидві перевірки
    var isPossible: Bool {
        func ok(_ v: Int, _ op: String, _ x: Int) -> Bool {
            switch op {
            case "==": return v == x
            case ">=": return v >= x
            case "<": return v < x
            default: return v <= x
            }
        }
        return source.range.contains { ok($0, op1, val1) && (!useSecond || ok($0, op2, val2)) }
    }

    init() {}

    /// Чинне правило слота, якщо його можна показати в «Свої правила»: одне джерело, одна-дві перевірки
    init?(_ p: FaceProject, _ slot: XNode) {
        guard let c = p.resource(ref: slot.string("condRef")), c.string("raw") == nil, c.all("Compare").count == 1,
              let params = c.first("Compare")?.all("Param"), (1...2).contains(params.count),
              let src = RuleSource(rawValue: params[0].string("source") ?? ""),
              params.allSatisfy({ $0.string("source") == src.rawValue }) else { return nil }
        source = src
        op1 = params[0].string("operators") ?? "=="
        val1 = Int(params[0].string("value") ?? "") ?? 0
        if params.count == 2 {
            useSecond = true
            op2 = params[1].string("operators") ?? "=="
            val2 = Int(params[1].string("value") ?? "") ?? 0
        }
    }
}

extension ConditionalElement {
    /// «Година не менше 9 і менше ніж 18»
    static func sentence(leaves: [(source: String, op: String, value: Int)]) -> String {
        guard let f = leaves.first else { return "" }
        // прапорці браслета (так/ні) — словами, без технічних назв
        if leaves.count == 1, f.op == "==" {
            switch (f.source, f.value) {
            case ("miscIsAM", 1): return loc("До полудня")
            case ("miscIsAM", 0): return loc("Після полудня")
            case ("systemStatusCharge", 1): return loc("Йде зарядка")
            case ("systemStatusCharge", 0): return loc("Не заряджається")
            case ("systemStatusBluetooth", 0): return loc("Немає зв'язку з телефоном")
            case ("systemStatusBluetooth", 1): return loc("Є зв'язок")
            case ("weatherTemperatureUnit", 0): return loc("Градуси Цельсія")
            case ("weatherTemperatureUnit", 1): return loc("Градуси Фаренгейта")
            default: break
            }
        }
        var s = RuleSource.title(of: f.source) + " " + RuleOp.title(f.op) + " \(f.value)"
        for lf in leaves.dropFirst() { s += " " + loc("і") + " " + RuleOp.title(lf.op) + " \(lf.value)" }
        return s
    }

    /// Правило слота словами; viewOnly — складне (чуже) правило, яке редактор не вміє змінювати
    static func ruleText(_ p: FaceProject, _ slot: XNode) -> (text: String, viewOnly: Bool)? {
        guard let c = p.resource(ref: slot.string("condRef")) else { return nil }
        if c.string("raw") != nil { return (loc("Складне правило, лише перегляд"), true) }
        var parts: [String] = []
        for cmp in c.all("Compare") {
            var leaves: [(source: String, op: String, value: Int)] = []
            for q in cmp.all("Param") {
                let src: String = q.string("source") ?? ""
                let op: String = q.string("operators") ?? "=="
                let v: Int = Int(q.string("value") ?? "") ?? 0
                leaves.append((source: src, op: op, value: v))
            }
            parts.append(sentence(leaves: leaves))
        }
        return (parts.joined(separator: " " + loc("або") + " "), false)
    }

    /// Додає елемент з власним правилом
    static func addCustom(_ p: FaceProject, rule r: CustomRule, theme: Int, center: (Int, Int)) {
        let (yes, no) = emptyVariants(p, yes: loc("Коли так"), no: loc("Інакше"))
        let w = 40, h = 40
        let cond = XNode("Condition")
        cond.set("name", p.uniqueName("cond")).set("logic_op", "or").set("preset", "custom")
        let cmp = cond.add("Compare")
        cmp.set("logic_op", "and").set("type", "data")
        for lf in r.leaves { cmp.add("Param").set("value", int: lf.value).set("source", lf.source).set("operators", lf.op) }
        p.resources.kids.append(cond)
        let cn = "@" + (cond.string("name") ?? "")
        let slot = XNode("Slot")
        slot.set("name", p.uniqueName("slot")).set("type", "condition").set("condRef", cn)
        slot.add("Item").set("ref", "@" + (yes.string("name") ?? "")).set("condition", cn).set("selectMethod", "inOrder")
        slot.add("Item").set("ref", "@" + (no.string("name") ?? ""))
        p.resources.kids.append(slot)
        ElementFactory.addLayout(p, ref: slot.string("name") ?? "", theme: theme, x: center.0 - w / 2, y: center.1 - h / 2)
    }
}

// MARK: Вміст варіантів: позначка, текст, заміна правила

extension ConditionalElement {
    /// Кладе картинку у варіант (заглушку прибирає) і підганяє розмір слота
    static func addMark(_ p: FaceProject, _ w: XNode, _ img: RGBAImage) {
        w.kids.removeAll { $0.tag == "Item" && isPlaceholder($0) }
        let name = ElementFactory.addImageResource(p, img, base: "mark")
        w.add("Item").set("ref", "@" + name).set("x", int: 0).set("y", int: 0)
        refit(p, w)
    }

    /// Текст, який ввів сам користувач: білий напис картинкою
    static func addText(_ p: FaceProject, _ w: XNode, _ text: String) {
        let t = text.trimmingCharacters(in: .whitespaces)
        guard !t.isEmpty else { return }
        addMark(p, w, labelImage(t))
    }

    static func removeItem(_ p: FaceProject, _ w: XNode, _ it: XNode) {
        w.kids.removeAll { $0 === it }
        if w.all("Item").isEmpty {
            let name = ElementFactory.addImageResource(p, emptyImage(), base: "cond_empty")
            w.add("Item").set("ref", "@" + name).set("x", int: 0).set("y", int: 0)
        }
        refit(p, w)
    }

    private static func refit(_ p: FaceProject, _ w: XNode) {
        WidgetSlots.fit(p, w)
        if let s = WidgetSlots.slotsOf(p, w).first,
           let l = p.themes.flatMap({ $0.all("Layout") }).first(where: { $0.string("ref") == "@" + (s.string("name") ?? "") }) {
            WidgetSlots.setAutoSlot(p, WidgetSlots.widgets(p, s), layout: l)
        }
    }

    /// Міняє правило слота на місці: варіанти лишаються
    static func replaceRule(_ p: FaceProject, _ slot: XNode, preset: ConditionPreset?, custom: CustomRule?) {
        guard let c = p.resource(ref: slot.string("condRef")) else { return }
        let leaves = preset?.leaves ?? custom?.leaves ?? []
        guard !leaves.isEmpty else { return }
        // назви варіантів ідуть за правилом; перейменовані вручну не чіпаються
        let old = ConditionPreset(rawValue: c.string("preset") ?? "")
        let was = [old?.yesTitle ?? loc("Коли так"), old?.noTitle ?? loc("Інакше")]
        let now = [preset?.yesTitle ?? loc("Коли так"), preset?.noTitle ?? loc("Інакше")]
        for (i, w) in WidgetSlots.widgets(p, slot).prefix(2).enumerated() where w.string("widgetName") == was[i] {
            w.set("widgetName", now[i])
        }
        c.kids.removeAll { $0.tag == "Compare" }
        let cmp = c.add("Compare")
        cmp.set("logic_op", "and").set("type", "data")
        for lf in leaves { cmp.add("Param").set("value", int: lf.value).set("source", lf.source).set("operators", lf.op) }
        c.set("preset", preset?.rawValue ?? "custom")
    }
}
