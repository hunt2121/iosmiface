// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA, Band 11): коли показувати інше — плитками, як «Додати елемент»; далі значення.

import SwiftUI

struct ConditionPresetSheet: View {
    var onPick: (ConditionPreset, CondRule) -> Void
    var onCustom: (CustomRule) -> Void = { _ in }   // «Свої правила» (CustomRuleSheet.swift)
    @State private var path: [Step]
    @State private var values: PresetValues
    @State private var filter = 0
    private let initialRule: CustomRule?
    @Environment(\.dismiss) private var dismiss

    enum Step: Hashable { case values(ConditionPreset), custom }

    /// «Змінити»: current — чинний приклад (nil — свої правила або нова умова), одразу відкривається його екран
    init(current: ConditionPreset? = nil, values: PresetValues = PresetValues(), rule: CustomRule? = nil,
         onPick: @escaping (ConditionPreset, CondRule) -> Void,
         onCustom: @escaping (CustomRule) -> Void = { _ in }) {
        self.onPick = onPick
        self.onCustom = onCustom
        self.initialRule = rule
        _values = State(initialValue: values)
        let start: [Step] = current.map { $0.hasScreen ? [.values($0)] : [] } ?? (rule != nil ? [.custom] : [])
        _path = State(initialValue: start)
    }

    private static let filters: [(String, [ConditionPreset])] = [
        ("Усі", ConditionPreset.allCases),
        ("Час", [.amPm, .dayNight, .sunEvent, .night, .workHours, .weekday]),
        ("Браслет", [.lowBattery, .charging, .noConnection, .stepGoal]),
        ("Погода", [.tempUnit, .sunEvent]),
    ]

    var body: some View {
        NavigationStack(path: $path) {
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    Text("Показує одне або інше залежно від часу, заряду чи зв'язку. Працює лише на Band 11; на Band 10 лишається другий варіант.")
                        .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                    HStack(spacing: 8) {
                        ForEach(Array(Self.filters.enumerated()), id: \.offset) { i, f in
                            Button { filter = i } label: {
                                Text(verbatim: loc(f.0)).font(.subheadline.weight(filter == i ? .semibold : .medium))
                                    .padding(.horizontal, 14).frame(height: 32)
                                    .foregroundStyle(filter == i ? Color.white : Color.primary)
                                    .background(Capsule().fill(filter == i ? Color.accentColor : Color.editorTile))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 3), spacing: 10) {
                        ForEach(Self.filters[filter].1) { pr in
                            tile(pr.symbol, pr.title, pr.short) {
                                if pr.hasScreen { path.append(.values(pr)) } else { onPick(pr, pr.rules(values)) }
                            }
                        }
                        if filter == 0 {
                            tile("gearshape", loc("Свої правила"), loc("умова вручну")) { path.append(.custom) }
                        }
                    }
                }
                .padding(16)
            }
            .navigationTitle(loc("Коли змінювати?"))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Скасувати") { dismiss() } } }
            .navigationDestination(for: Step.self) { step in
                switch step {
                case .values(let pr): PresetValuesView(preset: pr, values: $values) { onPick(pr, pr.rules(values)) }
                case .custom: CustomRuleForm(initial: initialRule, onAdd: onCustom)
                }
            }
        }
        .presentationDetents([.large])
    }

    private func tile(_ symbol: String, _ title: String, _ sub: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            VStack(spacing: 6) {
                Image(systemName: symbol).font(.system(size: 26)).foregroundStyle(Color.accentColor).frame(height: 34)
                Text(verbatim: title).font(.footnote.weight(.semibold)).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.8)
                Text(verbatim: sub).font(.caption2).foregroundStyle(.secondary).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.8)
            }
            .frame(maxWidth: .infinity, minHeight: 112, alignment: .top)
            .padding(.vertical, 10).padding(.horizontal, 4)
            .background(RoundedRectangle(cornerRadius: 16).fill(Color.editorTile))
        }
        .buttonStyle(.plain)
    }
}

