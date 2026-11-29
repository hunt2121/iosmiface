import SwiftUI
import BandFaceKit

/// Сторінка «SpO2»: синхронізація вимірювань в Apple Health і налаштування SpO2 на браслеті.
/// Системна `Form`; довгі підписи переносяться, а не обрізаються.
struct SpO2SyncView: View {
    @EnvironmentObject var ble: BLEManager
    @StateObject private var sync: SpO2Sync
    /// Ключ браслета (16 байтів); nil — ключа немає або він неправильний
    let authKey: [UInt8]?

    init(ble: BLEManager, authKey: [UInt8]?) {
        _sync = StateObject(wrappedValue: SpO2Sync(ble: ble))
        self.authKey = authKey
    }

    private var ready: Bool { authKey != nil && ble.connectedID != nil && ble.servicesReady }

    var body: some View {
        Form {
            Section {
                row(String(localized: "Час"), value: lastSyncText)
                row(String(localized: "Нових вимірювань"), value: "\(sync.lastCount)")
                row(String(localized: "Apple Health"),
                    value: sync.healthAllowed ? String(localized: "Дозволено") : String(localized: "Не дозволено"),
                    color: sync.healthAllowed ? Color.okGreen : Color.secondary)
            } header: {
                Text("Остання синхронізація")
            }

            Section {
                Button {
                    guard let key = authKey else { return }
                    Task { await sync.sync(authKey: key) }
                } label: {
                    HStack {
                        Spacer()
                        if case .working(let title) = sync.phase {
                            ProgressView().padding(.trailing, 6)
                            Text(title)
                        } else {
                            Text("Синхронізувати зараз").fontWeight(.semibold)
                        }
                        Spacer()
                    }
                }
                .disabled(!ready || sync.isBusy)
                if let p = sync.progress, p.total > 0 {
                    VStack(alignment: .leading, spacing: 6) {
                        ProgressView(value: Double(p.done), total: Double(p.total))
                        Text("Файлів: \(p.done) з \(p.total)").font(.footnote).foregroundStyle(.secondary)
                    }
                }
                if let error = sync.lastError {
                    Label {
                        Text(error).fixedSize(horizontal: false, vertical: true)
                    } icon: {
                        Image(systemName: "exclamationmark.circle.fill").foregroundStyle(Color.errorRed)
                    }
                    NavigationLink {
                        Form { Section { LogLinesView(store: ble.logStore) } }
                            .navigationTitle("Журнал")
                            .navigationBarTitleDisplayMode(.inline)
                    } label: {
                        Text("Відкрити журнал")
                    }
                }
            } footer: {
                Text(footerText).fixedSize(horizontal: false, vertical: true)
            }

            Section {
                if let s = sync.settings {
                    Picker("Режим", selection: modeBinding(s)) {
                        ForEach(s.availableModes, id: \.self) { mode in Text(Self.name(mode)).tag(mode) }
                    }
                    Picker("Період", selection: periodBinding(s)) {
                        ForEach(SpO2Settings.periods, id: \.self) { Text("\($0) хв").tag($0) }
                    }
                    if let enabled = s.alertEnabled {
                        Toggle("Сповіщення про низький SpO2", isOn: Binding(
                            get: { enabled },
                            set: { apply(.alertEnabled($0)) }))
                        Picker("Поріг", selection: thresholdBinding(s)) {
                            ForEach(SpO2Settings.thresholds, id: \.self) { Text("\($0) %").tag($0) }
                        }
                        .disabled(!enabled)
                    }
                } else {
                    Button("Прочитати з пристрою") { loadSettings() }
                        .disabled(!ready || sync.isBusy)
                }
            } header: {
                Text("Налаштування на браслеті")
            } footer: {
                Text("Показано те, що зараз стоїть на браслеті. «Цілодобово» доступне лише якщо браслет це підтримує.")
                    .fixedSize(horizontal: false, vertical: true)
            }
            .disabled(sync.isBusy)
        }
        .navigationTitle("SpO2")
        .navigationBarTitleDisplayMode(.inline)
        .task { if ready && sync.settings == nil { loadSettings() } }
    }

    // MARK: - Допоміжне

    private func row(_ title: String, value: String, color: Color = .secondary) -> some View {
        HStack(alignment: .firstTextBaseline) {
            Text(title)
            Spacer(minLength: 12)
            Text(value).foregroundStyle(color).multilineTextAlignment(.trailing)
        }
    }

    private var lastSyncText: String {
        guard let date = sync.lastSync else { return String(localized: "Ще не було") }
        return date.formatted(date: .abbreviated, time: .shortened)
    }

    private var footerText: String {
        if authKey == nil { return String(localized: "Спершу введіть ключ у розділі «Ключ».") }
        if !ready { return String(localized: "Підключіть пристрій на «Головній».") }
        return String(localized: "Невдалі файли браслет не підтверджує: вони лишаються на ньому, а сирі дані зберігаються в журналі.")
    }

    private static func name(_ mode: SpO2Settings.Mode) -> String {
        switch mode {
        case .off: return String(localized: "Вимкнено")
        case .basic: return String(localized: "Базовий")
        case .allDay: return String(localized: "Цілодобово")
        }
    }

    private func loadSettings() {
        guard let key = authKey else { return }
        Task { await sync.loadSettings(authKey: key) }
    }

    private func apply(_ change: SpO2Settings.Change) {
        guard let key = authKey else { return }
        Task { await sync.change(change, authKey: key) }
    }

    private func modeBinding(_ s: SpO2Settings) -> Binding<SpO2Settings.Mode> {
        Binding(get: { s.mode ?? .basic }, set: { apply(.mode($0)) })
    }

    private func periodBinding(_ s: SpO2Settings) -> Binding<Int> {
        Binding(get: { s.period ?? 10 }, set: { apply(.period($0)) })
    }

    private func thresholdBinding(_ s: SpO2Settings) -> Binding<Int> {
        Binding(get: { s.alertThreshold ?? 85 }, set: { apply(.alertThreshold($0)) })
    }
}
