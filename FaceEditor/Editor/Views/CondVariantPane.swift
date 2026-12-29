// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA): панель готового елемента й відкритий варіант (такий самий віджет).
// Окремий файл: видалення функції = видалити файл і гілки condVariant / isCond у WidgetPane.swift.

import SwiftUI
import FaceCompiler

/// Готовий елемент: правило, два варіанти, дії
struct CondSlotPane: View {
    @ObservedObject var project: FaceProject
    let slot: XNode
    let layout: XNode
    @State private var showRule = false

    var body: some View {
        let ws = WidgetSlots.widgets(project, slot)
        let shown = min(WidgetSlots.shown(project, slot), max(0, ws.count - 1))
        let preset = ConditionalElement.preset(of: project, slot)
        VStack(alignment: .leading, spacing: 10) {
            if let rt = preset == .sunEvent ? (text: loc("показує наступну подію"), viewOnly: false) : ConditionalElement.ruleText(project, slot) {
                HStack(alignment: .center) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(verbatim: preset?.title ?? loc("Свої правила")).font(.body.weight(.semibold))
                        Text(verbatim: preset.map { $0.hasValues ? $0.describe(ConditionalElement.values(project, slot)) : rt.text } ?? rt.text)
                            .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer(minLength: 8)
                    if !rt.viewOnly { Button(loc("Змінити")) { showRule = true }.font(.subheadline.weight(.semibold)) }
                }
                .padding(.horizontal, 14).padding(.vertical, 10)
                .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
            }
            Text(verbatim: loc("ЩО ПОКАЗУВАТИ")).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
            ForEach(Array(ws.enumerated()), id: \.offset) { i, w in
                let n = w.all("Item").filter { !ConditionalElement.isPlaceholder($0) }.count
                let count = n == 0 ? loc("нічого не додано") : String(format: loc("елементів: %d"), n)
                CardRow(project: project, res: w, title: w.string("widgetName") ?? loc("Віджет"),
                        sub: i == shown ? loc("на полотні") + " · " + count : count, selected: i == shown, showMenu: false, chevron: true) { EmptyView() }
                    .onTapGesture {
                        WidgetSlots.show(project, slot, i)
                        project.innerItem = InnerItem(widget: w.string("name") ?? "", index: nil)
                    }
            }
            HStack(spacing: 8) {
                pill("Поміняти місцями") { project.edit { ConditionalElement.swapVariants($0, slot) } }
                pill("Скопіювати в інший") { let s = shown; project.edit { ConditionalElement.copyVariant($0, slot, from: s) } }
                    .disabled(ws.count < 2 || ConditionalElement.isEmptyVariant(ws[shown]))
            }
            tapRow(ws)
            Text("Торкніться варіанта: він з'явиться на полотні, і його можна змінити. На браслеті варіант обирається сам. У превʼю завжди видно перший варіант: умови там не рахуються.")
                .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            SizeRow(project: project, widgets: ws, layout: layout, isSlot: true)
        }
        .sheet(isPresented: $showRule) {
            ConditionPresetSheet(current: preset, values: ConditionalElement.values(project, slot),
                                 rule: preset == nil ? CustomRule(project, slot) : nil,
                                 onPick: { pr, rules in
                                     project.edit { ConditionalElement.replaceRule($0, slot, preset: pr, rules: rules) }
                                     showRule = false
                                 }, onCustom: { r in
                                     project.edit { ConditionalElement.replaceRule($0, slot, preset: nil, rules: r.rules) }
                                     showRule = false
                                 })
        }
    }

    private func pill(_ title: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(verbatim: loc(title)).font(.subheadline.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
                .frame(maxWidth: .infinity).frame(height: 40)
                .background(Capsule().fill(Color.editorTile))
        }
        .buttonStyle(.plain)
    }

    private func tapRow(_ ws: [XNode]) -> some View {
        let current = ws.first?.string("jumpApp")
        let apps = FaceCatalog.jumpApps.filter { ElementFactory.appTitles[$0] != nil }
        func title(_ a: String?) -> String { a.map { loc(ElementFactory.appTitles[$0] ?? $0) } ?? loc("Нічого") }
        func set(_ a: String) { project.edit { _ in for w in ws { WidgetSlots.setTap(w, a) } } }
        return HStack {
            Text("Натискання відкриває").font(.subheadline)
            Spacer()
            Menu {
                Button { set("") } label: { if current == nil { Label(title(nil), systemImage: "checkmark") } else { Text(verbatim: title(nil)) } }
                ForEach(apps.sorted { title($0) < title($1) }, id: \.self) { a in
                    Button { set(a) } label: { if a == current { Label(title(a), systemImage: "checkmark") } else { Text(verbatim: title(a)) } }
                }
            } label: {
                Text(verbatim: title(current)).font(.subheadline.weight(.semibold))
            }
        }
        .padding(.horizontal, 14).frame(height: 44)
        .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
    }
}

