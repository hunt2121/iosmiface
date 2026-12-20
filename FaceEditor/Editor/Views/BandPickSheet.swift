// SPDX-License-Identifier: MIT
// Для кого зберегти .bin, коли циферблат для Band 10 і Band 11 збирається по-різному (слоти віджетів, вибір кольору).
// За замовчуванням ввімкнені обидва: буде два файли з позначками B10 і B11.

import SwiftUI

struct BandPickSheet: View {
    var onSave: (Bool, Bool) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var b10 = true
    @State private var b11 = true

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    Toggle("Smart Band 10", isOn: $b10)
                    Toggle("Smart Band 11", isOn: $b11)
                } footer: {
                    Text("Band 10 і Band 11 влаштовані по-різному, тому цей циферблат для них збирається окремо: слоти віджетів, вибір кольору та інше. За замовчуванням ввімкнені обидва. Можна зняти один: буде один файл із позначкою B10 або B11.")
                }
            }
            .navigationTitle("Зберегти .bin")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Скасувати") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button(b10 && b11 ? "Зберегти 2 файли" : "Зберегти файл") { dismiss(); onSave(b10, b11) }
                        .disabled(!b10 && !b11)
                }
            }
        }
        .presentationDetents([.medium])
    }
}

/// Встановлення циферблата, що збирається по-різному, коли модель підключеного браслета невідома: вибір одного з двох.
/// Якщо модель відома, вибору немає: збирається версія для підключеного браслета.
struct BandInstallSheet: View {
    var initialBand11: Bool
    var onInstall: (Bool) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var band11 = false

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    row("Smart Band 10", selected: !band11) { band11 = false }
                    row("Smart Band 11", selected: band11) { band11 = true }
                } footer: {
                    Text("Band 10 і Band 11 влаштовані по-різному, тому цей циферблат збирається для них окремо. Вибери, для якого браслета встановити.")
                }
            }
            .navigationTitle("Встановити на пристрій")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Скасувати") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) { Button("Встановити") { dismiss(); onInstall(band11) } }
            }
        }
        .presentationDetents([.medium])
        .onAppear { band11 = initialBand11 }
    }

    private func row(_ title: String, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack {
                Text(verbatim: title)
                Spacer()
                if selected { Image(systemName: "checkmark").foregroundStyle(Color.accentColor) }
            }
        }
        .foregroundStyle(.primary)
    }
}

extension FaceProject {
    /// У циферблаті є слоти з віджетами (на Band 10 і Band 11 вони влаштовані по-різному)
    var hasWidgetSlots: Bool { resources.elements.contains { $0.tag == "Slot" && !$0.all("Item").isEmpty } || ColorVariants.isEnabled(self) }   // слоти або кольори: для Band 11 збираються інакше

    /// Збирає .bin для вибраних браслетів: B10 — як завжди, B11 — на копії (рамка 1:1, заголовок Band 11, віджети слотів огорнуті).
    /// Файли мають позначки B10 / B11 в імені.
    @MainActor func exportBandFiles(b10: Bool, b11: Bool) async throws -> (ShareItem, [String]) {
        var urls: [URL] = [], warnings: [String] = []
        if b10 {
            let (d, w) = try await compileAsync()
            urls.append(try ShareItem.write(d, name: name + "-B10")); warnings += w
        }
        if b11 {
            let (d, w) = try await compileAsync(band11: true)
            urls.append(try ShareItem.write(d, name: name + "-B11")); warnings += w
        }
        return (ShareItem(urls: urls), warnings)
    }
}
