import Foundation
import BandFaceKit

/// Експериментальні режими протоколу для порівняння на одному циферблаті (налаштування розробника).
/// Усі за замовчуванням ВИМКНЕНО: без них поведінка така, як була.
enum DevTuning {
    private static let defaults = UserDefaults.standard
    /// A. Низька затримка: nil — вимкнено, інакше значення 0/1/2 для 2/67 перед 4/4
    static var lowLatency: Int? {
        guard let value = defaults.object(forKey: "dev.lowLatency") as? Int, (0...2).contains(value) else { return nil }
        return value
    }
    /// B. Вікно передачі файлу: 12 (за замовчуванням) / 18 / 24
    static var fileWindow: Int {
        let value = defaults.integer(forKey: "dev.fileWindow")
        return [12, 18, 24].contains(value) ? value : 12
    }
    /// C. Швидкий старт
    static var fastStart: Bool { defaults.bool(forKey: "dev.fastStart") }
    /// D. Одна сесія на сценарій (стан + встановлення)
    static var oneSession: Bool { defaults.bool(forKey: "dev.oneSession") }

    static var flagsDescription: String {
        "A=\(lowLatency.map(String.init) ?? "off") B=\(fileWindow) C=\(fastStart ? "on" : "off") D=\(oneSession ? "on" : "off")"
    }

    /// Підсумковий рядок останнього встановлення (разом із режимами) — для порівняння
    static var lastSummary: String { defaults.string(forKey: "dev.lastInstallSummary") ?? "" }
    static func saveSummary(_ line: String) { defaults.set(line, forKey: "dev.lastInstallSummary") }
}

/// Встановлення циферблата через BandFaceKit поверх уже підключеного браслета.
/// Одна операція — одна сесія: бібліотека відкриває, автентифікує й завжди закриває її сама.
@MainActor
final class FaceInstaller {
    private let ble: BLEManager

    init(ble: BLEManager) {
        self.ble = ble
    }

    /// Повертає текст для користувача; помилки — `BandError` з локалізованим описом.
    func install(_ face: FaceFile, authKey: [UInt8],
                 replace: Bool = false,
                 progress: @escaping (Double, String) -> Void) async throws -> String {
        do {
            return try await installOnce(face, authKey: authKey, replace: replace, progress: progress)
        } catch BandError.sessionOpenFailed {
            // Найчастіше iOS перестала доставляти нам сповіщення: нове з'єднання дає чисту підписку
            ble.addLog(String(localized: "Пристрій не відповідає — перепідключаюся…"))
            progress(0, String(localized: "Перепідключення…"))
            guard await ble.reconnect() else { throw BandError.sessionOpenFailed }
            return try await installOnce(face, authKey: authKey, replace: replace, progress: progress)
        }
    }

    private func installOnce(_ face: FaceFile, authKey: [UInt8], replace: Bool,
                             progress: @escaping (Double, String) -> Void) async throws -> String {
        progress(0, String(localized: "Відкриття сесії…"))
        let reporter = PhaseReporter(face: face, ble: ble, progress: progress)
        do {
            try await run(authKey: authKey, reuse: DevTuning.oneSession) { installer, session, key in
                var installer = installer
                installer.replaceExisting = replace
                installer.fastStart = DevTuning.fastStart
                installer.lowLatencyValue = DevTuning.lowLatency
                let ble = self.ble
                installer.onSummary = { timings in
                    let line = "[\(DevTuning.flagsDescription)] " + timings.summaryLine
                    DevTuning.saveSummary(line)
                    DispatchQueue.main.async { ble.addLog("summary: " + line) }
                }
                try await installer.install(face, authKey: key, session: session) { phase in
                    reporter.record(phase)
                    DispatchQueue.main.async { reporter.show(phase) }
                }
            }
        } catch {
            if case BandError.timeout = error {
                if reporter.reachedActivation {
                    // Файл уже на браслеті, але команду активації браслет не підтвердив
                    ble.addLog(String(localized: "Пристрій не підтвердив активацію"))
                    throw InstallFailure(errorDescription: String(localized: "Циферблат передано, але пристрій не підтвердив активацію. Виберіть його на пристрої вручну"))
                }
                // Кажемо, на якому саме етапі браслет замовк
                throw InstallFailure(errorDescription: String(localized: "Пристрій не відповів (\(reporter.stage))"))
            }
            throw error
        }
        // Після прийому файлу браслет сам вмикає новий циферблат
        return reporter.alreadyInstalled
            ? String(localized: "Циферблат уже був на пристрої, його активовано")
            : String(localized: "Циферблат встановлено й активовано")
    }

