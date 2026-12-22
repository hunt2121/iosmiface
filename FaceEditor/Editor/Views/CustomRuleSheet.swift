// SPDX-License-Identifier: MIT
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
        .padding(.horizontal, 14).frame(height: 48)
        .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
    }

    @ViewBuilder private func check(_ op: Binding<String>, _ val: Binding<Int>) -> some View {
        menuRow(loc("Умова"), RuleOp.all, op) { RuleOp.title($0) }
        StepValueRow(title: loc("Значення"), value: val, range: r.source.range)
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                menuRow(loc("Що перевіряти"), RuleSource.allCases, $r.source) { $0.title }
                if let h = r.source.hint { Text(verbatim: h).font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true) }
                check($r.op1, $r.val1)
                Toggle(loc("І ще одна перевірка"), isOn: $r.useSecond).font(.subheadline)
                    .padding(.horizontal, 14).frame(height: 48)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                if r.useSecond { check($r.op2, $r.val2) }
                Text(verbatim: loc("Показувати, коли")).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
                Text(verbatim: r.sentence).font(.subheadline.weight(.semibold)).fixedSize(horizontal: false, vertical: true)
                if !r.isPossible { Text(verbatim: loc("Так не буває: жодне значення не підходить під ці перевірки.")).font(.footnote).foregroundStyle(.orange) }
            }
            .padding(16)
        }
        .onChange(of: r.source) { s in
            r.val1 = min(max(r.val1, s.range.lowerBound), s.range.upperBound)
            r.val2 = min(max(r.val2, s.range.lowerBound), s.range.upperBound)
        }
        .navigationTitle(loc("Свої правила"))
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { ToolbarItem(placement: .confirmationAction) { Button(loc("Додати")) { onAdd(r) }.disabled(!r.isPossible) } }
    }
}
