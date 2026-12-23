import SwiftUI
import UniformTypeIdentifiers
import BandFaceKit

/// Вимикач бета-функції застосунків .rpk. `false` ховає рядок на «Головній» (код лишається).
/// Повне видалення: `git revert` коміту «iOS: встановлення й видалення застосунків .rpk» і наступних про .rpk.
enum RpkFeature { static let enabled = true }

/// Значок застосунку — коло (як на браслеті): логотип із пакета або чорне коло з сірою сіткою 2×2.
struct RpkAppIcon: View {
    var size: CGFloat = 72
    /// Значок із пакета; без нього — фіксована сітка
    var image: UIImage? = nil
    /// Товщина рамки ззовні, як у капсули циферблата (`FaceCapsule`): сіра `gray.opacity(0.45)`. 0 — без рамки.
    /// Розмір `size` — лише чорне коло; повний розмір значка `size + 2 * rim`.
    var rim: CGFloat = 0

    var body: some View {
        if rim > 0 {
            core(stroke: false).padding(rim).background(Circle().fill(Color.gray.opacity(0.45)))
        } else {
            core(stroke: true)
        }
    }

    @ViewBuilder private func core(stroke: Bool) -> some View {
        let cell = size * 0.15, gap = size * 0.06
        ZStack {
            Circle().fill(Color.black)
            if let image {
                Image(uiImage: image).resizable().interpolation(.high).scaledToFill()
                    .frame(width: size, height: size)
                    .clipShape(Circle())
            } else {
            VStack(spacing: gap) {
                ForEach(0..<2, id: \.self) { _ in
                    HStack(spacing: gap) {
                        ForEach(0..<2, id: \.self) { _ in
                            RoundedRectangle(cornerRadius: cell * 0.25, style: .continuous)
                                .fill(Color(white: 0.34)).frame(width: cell, height: cell)
                        }
                    }
                }
            }
            }
            if stroke { Circle().strokeBorder(Color(white: 0.3), lineWidth: 1) }
        }
        .frame(width: size, height: size)
    }
}

/// Позначка «NEW»: центр по висоті великих літер сусіднього тексту (без нижніх виносів).
struct NewBadge: View {
    var body: some View {
        Text(verbatim: "NEW")
            .font(.system(size: 11, weight: .semibold))
            .foregroundStyle(Color.green)
            .padding(.horizontal, 7).padding(.vertical, 2.5)
            .background(Capsule().fill(Color.green.opacity(0.16)))
            .overlay(Capsule().strokeBorder(Color.green, lineWidth: 1))
            // піднятий на пів різниці висот великих літер (17 pt і 11 pt) — центри літер збігаються
            .alignmentGuide(.firstTextBaseline) { $0[.firstTextBaseline] + 2.2 }
    }
}

/// Останній прочитаний список застосунків пристрою: екран створюється заново при кожному вході,
/// тож без кешу список читався б із браслета щоразу. Оновлюють лише встановлення, видалення чи нове підключення.
enum RpkListCache {
    static var deviceID: String?
    static var apps: [RpkInfo] = []
    static var loaded = false
    /// Список щойно прочитано (показ превʼю на браслеті звіряє, чи його застосунок там є)
    static var onStore: (@MainActor (String, [RpkInfo]) -> Void)?
    static func store(_ id: String?, _ list: [RpkInfo]) {
        deviceID = id; apps = list; loaded = true
        if let id, let onStore { Task { @MainActor in onStore(id, list) } }
    }
    static func clear() { deviceID = nil; apps = []; loaded = false }
}

/// Окремий екран: встановлення .rpk і список застосунків на браслеті (бета).
struct RpkAppsView: View {
    @EnvironmentObject var ble: BLEManager
    let authKey: String
    @Binding var busy: Bool

    @State private var file: RpkFile?
    @State private var apps: [RpkInfo] = RpkListCache.apps
    @State private var loaded = RpkListCache.loaded
    @State private var importing = false
    @State private var deleting: RpkInfo?
    @State private var working = false
    /// Смуга прогресу для встановлення й видалення; читання списку її не показує
    @State private var transferring = false
    @State private var progress: Double = 0
    @State private var progressText = ""
    @State private var message: String?
    @State private var messageIsError = false

    private var ready: Bool {
        !busy && Hex.decode(authKey)?.count == 16 && ble.connectedID != nil && ble.servicesReady
    }