    /// Сесія з параметрами Mi Fitness; підписує обробники даних і розриву з'єднання.
    private func makeSession() -> BandSession {
        let ble = self.ble
        var configuration = BandSession.Configuration()
        if UserDefaults.standard.bool(forKey: "verboseLog") {
            configuration.log = { text in DispatchQueue.main.async { ble.debug(text) } }
        }
        // Діагностика (відповідь на відкриття, таймінги, передача файлу) — завжди й лише в журнал
        configuration.diagnostics = { text in DispatchQueue.main.async { ble.addLog(text) } }
        configuration.fileWindow = DevTuning.fileWindow
        configuration.onOtherApp = { _ in
            DispatchQueue.main.async { ble.addLog(String(localized: "Mi Fitness почав синхронізацію з пристроєм")) }
        }
        configuration.openParameters = [
            (key: 1, value: [0x01, 0x00, 0x00]),
            (key: 7, value: [0x1B, 0x02, 0x00]),
            (key: 2, value: [0xFF, 0xFF]),
            (key: 5, value: [0x01]),
            (key: 6, value: Array("iPhone".utf8)),
            (key: 3, value: [0x10, 0x00]),
            (key: 4, value: [0x98, 0x3A]),
        ]
        let session = BandSession(transport: ble, configuration: configuration)
        ble.onData = { uuid, data in
            if uuid == BandGATT.rx { session.receive(data) }
        }
        ble.onDisconnect = { Task { await session.connectionLost() } }
        return session
    }

    /// Циферблати й стан батареї за одну сесію.
    func bandState(authKey: [UInt8]) async throws -> (faces: [WatchfaceInfo], info: BandInfo) {
        try await run(authKey: authKey, keepOpen: DevTuning.oneSession) { installer, session, key in
            try await installer.bandState(authKey: key, session: session)
        }
    }

    /// Робить циферблат активним; повертає оновлений список.
    func activateFace(id: String, authKey: [UInt8]) async throws -> [WatchfaceInfo] {
        try await run(authKey: authKey) { installer, session, key in
            try await installer.activateWatchface(id: id, authKey: key, session: session)
        }
    }

    /// Видаляє циферблат з браслета; повертає оновлений список.
    func deleteFace(id: String, authKey: [UInt8]) async throws -> [WatchfaceInfo] {
        try await run(authKey: authKey) { installer, session, key in
            try await installer.deleteWatchface(id: id, authKey: key, session: session)
        }
    }

    /// Перша команда Mi Fitness після автентифікації (2/92: 4.59.1 = 2)
    private static let commandAfterAuth: [UInt8] = [0x08, 0x02, 0x10, 0x5C, 0x22, 0x05, 0xDA, 0x03, 0x02, 0x08, 0x02]

    /// Сесія, яку режим D лишив відкритою після `bandState` для наступного встановлення.
    private struct KeptSession { let session: BandSession; let token: UUID }
    private static var kept: KeptSession?

    /// Закриває сесію, залишену режимом D (якщо є).
    private func closeKept() async {
        guard let kept = Self.kept else { return }
        Self.kept = nil
        await kept.session.close()
        ble.onData = nil
        ble.onDisconnect = nil
    }

