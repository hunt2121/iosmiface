import SwiftUI

/// Експериментальні режими протоколу (налаштування розробника): A, B, C, D + підсумок останнього встановлення.
/// Значення зберігаються в UserDefaults (ключі `dev.*`), читає їх `DevTuning` у FaceInstaller.swift.
/// За замовчуванням усе вимкнено. Не підключено: потрібен 🔓 для ContentView.swift (див. README).
struct DevTuningSection: View {
    @AppStorage("dev.lowLatency") private var lowLatency = -1      // -1 вимкнено, 0/1/2 — значення 2/67
    @AppStorage("dev.fileWindow") private var fileWindow = 12      // 12 / 18 / 24
    @AppStorage("dev.fastStart") private var fastStart = false
    @AppStorage("dev.oneSession") private var oneSession = false
    @AppStorage("dev.lastInstallSummary") private var summary = ""
    @State private var copied = false

    var body: some View {
        Section {
            Picker("A. Низька затримка (2/67)", selection: $lowLatency) {
                Text("Вимкнено").tag(-1)
                Text("Значення 0").tag(0)
                Text("Значення 1").tag(1)
                Text("Значення 2").tag(2)
            }
            Picker("B. Вікно передачі", selection: $fileWindow) {
                Text("12 (зараз)").tag(12)
                Text("18").tag(18)
                Text("24").tag(24)
            }
            Toggle("C. Швидкий старт", isOn: $fastStart)
            Toggle("D. Одна сесія на сценарій", isOn: $oneSession)
            Button {
                UIPasteboard.general.string = summary
                copied = true
            } label: {
                Text(copied ? "Скопійовано" : "Копіювати підсумковий рядок останнього встановлення")
                    .fixedSize(horizontal: false, vertical: true)
            }
            .disabled(summary.isEmpty)
            if !summary.isEmpty {
                Text(summary).font(.footnote).foregroundStyle(.secondary).textSelection(.enabled)
            }
        } header: {
            Text("Експериментальні режими")
        } footer: {
            Text("Усе вимкнено за замовчуванням. Режими змінюють лише спосіб встановлення циферблата.")
        }
    }
}
