import Foundation
import UIKit
import BandFaceKit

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
            try await run(authKey: authKey) { installer, session, key in
                var installer = installer
                installer.replaceExisting = replace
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
        try await run(authKey: authKey) { installer, session, key in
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

    func rpkList(authKey: [UInt8]) async throws -> [RpkInfo] {
        try await run(authKey: authKey) { options, session, key in
            var installer = RpkInstaller()
            installer.phoneInfo = options.phoneInfo; installer.commandsAfterAuth = options.commandsAfterAuth
            return try await installer.list(authKey: key, session: session)
        }
    }

    func installRpk(_ file: RpkFile, update: Bool = false, authKey: [UInt8],
                    progress: (@Sendable (Int, Int) -> Void)? = nil) async throws -> [RpkInfo] {
        try await run(authKey: authKey) { options, session, key in
            var installer = RpkInstaller()
            installer.phoneInfo = options.phoneInfo; installer.commandsAfterAuth = options.commandsAfterAuth
            return try await installer.install(file, update: update, authKey: key, session: session, progress: progress)
        }
    }

    func deleteRpk(_ app: RpkInfo, authKey: [UInt8]) async throws -> [RpkInfo] {
        let list = try await run(authKey: authKey) { options, session, key in
            var installer = RpkInstaller()
            installer.phoneInfo = options.phoneInfo; installer.commandsAfterAuth = options.commandsAfterAuth
            return try await installer.delete(app, authKey: key, session: session)
        }
        RpkIconCache.remove(id: app.id)
        return list
    }

    /// Перша команда Mi Fitness після автентифікації (2/92: 4.59.1 = 2)
    private static let commandAfterAuth: [UInt8] = [0x08, 0x02, 0x10, 0x5C, 0x22, 0x05, 0xDA, 0x03, 0x02, 0x08, 0x02]

    /// Одна операція в окремій сесії з параметрами Mi Fitness: перевірки, підписка, налаштування бібліотеки.
    private func run<T>(
        authKey: [UInt8],
        _ body: (WatchfaceInstaller, BandSession, [UInt8]) async throws -> T
    ) async throws -> T {
        guard ble.connectedID != nil else { throw BandError.notConnected }
        guard ble.hasBandCharacteristics else { throw BandError.characteristicNotFound }
        guard authKey.count == 16 else { throw BandError.invalidAuthKey }
        let ble = self.ble
        let session = makeSession()
        defer {
            ble.onData = nil
            ble.onDisconnect = nil
        }
        guard await ble.subscribeBand() else { throw BandError.characteristicNotFound }
        var installer = WatchfaceInstaller()
        installer.phoneInfo = Self.phoneInfo()
        installer.commandsAfterAuth = [Self.commandAfterAuth]
        return try await body(installer, session, authKey)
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

extension RpkError: @retroactive LocalizedError {
    public var errorDescription: String? {
        switch self {
        case .invalidFile:
            return String(localized: "Некоректний файл: це не застосунок .rpk")
        case .alreadyInstalled:
            return String(localized: "Цей застосунок уже встановлено. Щоб замінити його, спершу видаліть його зі списку")
        case .rejected(let status):
            switch status {
            case -1: return String(localized: "Пристрій зайнятий іншою передачею. Спробуйте пізніше")
            case -2: return String(localized: "Цей застосунок уже є на пристрої")
            case -3: return String(localized: "На пристрої бракує місця")
            case -4: return String(localized: "Заряд пристрою замалий")
            default: return String(localized: "Пристрій відхилив операцію (статус \(String(status)))")
            }
        case .transferDenied:
            return String(localized: "Пристрій не дозволив передачу застосунку. Можливо, він не приймає сторонні застосунки")
        case .tooManyParts:
            return String(localized: "Файл завеликий для передачі на цей пристрій")
        case .missingSha:
            return String(localized: "Пристрій не надав даних для видалення цього застосунку")
        case .badResponse:
            return String(localized: "Пристрій відповів несподівано. Спробуйте ще раз")
        case .installFailed(let code):
            return String(localized: "Пристрій не прийняв застосунок (код \(String(code))). Пакет може бути несумісним із пристроєм")
        case .installUnconfirmed:
            return String(localized: "Файл передано, але пристрій не підтвердив встановлення. Можливо, він не приймає сторонні застосунки")
        case .deleteUnconfirmed:
            return String(localized: "Видалення не підтверджено: застосунок лишився в списку")
        }
    }
}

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

/// Мініатюри значків застосунків .rpk (64 × 64, PNG — стиснений формат), щоб показувати їх у списку встановлених.
/// Браслет значків не віддає (RPK.md), тож єдине джерело — пакет під час встановлення. Ключ — id застосунку.
/// Зберігається в Application Support (не в Caches, щоб систему не очищала), поза резервними копіями.
enum RpkIconCache {
    static let side = 64
    private static let memory = NSCache<NSString, UIImage>()

    private static let directory: URL? = {
        guard var url = try? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                     appropriateFor: nil, create: true) else { return nil }
        url.appendPathComponent("RpkIcons", isDirectory: true)
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        var values = URLResourceValues(); values.isExcludedFromBackup = true
        try? url.setResourceValues(values)
        return url
    }()

    /// Ім'я файла з id: лише літери й цифри, решта кодується (шлях вийти за теку не може)
    private static func file(_ id: String) -> URL? {
        guard !id.isEmpty, let name = id.addingPercentEncoding(withAllowedCharacters: .alphanumerics) else { return nil }
        return directory?.appendingPathComponent(name + ".png")
    }

    /// Зберігає мініатюру значка з пакета. Без значка (або якщо його не прочитати) старий значок цього id прибирається.
    static func store(id: String, png: [UInt8]?) {
        guard let url = file(id) else { return }
        memory.removeObject(forKey: id as NSString)
        guard let png, let source = UIImage(data: Data(png)), source.size.width > 0, source.size.height > 0 else {
            try? FileManager.default.removeItem(at: url); return
        }
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1; format.opaque = false
        let target = CGFloat(side)
        let thumb = UIGraphicsImageRenderer(size: CGSize(width: target, height: target), format: format).image { _ in
            // заповнити квадрат по меншій стороні (значок квадратний, але на всяк випадок)
            let k = max(target / source.size.width, target / source.size.height)
            let w = source.size.width * k, h = source.size.height * k
            source.draw(in: CGRect(x: (target - w) / 2, y: (target - h) / 2, width: w, height: h))
        }
        guard let data = thumb.pngData() else { return }
        try? data.write(to: url, options: .atomic)
    }

    static func image(for id: String) -> UIImage? {
        if let cached = memory.object(forKey: id as NSString) { return cached }
        guard let url = file(id), let data = try? Data(contentsOf: url), let image = UIImage(data: data) else { return nil }
        memory.setObject(image, forKey: id as NSString)
        return image
    }

    /// Видалення застосунку — видаляємо й значок
    static func remove(id: String) {
        memory.removeObject(forKey: id as NSString)
        if let url = file(id) { try? FileManager.default.removeItem(at: url) }
    }
}