    private enum InstallKind { case install, update, already }

    /// Що робить кнопка: нове встановлення, оновлення (версія у файлі новіша за ту, що на браслеті) або вже є
    private var installKind: InstallKind {
        guard let file, loaded, let current = apps.first(where: { $0.id == file.id }) else { return .install }
        if let version = current.versionCode, file.versionCode > version { return .update }
        return .already
    }

    /// Значок вибраного пакета (nil — фіксована сітка)
    private var fileIcon: UIImage? {
        guard let bytes = file?.icon else { return nil }
        return UIImage(data: Data(bytes))
    }

    /// Картка: відступи 20 з усіх боків, скруглення 26 — як у картках магазину; значок з рамкою по центру блока тексту.
    private var installCard: some View {
        Section("Встановлення застосунку") {
            VStack(spacing: 20) {
                HStack(spacing: 20) {
                    RpkAppIcon(size: 72, image: fileIcon, rim: 3)
                    info.frame(maxWidth: .infinity, alignment: .leading)
                        .offset(y: -Self.inkShift)
                }
                installActions.frame(height: 40)
            }
            .padding(20)
            .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
                .fill(Color(.secondarySystemGroupedBackground)))
            .listRowInsets(EdgeInsets())
            .listRowBackground(Color.clear)
        }
    }

    /// Система центрує рамки рядків, а не видимі літери: над великими літерами назви повітря більше, ніж під третім рядком.
    /// Піднімаємо текст на пів різниці (за метриками шрифтів), щоб видимий текст був по центру значка.
    /// Два рядки списку (назва 17 + id 12): видима частина по центру значка — той самий розрахунок, що й для картки
    private static let listInkShift: CGFloat = {
        let body = UIFont.preferredFont(forTextStyle: .body), caption = UIFont.preferredFont(forTextStyle: .caption1)
        return ((body.ascender - body.capHeight) + caption.descender) / 2
    }()

    private static let inkShift: CGFloat = {
        let title = UIFont.preferredFont(forTextStyle: .title3), caption = UIFont.preferredFont(forTextStyle: .caption1)
        return ((title.ascender - title.capHeight) + caption.descender) / 2
    }()

    /// Ряд висотою 40 (стільки займає кнопка): дві кнопки, а під час роботи прогрес на їхньому місці — картка не змінює висоту.
    @ViewBuilder private var installActions: some View {
        if transferring {
            InstallProgress(progress: progress, text: progressText)
        } else {
            HStack(spacing: 10) {
                if file == nil {
                    Button { importing = true } label: { Text("Вибрати файл").rpkButtonText() }
                        .glassProminentStyle()
                } else {
                    Button { importing = true } label: { Text("Інший файл").rpkButtonText() }
                        .glassSecondaryStyle()
                }
                Button { if let file { run(.install(file)) } } label: {
                    (installKind == .update ? Text("Оновити") : Text("Встановити")).rpkButtonText()
                }
                .glassProminentStyle()
                .disabled(!ready || file == nil || installKind == .already)
            }
            .buttonBorderShape(.capsule)
            .controlSize(.regular)
        }
    }

    private var appsList: some View {
        Section {
            if !loaded {
                Text(Hex.decode(authKey)?.count == 16 ? "Список застосунків завантажується…" : "Підключіть пристрій, щоб побачити список")
                    .foregroundStyle(.secondary)
            } else if apps.isEmpty {
                Text("На пристрої немає застосунків").foregroundStyle(.secondary)
            }
            ForEach(apps) { app in
                // як картка «Застосунки» на «Головній»: значок 44 + рамка 2, значок→текст 18, відступи 20 і 15 (рядок 78)
                HStack(spacing: 18) {
                    RpkAppIcon(size: 44, image: RpkIconCache.image(for: app.id), rim: 2)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(app.name).lineLimit(1)
                        Text(app.id).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                    }
                    .offset(y: -Self.listInkShift)
                    Spacer()
                    if !app.sha.isEmpty {
                        Menu {
                            Button(role: .destructive) { deleting = app } label: { Label("Видалити", systemImage: "trash") }
                        } label: {
                            // три білі крапки як у TestFlight (виміряно: діаметр 3,5 pt, крок 7,8 pt), по центру рядка;
                            // символ «ellipsis» малює крапки нижче центру своєї рамки
                            HStack(spacing: 4.3) {
                                ForEach(0..<3, id: \.self) { _ in Circle().fill(Color.primary).frame(width: 3.5, height: 3.5) }
                            }
                            .frame(width: 36, height: 36)
                            .accessibilityLabel(Text("Видалити"))
                        }
                        .tint(.primary) // у рядку списку Menu фарбує мітку в акцентний колір
                        .disabled(!ready)
                    }
                }
                .listRowInsets(EdgeInsets(top: 15, leading: 20, bottom: 15, trailing: 20))
                // роздільник від тексту (20 + 48 + 18 − 20 = 66 від початку вмісту), як на «Головній»
                .alignmentGuide(.listRowSeparatorLeading) { $0[.leading] + 66 }
                .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                    if !app.sha.isEmpty && ready {
                        Button(role: .destructive) { deleting = app } label: { Label("Видалити", systemImage: "trash") }
                    }
                }
            }
        } header: {
            Text("Встановлено на пристрої")
        }
    }

    var body: some View {
        Form {
            installCard
            appsList
        }
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .principal) {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text("Застосунки").font(.headline)
                    NewBadge()
                }
            }
        }
        .fileImporter(isPresented: $importing, allowedContentTypes: [.data]) { fileChosen($0) }
        .alert(deleting.map { String(localized: "Видалити \($0.name) з пристрою?") } ?? "",
               isPresented: Binding(get: { deleting != nil }, set: { if !$0 { deleting = nil } }),
               presenting: deleting) { app in
            Button("Видалити", role: .destructive) { run(.delete(app)) }
            Button("Скасувати", role: .cancel) {}
        } message: { _ in
            Text("Встановити його знову можна з файлу.")
        }
        .onAppear {
            // кеш чинний лише для того самого підключеного пристрою
            if RpkListCache.deviceID != ble.connectedID.map({ String(describing: $0) }) { RpkListCache.clear(); apps = []; loaded = false }
            if ready && !loaded { run(.refresh) }
        }
        .onChange(of: ready) { if $0 && !loaded { run(.refresh) } }
        .onChange(of: ble.connectedID) { _ in apps = []; loaded = false; RpkListCache.clear() }
    }

    private func fileChosen(_ result: Result<URL, Error>) {
        do {
            let url = try result.get(), scoped = url.startAccessingSecurityScopedResource()
            defer { if scoped { url.stopAccessingSecurityScopedResource() } }
            file = try RpkFile(data: Data(contentsOf: url))
            message = nil
        } catch {
            file = nil; message = error.localizedDescription; messageIsError = true
        }
    }

    /// Назва, версія й пакет — завжди три рядки однакової висоти.
    private var info: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(file?.name ?? String(localized: "Файл не вибрано")).font(.title3.bold())
            Text(file.map { String(localized: "Версія \($0.versionName) · \(String($0.size / 1024)) КБ") } ?? String(localized: "Формат: .rpk"))
                .font(.footnote).foregroundStyle(.secondary)
            if !working, let message {
                Text(message).font(.footnote).foregroundStyle(messageIsError ? Color.errorRed : Color.okGreen)
            } else if let file {
                if installKind == .already {
                    Text("Вже встановлено").font(.footnote).foregroundStyle(.secondary)
                } else {
                    compatibilityLine(file.compatibility)
                }
            } else {
                Text("Натисніть «Вибрати файл»")
                    .font(.caption).foregroundStyle(.secondary)
            }
        }
        .lineLimit(1)
    }

    /// Один рядок сумісності: інформація, установку не блокує.
    /// Значок і текст — звичайний HStack (не Label: той резервує широку колонку під значок); значки однакового розміру.
    @ViewBuilder private func compatibilityLine(_ value: RpkCompatibility) -> some View {
        switch value {
        case .compatible:
            statusLine("Сумісний", "checkmark", Color.okGreen)
        case .notGuaranteed:
            statusLine("Сумісність не гарантована", "exclamationmark.triangle.fill", Color.orange)
        case .notForBand:
            statusLine("Не для браслета", "exclamationmark.triangle.fill", Color.orange)
        }
    }

    private func statusLine(_ text: LocalizedStringKey, _ symbol: String, _ color: Color) -> some View {
        HStack(spacing: 6) {
            Image(systemName: symbol).imageScale(.small).frame(width: 14, alignment: .leading)
            Text(text)
        }
        .font(.footnote).foregroundStyle(color)
    }

    private final class Flag: @unchecked Sendable { var value = false }

    /// Після обриву зв'язку: чекаємо, відновлюємо з'єднання й читаємо список, доки застосунок не з'явиться (до ~2 хв).
    @MainActor private func confirmInstalled(_ id: String, version: UInt32?, key: [UInt8], installer: FaceInstaller) async -> [RpkInfo]? {
        for _ in 0..<8 {
            try? await Task.sleep(nanoseconds: 5_000_000_000)
            if ble.connectedID == nil { ble.reconnectLast() }
            for _ in 0..<200 {
                if ble.connectedID != nil && ble.servicesReady { break }
                try? await Task.sleep(nanoseconds: 100_000_000)
            }
            guard ble.connectedID != nil && ble.servicesReady else { continue }
            if let apps = try? await installer.rpkList(authKey: key), apps.contains(where: { $0.id == id && (version == nil || $0.versionCode == version) }) { return apps }
        }
        return nil
    }

    private enum Operation { case refresh, install(RpkFile), delete(RpkInfo) }

    @MainActor private func run(_ operation: Operation) {
        // перше читання могли запустити двічі (відкриття екрана й зміна готовності): друга сесія збила б першу
        guard !working, ready, let key = Hex.decode(authKey) else { return }
        let updating = installKind == .update   // до початку: далі `apps` і `file` змінюються
        busy = true; working = true; progress = 0; message = nil
        switch operation { case .install, .delete: transferring = true; case .refresh: break }
        let deviceID = ble.connectedID
        switch operation {
        case .refresh: progressText = String(localized: "Читання списку…")
        case .install: progressText = String(localized: "Відкриття сесії…")
        case .delete: progressText = String(localized: "Видалення…")
        }
        Task { @MainActor in
            let idle = UIApplication.shared.isIdleTimerDisabled
            UIApplication.shared.isIdleTimerDisabled = true
            defer { busy = false; working = false; transferring = false; UIApplication.shared.isIdleTimerDisabled = idle }
            do {
                let installer = FaceInstaller(ble: ble)
                let result: [RpkInfo]
                var done: String?
                switch operation {
                case .refresh:
                    ble.addLog(String(localized: "Читання списку застосунків…"))
                    result = try await installer.rpkList(authKey: key)
                case .install(let f):
                    ble.addLog(String(localized: "Встановлення застосунку \(f.name)…"))
                    let sentAll = Flag()
                    do {
                        result = try await installer.installRpk(f, update: updating, authKey: key) { sent, total in
                            if sent >= total { sentAll.value = true }
                            Task { @MainActor in
                                progress = Double(sent) / Double(max(total, 1))
                                progressText = sent >= total ? String(localized: "Перевірка встановлення…") : String(localized: "Передача файлу…")
                            }
                        }
                    } catch where sentAll.value && !(error is RpkError) {
                        // Файл передано, а зв'язок обірвався (браслет реєструє застосунок): перевіряємо після перепідключення
                        progress = 1; progressText = String(localized: "Перевірка встановлення…")
                        guard let confirmed = await confirmInstalled(f.id, version: updating ? f.versionCode : nil, key: key, installer: installer) else {
                            throw RpkError.installUnconfirmed
                        }
                        result = confirmed
                    }
                    done = updating ? String(localized: "Застосунок оновлено") : String(localized: "Застосунок встановлено")
                    RpkIconCache.store(id: f.id, png: f.icon)
                    file = nil
                case .delete(let app):
                    ble.addLog(String(localized: "Видалення застосунку \(app.name)…"))
                    result = try await installer.deleteRpk(app, authKey: key)
                    done = String(localized: "Застосунок видалено")
                }
                guard ble.connectedID == deviceID else { throw BandError.disconnected }
                apps = result; loaded = true
                RpkListCache.store(deviceID.map { String(describing: $0) }, result)
                if let done { message = done; messageIsError = false; ble.addLog(done) }
            } catch {
                message = error.localizedDescription; messageIsError = true
                ble.addLog(error.localizedDescription)
                if case .refresh = operation { loaded = true }
            }
        }
    }
}

private extension View {
    /// Той самий вигляд підпису кнопок, що й у картці встановлення циферблата на «Головній»
    func rpkButtonText() -> some View {
        self.font(.subheadline.weight(.semibold))
            .lineLimit(1)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 4)
    }
}