    /// Одна операція в окремій сесії з параметрами Mi Fitness: перевірки, підписка, налаштування бібліотеки.
    /// `keepOpen` і `reuse` — експериментальний режим D (одна сесія на «стан + встановлення»); за замовчуванням вимкнені.
    private func run<T>(
        authKey: [UInt8],
        keepOpen: Bool = false,
        reuse: Bool = false,
        _ body: (WatchfaceInstaller, BandSession, [UInt8]) async throws -> T
    ) async throws -> T {
        guard ble.connectedID != nil else { throw BandError.notConnected }
        guard ble.hasBandCharacteristics else { throw BandError.characteristicNotFound }
        guard authKey.count == 16 else { throw BandError.invalidAuthKey }
        let ble = self.ble

        var reused: BandSession?
        if let kept = Self.kept {
            if reuse, await kept.session.state == .authenticated {
                Self.kept = nil
                reused = kept.session
                ble.addLog("session: reusing the open session (mode D)")
            } else {
                await closeKept()
            }
        }
        let session = reused ?? makeSession()
        var keepHandlers = false
        defer {
            if !keepHandlers {
                ble.onData = nil
                ble.onDisconnect = nil
            }
        }
        if reused == nil {
            guard await ble.subscribeBand() else { throw BandError.characteristicNotFound }
        }
        var installer = WatchfaceInstaller()
        installer.phoneInfo = Self.phoneInfo()
        installer.commandsAfterAuth = [Self.commandAfterAuth]
        installer.reuseOpenSession = reused != nil
        installer.keepOpenAfterState = keepOpen
        let result = try await body(installer, session, authKey)
        if keepOpen {
            // Сесія лишається відкритою для встановлення; якщо воно не почнеться за 15 с — закриваємо
            keepHandlers = true
            let token = UUID()
            Self.kept = KeptSession(session: session, token: token)
            Task {
                try? await Task.sleep(for: .seconds(15))
                if Self.kept?.token == token {
                    Self.kept = nil
                    await session.close()
                    ble.onData = nil
                    ble.onDisconnect = nil
                }
            }
        }
        return result
    }

    /// Дані про телефон як у Mi Fitness (з запису HCI): 1 = 1, 2 = 27.2, 3 = "Unknown",
    /// 4 = 25183776 (схоже на прапорці можливостей), 5 = регіон.
    private static func phoneInfo() -> [UInt8] {
        var w = ProtoWriter()
        w.varint(1, UInt64(1))
        w.float(2, 27.2)
        w.string(3, "Unknown")
        w.varint(4, UInt64(25_183_776))
        w.string(5, Locale.current.region?.identifier ?? "UA")
        return w.output
    }
}

/// Перетворює етапи бібліотеки на прогрес і записи журналу.
/// `record` викликається одразу з потоку бібліотеки, `show` — на головному потоці
/// (через DispatchQueue.main, що зберігає порядок етапів).
private final class PhaseReporter: @unchecked Sendable {
    private let face: FaceFile
    private let ble: BLEManager
    private let progress: (Double, String) -> Void
    private let lock = NSLock()
    private var _reachedActivation = false
    private var _alreadyInstalled = false
    private var _stage = String(localized: "відкриття сесії")

    init(face: FaceFile, ble: BLEManager, progress: @escaping (Double, String) -> Void) {
        self.face = face
        self.ble = ble
        self.progress = progress
    }

    var reachedActivation: Bool { lock.withLock { _reachedActivation } }
    var alreadyInstalled: Bool { lock.withLock { _alreadyInstalled } }
    /// Назва поточного етапу для повідомлення про тайм-аут.
    var stage: String { lock.withLock { _stage } }

    func record(_ phase: InstallPhase) {
        lock.withLock {
            switch phase {
            case .authenticating: _stage = String(localized: "автентифікація")
            case .requestingInstall: _stage = String(localized: "запит на встановлення")
            case .removingOldVersion: _stage = String(localized: "видалення циферблата")
            case .uploading: _stage = String(localized: "передача даних")
            case .activating:
                _stage = String(localized: "активація циферблата")
                _reachedActivation = true
            case .done(let already): _alreadyInstalled = already
            case .connecting, .closing: break
            }
        }
    }

