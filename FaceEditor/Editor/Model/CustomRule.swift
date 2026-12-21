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
    var yesText = loc("ТАК")
    var noText = loc("НІ")

    var leaves: [(source: String, op: String, value: Int)] {
        var l = [(source.rawValue, op1, val1)]
        if useSecond { l.append((source.rawValue, op2, val2)) }
        return l
    }
    var sentence: String { ConditionalElement.sentence(leaves: leaves) }
}

extension ConditionalElement {
    /// «Година не менше 9 і менше ніж 18»
    static func sentence(leaves: [(source: String, op: String, value: Int)]) -> String {
        guard let f = leaves.first else { return "" }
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
        let yesImg = labelImage(r.yesText), noImg = labelImage(r.noText)
        let w = max(yesImg.w, noImg.w), h = max(yesImg.h, noImg.h)
        let yes = variant(p, title: loc("Коли так"), img: yesImg, w: w, h: h)
        let no = variant(p, title: loc("Інакше"), img: noImg, w: w, h: h)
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
