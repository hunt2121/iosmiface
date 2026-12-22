// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA): екран «Свої правила». Окремий файл: видалення функції = видалити файл.

import SwiftUI

struct CustomRuleSheet: View {
    var onAdd: (CustomRule) -> Void
    @State private var r: CustomRule
    @Environment(\.dismiss) private var dismiss

    init(initial: CustomRule? = nil, onAdd: @escaping (CustomRule) -> Void) {
        self.onAdd = onAdd
        _r = State(initialValue: initial ?? CustomRule())
    }

    private func rule(_ title: String, op: Binding<String>, val: Binding<Int>) -> some View {
        Section(title) {
            Picker(loc("Умова"), selection: op) { ForEach(RuleOp.all, id: \.self) { Text(verbatim: RuleOp.title($0)).tag($0) } }
            Stepper(value: val, in: r.source.range) { Text(verbatim: loc("Значення") + ": \(val.wrappedValue)") }
        }
    }

    var body: some View {
        NavigationStack {
            Form {
                Section(loc("Що перевіряти")) {
                    Picker(loc("Параметр"), selection: $r.source) { ForEach(RuleSource.allCases) { Text(verbatim: $0.title).tag($0) } }
                    if let h = r.source.hint { Text(verbatim: h).font(.footnote).foregroundStyle(.secondary) }
                }
                rule(loc("Перша перевірка"), op: $r.op1, val: $r.val1)
                Section { Toggle(loc("І ще одна перевірка"), isOn: $r.useSecond) }
                if r.useSecond { rule(loc("Друга перевірка"), op: $r.op2, val: $r.val2) }
                Section(loc("Показувати, коли")) {
                    Text(verbatim: r.sentence).font(.body.weight(.semibold))
                    if !r.isPossible { Text(verbatim: loc("Так не буває: жодне значення не підходить під ці перевірки.")).font(.footnote).foregroundStyle(.orange) }
                }
            }
            .onChange(of: r.source) { s in
                r.val1 = min(max(r.val1, s.range.lowerBound), s.range.upperBound)
                r.val2 = min(max(r.val2, s.range.lowerBound), s.range.upperBound)
            }
            .navigationTitle(loc("Свої правила"))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button(loc("Скасувати")) { dismiss() } }
                ToolbarItem(placement: .confirmationAction) { Button(loc("Додати")) { onAdd(r) }.disabled(!r.isPossible) }
            }
        }
        .presentationDetents([.large])
    }
}