    func show(_ phase: InstallPhase) {
        switch phase {
        case .connecting:
            progress(0, String(localized: "Відкриття сесії…"))
        case .authenticating:
            progress(0, String(localized: "Автентифікація…"))
        case .requestingInstall:
            ble.addLog(String(localized: "Підключено до пристрою"))
            ble.addLog(String(localized: "Встановлення \(face.id) (\(String(face.size / 1024)) КБ)…"))
            progress(0, String(localized: "Запит на встановлення…"))
        case .removingOldVersion:
            ble.addLog(String(localized: "Знайдено стару версію цього циферблата — замінюю"))
        case .uploading(let sent, let total):
            if sent == 0 { ble.addLog(String(localized: "Передача файлу (частин: \(String(total)))…")) }
            guard total > 0 else { return }
            progress(Double(sent) / Double(total), String(localized: "Передача \(String(sent))/\(String(total))"))
            if sent == total { ble.addLog(String(localized: "Файл передано")) }
        case .activating:
            progress(1, String(localized: "Активація…"))
        case .closing:
            break
        case .done(let already):
            if already { ble.addLog(String(localized: "Цей циферблат уже є на пристрої")) }
        }
    }
}

struct InstallFailure: LocalizedError {
    let errorDescription: String?
}

// MARK: - Тексти помилок бібліотеки

extension BandError: @retroactive LocalizedError {
    public var errorDescription: String? {
        switch self {
        case .notConnected:
            return String(localized: "Пристрій не підключено")
        case .characteristicNotFound:
            return String(localized: "У пристрою немає BLE-характеристик 0x5E/0x5F. Схоже, на цій прошивці обмін іде лише через Bluetooth Classic, який iOS не підтримує.")
        case .invalidAuthKey:
            return String(localized: "Auth key має бути 32 hex-символи (16 байт)")
        case .authKeyMismatch, .notAuthenticated:
            return String(localized: "Автентифікація не вдалася: перевірте auth key")
        case .sessionOpenFailed, .sessionNotOpen:
            return String(localized: "Пристрій не відповів (\(String(localized: "відкриття сесії")))")
        case .timeout:
            return String(localized: "Пристрій не відповів (\(String(localized: "передача даних")))")
        case .installRejected(let status):
            let why = String(localized: "статус \(String(status))") + ". "
                + String(localized: "Можливо, стара версія цього циферблата зараз активна (перемкніть інший), власних циферблатів забагато (ліміт ≈10) або файл не для цього пристрою")
            return String(localized: "Пристрій відхилив операцію: \(why)")
        case .uploadRejected(let status):
            return String(localized: "Пристрій відхилив операцію: \(String(localized: "несподівана відповідь на завантаження (\(String(status)))"))")
        case .installAborted(let status):
            return String(localized: "Пристрій перервав прийом файлу (статус \(String(status))). Спробуйте ще раз")
        case .activationFailed:
            return String(localized: "Пристрій не активував циферблат. Спробуйте встановити ще раз")
        case .malformedResponse, .malformedProtobuf:
            return String(localized: "Пристрій відхилив операцію: \(String(localized: "некоректні параметри завантаження"))")
        case .invalidFaceFile(let why):
            let reason: String
            switch why {
            case "file too short": reason = String(localized: "файл замалий для циферблата")
            case "bad signature": reason = String(localized: "це не файл циферблата Xiaomi (немає заголовка 5A A5)")
            case "bad watchface id": reason = String(localized: "у заголовку немає ідентифікатора циферблата")
            default: reason = why
            }
            return String(localized: "Некоректний файл циферблата: \(reason)")
        case .invalidPreview(let why):
            return String(localized: "Некоректний файл циферблата: \(why)")
        case .database(let why):
            return why
        case .cancelled, .disconnected:
            return String(localized: "З'єднання розірвано")
        }
    }
}
