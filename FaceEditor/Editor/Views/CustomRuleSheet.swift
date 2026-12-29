// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA): екран «Свої правила». Окремий файл: видалення функції = видалити файл.

import SwiftUI

struct CustomRuleForm: View {
    var onAdd: (CustomRule) -> Void
    @State private var r: CustomRule

    init(initial: CustomRule? = nil, onAdd: @escaping (CustomRule) -> Void) {
        self.onAdd = onAdd
        _r = State(initialValue: initial ?? CustomRule())
    }

    private func menuRow<T: Hashable>(_ title: String, _ items: [T], _ sel: Binding<T>, _ name: @escaping (T) -> String) -> some View {
        HStack {
            Text(verbatim: title).font(.subheadline)
            Spacer()
            Menu {
                ForEach(items, id: \.self) { it in
                    Button { sel.wrappedValue = it } label: {
                        if it == sel.wrappedValue { Label(name(it), systemImage: "checkmark") } else { Text(verbatim: name(it)) }
                    }
                }
            } label: {
                Label(name(sel.wrappedValue), systemImage: "chevron.up.chevron.down").labelStyle(.titleAndIcon)
                    .font(.subheadline.weight(.semibold))
            }
        }
        .padding(.horizontal, 14).frame(height: 44)
        .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
    }

    /// Перевірка за номерами варіанта й рядка; після видалення старий рядок нічого не змінює
    private func binding(_ group: UUID, _ check: UUID) -> Binding<RuleCheck> {
        Binding(get: { r.groups.first { $0.id == group }?.checks.first { $0.id == check } ?? RuleCheck() },
                set: { new in
                    guard let g = r.groups.firstIndex(where: { $0.id == group }),
                          let c = r.groups[g].checks.firstIndex(where: { $0.id == check }) else { return }
                    var v = new
                    v.value = min(max(v.value, v.source.range.lowerBound), v.source.range.upperBound)
                    r.groups[g].checks[c] = v
                })
    }

    @ViewBuilder private func checkRows(_ c: Binding<RuleCheck>) -> some View {
        menuRow(loc("Що перевіряти"), RuleSource.allCases, c.source) { $0.title }
        if let h = c.wrappedValue.source.hint { Text(verbatim: h).font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true) }
        Text(verbatim: loc("Умова")).font(.subheadline)
        HStack(spacing: 6) {
            ForEach(RuleOp.all, id: \.self) { op in
                let on = c.wrappedValue.op == op
                Button { c.wrappedValue.op = op } label: {
                    Text(verbatim: RuleOp.title(op)).font(.caption.weight(on ? .semibold : .medium))
                        .lineLimit(1).minimumScaleFactor(0.7)
                        .frame(maxWidth: .infinity).frame(height: 30)
                        .foregroundStyle(on ? Color.white : Color.primary)
                        .background(RoundedRectangle(cornerRadius: 9).fill(on ? Color.accentColor : Color.editorTile))
                }
                .buttonStyle(.plain)
            }
        }
        StepValueRow(title: loc("Значення"), value: c.value, range: c.wrappedValue.source.range,
                     format: { c.wrappedValue.source == .dateWeek ? WeekDays.full($0) : "\($0)" })
    }

    private func section(_ s: String) -> some View {
        Text(verbatim: s).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
    }

    private func trash(_ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: "trash").font(.system(size: 15, weight: .semibold)).foregroundStyle(.red)
                .frame(width: 36, height: 36).background(Circle().fill(Color.editorTile))
        }
        .buttonStyle(.plain)
        .accessibilityLabel(Text(loc("Видалити")))
    }

    private func pill(_ title: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(verbatim: title).font(.footnote.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
                .frame(maxWidth: .infinity).frame(height: 40)
                .background(Capsule().fill(Color.editorTile))
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder private func groupRows(_ g: RuleGroup, _ number: Int) -> some View {
        if r.groups.count > 1 {
            if number > 1 { section(loc("АБО")) }
            HStack {
                Text(verbatim: String(format: loc("Варіант %d"), number)).font(.title3.weight(.bold))
                Spacer()
                trash { r.groups.removeAll { $0.id == g.id } }
            }
        } else {
            section(loc("УМОВА"))
        }
        ForEach(g.checks) { c in
            if c.id != g.checks.first?.id {
                HStack {
                    section(loc("І"))
                    Spacer()
                    trash {
                        if let i = r.groups.firstIndex(where: { $0.id == g.id }) { r.groups[i].checks.removeAll { $0.id == c.id } }
                    }
                }
            }
            checkRows(binding(g.id, c.id))
        }
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                ForEach(Array(r.groups.enumerated()), id: \.element.id) { i, g in groupRows(g, i + 1) }
                HStack(spacing: 8) {
                    pill(loc("+ І ще перевірка")) { if let i = r.groups.indices.last { r.groups[i].checks.append(RuleCheck()) } }
                        .disabled((r.groups.last?.checks.count ?? 0) >= CustomRule.maxChecks)
                    pill(loc("+ АБО інший варіант")) { r.groups.append(RuleGroup()) }
                        .disabled(r.groups.count >= CustomRule.maxGroups)
                }
                .padding(.top, 4)
                section(loc("ПОКАЗУВАТИ, КОЛИ"))
                VStack(alignment: .leading, spacing: 4) {
                    ForEach(Array(r.groups.enumerated()), id: \.element.id) { i, g in
                        if i > 0 { Text(verbatim: loc("або")).font(.subheadline.weight(.semibold)).foregroundStyle(Color.accentColor) }
                        Text(verbatim: ConditionalElement.sentence(leaves: g.leaves)).font(.subheadline)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(14)
                .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                if !r.isPossible { Text(verbatim: loc("Так не буває: жодне значення не підходить під ці перевірки.")).font(.footnote).foregroundStyle(.orange) }
            }
            .padding(16)
        }
        .navigationTitle(loc("Свої правила"))
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { ToolbarItem(placement: .confirmationAction) { Button(loc("Додати")) { onAdd(r) }.disabled(!r.isPossible) } }
    }
}