/// Значення готового прикладу перед додаванням (і при «Змінити»)
struct PresetValuesView: View {
    let preset: ConditionPreset
    @Binding var values: PresetValues
    var onAdd: () -> Void

    private var possible: Bool { preset.possible(values) }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                if preset == .workHours {
                    section("ГОДИНИ")
                    StepValueRow(title: loc("З"), value: $values.from, range: 0...23, format: { "\($0):00" })
                    StepValueRow(title: loc("До"), value: $values.to, range: 1...23, format: { "\($0):00" })
                    section("ДНІ")
                    dayChips
                } else if preset == .night {
                    section("ГОДИНИ")
                    StepValueRow(title: loc("З"), value: $values.nightFrom, range: 0...23, format: { "\($0):00" })
                    StepValueRow(title: loc("До"), value: $values.nightTo, range: 0...23, format: { "\($0):00" })
                } else if preset == .lowBattery {
                    section("ЗАРЯД")
                    StepValueRow(title: loc("Менше ніж"), value: $values.battery, range: 5...95, step: 5, format: { "\($0) %" })
                }
                section("ЯК ЦЕ ПРАЦЮВАТИМЕ")
                Text(verbatim: preset == .sunEvent ? preset.caption : String(format: loc("%@ — «%@», решту часу — «%@»"), preset.describe(values), preset.yesTitle, preset.noTitle))
                    .font(.subheadline).fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(14)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                if preset == .sunEvent {
                    HStack {
                        sample(rise: false, "15:36").frame(maxWidth: .infinity)
                        sample(rise: true, "07:27").frame(maxWidth: .infinity)
                    }
                    .padding(14)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                    section("ПОТРІБНО")
                    Text(verbatim: loc("Band 11 і погода з телефона. Під елементом лежить заливка під колір фону: інші елементи під ним не видно."))
                        .font(.subheadline).fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(14)
                        .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                }
                if !possible {
                    Text(verbatim: loc("Так не буває: жодне значення не підходить під ці перевірки.")).font(.footnote).foregroundStyle(.orange)
                }
            }
            .padding(16)
        }
        .navigationTitle(preset.title)
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { ToolbarItem(placement: .confirmationAction) { Button(loc("Додати"), action: onAdd).disabled(!possible) } }
    }

    private var dayChips: some View {
        HStack(spacing: 6) {
            ForEach(WeekDays.order, id: \.self) { d in
                let on = values.days.contains(d)
                Button { if on { values.days.remove(d) } else { values.days.insert(d) } } label: {
                    Text(verbatim: WeekDays.short(d)).font(.caption.weight(on ? .semibold : .medium))
                        .lineLimit(1).minimumScaleFactor(0.7)
                        .frame(maxWidth: .infinity).frame(height: 30)
                        .foregroundStyle(on ? Color.white : Color.primary)
                        .background(RoundedRectangle(cornerRadius: 9).fill(on ? Color.accentColor : Color.editorTile))
                }
                .buttonStyle(.plain)
            }
        }
    }

    private func sample(rise: Bool, _ time: String) -> some View {
        HStack(spacing: 6) {
            if let cg = SunEvent.icon(rise: rise).cgImage { Image(decorative: cg, scale: 1).resizable().frame(width: 24, height: 24) }
            Text(verbatim: time).font(.headline).monospacedDigit()
        }
    }

    private func section(_ s: String) -> some View {
        Text(verbatim: loc(s)).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
    }
}

/// Рядок «назва — значення» з системним лічильником, як у панелі елемента
struct StepValueRow: View {
    let title: String
    @Binding var value: Int
    let range: ClosedRange<Int>
    var step = 1
    var format: (Int) -> String = { "\($0)" }

    var body: some View {
        Stepper(value: $value, in: range, step: step) {
            HStack {
                Text(verbatim: title).font(.subheadline)
                Spacer()
                Text(verbatim: format(value)).font(.subheadline).monospacedDigit().foregroundStyle(.secondary)
            }
        }
    }
}