/// Відкритий варіант: такий самий віджет — додавати й редагувати можна будь-який елемент
struct CondVariantPane: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    let widget: XNode
    let origin: CGPoint
    let slotLayout: XNode?
    @State private var showMark = false
    @State private var showAdd = false
    @Environment(\.inputBar) private var bar

    var body: some View {
        let w = widget
        let name = w.string("name") ?? ""
        let items = Array(w.all("Item").enumerated()).filter { !ConditionalElement.isPlaceholder($0.element) }
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("Назва").font(.subheadline)
                Spacer()
                Button {
                    bar?.begin(loc("Назва"), w.string("widgetName") ?? "") { t in
                        let v = t.trimmingCharacters(in: .whitespaces)
                        if !v.isEmpty { project.edit { _ in w.set("widgetName", v) } }
                    }
                } label: {
                    Text(verbatim: w.string("widgetName") ?? loc("Віджет")).font(.subheadline).foregroundStyle(.primary).lineLimit(1)
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 14).frame(height: 44)
            .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
            arrangement
            Text(verbatim: loc("СКЛАД ВАРІАНТА") + " · \(items.count)").font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
            if items.isEmpty {
                Text(verbatim: loc("Порожньо. Додайте позначку, текст чи будь-який елемент.")).font(.footnote).foregroundStyle(.secondary)
            }
            ForEach(items, id: \.offset) { i, it in
                let child = project.resource(ref: it.string("ref"))
                CardRow(project: project, res: child, title: itemTitle(project, child), sub: itemSub(project, child), chevron: true) {
                    Button(role: .destructive) { project.edit { WidgetSlots.deleteItem($0, w, i); WidgetSlots.refit($0, w) } } label: {
                        Label(loc("Видалити"), systemImage: "trash")
                    }
                }
                .onTapGesture { project.innerItem = InnerItem(widget: name, index: i) }
            }
            HStack(spacing: 8) {
                Menu {
                    Button { showAdd = true } label: { Label(loc("Новий елемент…"), systemImage: "plus.square") }
                    Button { showMark = true } label: { Label(loc("Картинка-позначка"), systemImage: "photo") }
                    Button {
                        bar?.begin(loc("Текст"), "") { t in project.edit { ConditionalElement.addText($0, w, t) } }
                    } label: { Label(loc("Текст"), systemImage: "textformat") }
                } label: { pill(loc("+ Додати елемент")) }
                Menu {
                    let cands = project.layouts(theme).filter { l in
                        l !== slotLayout && !AodDim.isDim(project, l, theme: theme)
                            && ![ElementKind.slot, .widget].contains(ElementKind.of(project.element(of: l), in: project))
                    }.reversed()
                    if cands.isEmpty { Text("На цьому екрані немає інших шарів") }
                    ForEach(Array(cands.enumerated()), id: \.offset) { _, l in
                        let r = project.element(of: l)
                        Button(itemTitle(project, r) + " — " + itemSub(project, r)) { move(l) }
                    }
                } label: { pill(loc("+ З циферблата")) }
            }
        }
        .imageSource(isPresented: $showMark, maxCount: 1, current: project) { imgs in
            guard let u = imgs.first else { return }
            let img = AssetFactory.fromUIImage(u, maxSide: 120)
            project.edit { ConditionalElement.addMark($0, w, img) }
        }
        .sheet(isPresented: $showAdd) {
            AddElementSheet(project: project, theme: theme, onAdded: { l in if let l { move(l) } }, plainOnly: true)
        }
    }

    /// Як стоять елементи варіанта — ті самі налаштування, що й у віджета
    @ViewBuilder private var arrangement: some View {
        let w = widget
        let arr = WidgetSlots.arrange(w)
        Text("Розташування").font(.subheadline)
        Picker("", selection: Binding(get: { arr }, set: { v in setLayout(v, WidgetSlots.align(w), v == "free" ? 0 : max(WidgetSlots.gap(w), 4)) })) {
            Text("В ряд").tag("row"); Text("Стовпчиком").tag("column"); Text("Вільно").tag("free")
        }
        .pickerStyle(.segmented)
        if arr != "free" {
            Text("Вирівнювання").font(.subheadline)
            Picker("", selection: Binding(get: { WidgetSlots.align(w) }, set: { v in setLayout(arr, v, WidgetSlots.gap(w)) })) {
                Text("Ліворуч").tag("start"); Text("По центру").tag("center"); Text("Праворуч").tag("end")
            }
            .pickerStyle(.segmented)
            .neverMirrored()
            CommitSlider(title: "Проміжок, px", value: Double(WidgetSlots.gap(w)), range: 0...40, step: 1) { v in
                let g = Int(v.rounded())
                if g != WidgetSlots.gap(w) { setLayout(arr, WidgetSlots.align(w), g) }
            }
        }
    }

    private func setLayout(_ arrange: String, _ align: String, _ gap: Int) {
        let w = widget
        project.edit { p in
            WidgetSlots.setLayout(p, w, arrange: arrange, align: align, gap: gap, layout: nil)
            WidgetSlots.refit(p, w)
        }
    }

    /// Шар циферблата переходить у варіант
    private func move(_ l: XNode) {
        let w = widget, o = origin, t = theme, s = slotLayout
        project.edit { p in
            WidgetSlots.addToWidget(p, w, origin: o, layout: l, theme: t, slotLayout: s)
            w.kids.removeAll { $0.tag == "Item" && ConditionalElement.isPlaceholder($0) }
            WidgetSlots.refit(p, w)
        }
    }

    private func pill(_ title: String) -> some View {
        Text(verbatim: title).font(.subheadline.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
            .frame(maxWidth: .infinity).frame(height: 40)
            .background(Capsule().fill(Color.editorTile))
    }
}
