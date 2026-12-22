// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA, Band 11): вибір готового прикладу — коли показувати інше.

import SwiftUI

struct ConditionPresetSheet: View {
    var onPick: (ConditionPreset) -> Void
    var onCustom: (CustomRule) -> Void = { _ in }   // «Свої правила…» (CustomRuleSheet.swift)
    var initial: CustomRule? = nil   // «Змінити»: чинні значення для «Свої правила»
    @State private var showCustom = false
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    Text("Показує одне або інше залежно від часу, заряду чи зв'язку. Працює лише на Band 11; на Band 10 лишається другий варіант.")
                        .font(.footnote).foregroundStyle(.secondary)
                    ForEach(ConditionPreset.allCases) { pr in
                        Button { onPick(pr) } label: {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(verbatim: pr.title).font(.body.weight(.semibold))
                                Text(verbatim: pr.caption).font(.caption).foregroundStyle(.secondary)
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 14).padding(.vertical, 12)
                            .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                        }
                        .buttonStyle(.plain)
                    }
                    Button { showCustom = true } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(verbatim: loc("Свої правила…")).font(.body.weight(.semibold))
                            Text(verbatim: loc("Створіть умову самі: один параметр і до двох перевірок.")).font(.caption).foregroundStyle(.secondary)
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 14).padding(.vertical, 12)
                        .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                    }
                    .buttonStyle(.plain)
                    Text("Потім торкніться кожного варіанта на екрані елемента й змініть текст, картинку чи колір, як у звичайних елементах.")
                        .font(.footnote).foregroundStyle(.secondary)
                }
                .padding(16)
            }
            .navigationTitle("Коли показувати інше?")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Скасувати") { dismiss() } } }
        }
        .presentationDetents([.large])
        .sheet(isPresented: $showCustom) { CustomRuleSheet(initial: initial) { r in onCustom(r) } }
    }
}
