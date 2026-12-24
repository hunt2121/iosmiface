import UIKit
import CryptoKit
import BandFaceKit

/// Встановлення циферблата через BandFaceKit поверх уже підключеного браслета.
/// Усі екрани працюють через одну довгу сесію (`BandLink`): вона відкривається при першій дії, а закривається
/// без дій, при згортанні застосунку й коли з браслетом починає працювати Mi Fitness.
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
            try await run(authKey: authKey) { link in
                try await link.install(face, authKey: authKey, replaceExisting: replace) { phase in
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

    /// Нова сесія з параметрами Mi Fitness; підписує обробники даних і розриву з'єднання.
    private static func makeSession(_ ble: BLEManager) async throws -> BandSession {
        guard ble.connectedID != nil else { throw BandError.notConnected }
        guard ble.hasBandCharacteristics else { throw BandError.characteristicNotFound }
        var configuration = BandSession.Configuration()
        if UserDefaults.standard.bool(forKey: "verboseLog") {
            configuration.log = { text in DispatchQueue.main.async { ble.debug(text) } }
        }
        configuration.onOtherApp = { _ in
            DispatchQueue.main.async {
                ble.addLog(String(localized: "Mi Fitness почав синхронізацію з пристроєм"))
                Task { await ble.link?.yieldToOtherApp() }
            }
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
        guard await ble.subscribeBand() else { throw BandError.characteristicNotFound }
        return session
    }

    func faces(authKey: [UInt8]) async throws -> [WatchfaceInfo] {
        try await run(authKey: authKey) { try await $0.faces(authKey: authKey) }
    }

    /// Стан батареї й список застосунків .rpk (значки застосунків підвантажуються з диска одразу).
    func details(authKey: [UInt8]) async throws -> (info: BandInfo, apps: [RpkInfo]?) {
        let details = try await run(authKey: authKey) { try await $0.details(authKey: authKey) }
        if let apps = details.apps { await RpkIconCache.preload(apps.map(\.id)) }
        return details
    }

    /// Робить циферблат активним. nil — браслет підтвердив; список — підтвердження немає, ось що на браслеті насправді.
    func activateFace(id: String, authKey: [UInt8]) async throws -> [WatchfaceInfo]? {
        try await run(authKey: authKey) { try await $0.activate(id: id, authKey: authKey) }
    }

    /// Видаляє циферблат з браслета; повертає оновлений список.
    func deleteFace(id: String, authKey: [UInt8]) async throws -> [WatchfaceInfo] {
        try await run(authKey: authKey) { try await $0.delete(id: id, authKey: authKey) }
    }

    func rpkList(authKey: [UInt8]) async throws -> [RpkInfo] {
        let list = try await run(authKey: authKey) { try await $0.rpkList(authKey: authKey) }
        await RpkIconCache.preload(list.map(\.id))
        return list
    }

    func installRpk(_ file: RpkFile, update: Bool = false, authKey: [UInt8],
                    progress: (@Sendable (Int, Int) -> Void)? = nil) async throws -> [RpkInfo] {
        let list = try await run(authKey: authKey) {
            try await $0.installRpk(file, update: update, authKey: authKey, progress: progress)
        }
        await RpkIconCache.preload(list.map(\.id))
        return list
    }

    func deleteRpk(_ app: RpkInfo, authKey: [UInt8]) async throws -> [RpkInfo] {
        let list = try await run(authKey: authKey) { try await $0.deleteRpk(app, authKey: authKey) }
        RpkIconCache.remove(id: app.id)
        await RpkIconCache.preload(list.map(\.id))
        return list
    }

    /// Превʼю на браслеті (BandPreview внизу файла)
    func showPreview(_ jpeg: Data, key: String?, animation: String?, more: Bool, authKey: [UInt8]) async throws -> Bool {
        try await run(authKey: authKey) { try await $0.showPreview(jpeg, key: key, animation: animation, more: more, authKey: authKey) }
    }

    func showAnimation(_ gif: Data, key: String?, authKey: [UInt8]) async throws {
        try await run(authKey: authKey) { try await $0.showAnimation(gif, key: key, authKey: authKey) }
    }

    /// Перша команда Mi Fitness після автентифікації (2/92: 4.59.1 = 2)
    private static let commandAfterAuth: [UInt8] = [0x08, 0x02, 0x10, 0x5C, 0x22, 0x05, 0xDA, 0x03, 0x02, 0x08, 0x02]

    /// Спільна для всіх екранів довга сесія цього підключення.
    private static func link(_ ble: BLEManager) -> BandLink {
        if let link = ble.link { return link }
        var configuration = BandLink.Configuration()
        configuration.phoneInfo = phoneInfo()
        configuration.commandsAfterAuth = [commandAfterAuth]
        let link = BandLink(configuration: configuration, onSessionEnd: { @MainActor in
            ble.onData = nil
            ble.onDisconnect = nil
        }, makeSession: { @MainActor in try await makeSession(ble) })
        ble.link = link
        return link
    }

    /// Одна дія в спільній сесії. Закінчилася вже після згортання застосунку — сесію закриваємо:
    /// iOS зупинить застосунок, і браслет лишився б зайнятим для Mi Fitness.
    private func run<T>(authKey: [UInt8], _ body: (BandLink) async throws -> T) async throws -> T {
        guard ble.connectedID != nil else { throw BandError.notConnected }
        guard ble.hasBandCharacteristics else { throw BandError.characteristicNotFound }
        guard authKey.count == 16 else { throw BandError.invalidAuthKey }
        let link = Self.link(ble)
        do {
            let result = try await body(link)
            if UIApplication.shared.applicationState == .background { await link.close() }
            return result
        } catch {
            if UIApplication.shared.applicationState == .background { await link.close() }
            throw error
        }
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
            return String(localized: "Вже встановлено")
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

extension FaceInstaller {
    /// Розмір екрана браслета, чорне тло: менше даних, ніж у превʼю магазину
    nonisolated static func bandSized(_ image: UIImage) -> UIImage {
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        format.opaque = true
        let size = CGSize(width: 212, height: 520)
        return UIGraphicsImageRenderer(size: size, format: format).image { context in
            UIColor.black.setFill()
            context.fill(CGRect(origin: .zero, size: size))
            image.draw(in: CGRect(origin: .zero, size: size))
        }
    }
}

// MARK: - Превʼю на екрані браслета

/// Показує на браслеті циферблат, відкритий на Головній, у магазині чи в перегляді редактора.
/// Увімкнули в меню на Головній — на браслет ставиться наш міні-застосунок (Assets: BandPreviewApp), вимкнули — видаляється.
/// На браслеті завжди лише останній вибраний циферблат: новий вибір перериває передачу попереднього.
@MainActor
final class BandPreview: BandPreviewState {
    enum Work { case installing, removing }
    @Published private(set) var working: Work?

    private struct Target { let id: String; let image: UIImage; let keep: Bool; let animation: (@Sendable () -> Data?)? }
    private var target: Target?
    /// Циферблат, який треба показати, але не зараз: щойно встановили або перемкнули інший — його й видно на браслеті
    private var held = false
    /// Хвилина без дій: екран браслета погашено, поки не торкнуться телефона
    private var resting = false
    private var lastTouch = Date()
    private static let restAfter: TimeInterval = 60
    private lazy var touches = TouchWatcher { [weak self] in self?.touched() }
    /// Картинку якого циферблата браслет уже показав і з анімацією якого все вирішено (показано або не вийшло)
    private var sentID: String?
    private var movedID: String?
    /// Застосунок згорнули або зв'язок зник: до наступного підключення нічого не показуємо
    private var offline = false
    private var loop: Task<Void, Never>?
    private var hiding: Task<Void, Never>?
    private var keeping: Task<Void, Never>?
    private weak var ble: BLEManager?

    /// Браслети, на яких показ увімкнено, і ті, з яких застосунок треба прибрати при наступному підключенні
    private var devices: Set<String> { didSet { UserDefaults.standard.set(devices.sorted(), forKey: "bandPreviewDevices") } }
    private var leftovers: Set<String> { didSet { UserDefaults.standard.set(leftovers.sorted(), forKey: "bandPreviewLeftovers") } }
    private var device: String? { didSet { UserDefaults.standard.set(device, forKey: "bandPreviewDevice") } }

    override init() {
        let store = UserDefaults.standard
        devices = Set(store.stringArray(forKey: "bandPreviewDevices") ?? [])
        leftovers = Set(store.stringArray(forKey: "bandPreviewLeftovers") ?? [])
        device = store.string(forKey: "bandPreviewDevice")
        super.init()
        inEditor = store.object(forKey: "bandPreviewInEditor") as? Bool ?? true
        refresh()
    }

    /// Ключ Головної: той самий, з яким працюють циферблати й «Застосунки»
    private var authKey: () -> String = { "" }

    func attach(_ ble: BLEManager, authKey: @escaping () -> String) {
        self.ble = ble
        self.authKey = authKey
        RpkListCache.onStore = { [weak self] in self?.listRead($0, $1) }
    }

    private var key: [UInt8]? {
        guard let key = Hex.decode(authKey()), key.count == 16 else { return nil }
        return key
    }
    private var ready: Bool { ble?.connectedID != nil && ble?.servicesReady == true }

    private func refresh() {
        let on = device.map { devices.contains($0) } ?? false
        if on != enabled { enabled = on }
    }

    // MARK: Увімкнення

    override func setInEditor(_ on: Bool) {
        inEditor = on
        UserDefaults.standard.set(on, forKey: "bandPreviewInEditor")
    }

    /// Пункт меню на Головній. Повертає текст помилки; тоді все лишається як було.
    func setEnabled(_ on: Bool) async -> String? {
        guard working == nil, on != enabled else { return nil }
        if !on, !ready, let device {
            // браслета поруч немає: застосунок приберемо, коли підключиться
            turn(false, device)
            leftovers.insert(device)
            return nil
        }
        guard let ble, ready, let id = ble.connectedID.map({ String(describing: $0) }) else { return BandError.notConnected.localizedDescription }
        guard let key else { return String(localized: "Спершу додайте ключ пристрою") }
        working = on ? .installing : .removing
        defer { working = nil }
        do {
            if on { try await install(ble, key) } else { try await remove(ble, key) }
            turn(on, id)
            leftovers.remove(id)
            return nil
        } catch {
            ble.addLog(error.localizedDescription)
            return error.localizedDescription
        }
    }

    private func turn(_ on: Bool, _ id: String) {
        if on { devices.insert(id) } else { devices.remove(id) }
        setInEditor(on)
        refresh()
        if !enabled { forget() }
    }

    private func install(_ ble: BLEManager, _ key: [UInt8]) async throws {
        guard let data = NSDataAsset(name: "BandPreviewApp")?.data else { throw RpkError.invalidFile("no BandPreviewApp") }
        let file = try RpkFile(data: data), installer = FaceInstaller(ble: ble)
        var list = try await installer.rpkList(authKey: key)
        if let old = list.first(where: { $0.id == file.id }) {
            if let version = old.versionCode, version >= file.versionCode { return save(list, ble) }
            // стара версія: спершу прибираємо — так не важливо, чи прийме браслет оновлення поверх неї
            list = try await installer.deleteRpk(old, authKey: key)
        }
        do {
            list = try await installer.installRpk(file, authKey: key)
        } catch where !(error is RpkError) {
            // зв'язок міг обірватися, поки браслет реєстрував застосунок: дивимось, чи він там є
            guard let found = await confirm(file.id, ble, installer, key) else { throw error }
            list = found
        }
        RpkIconCache.store(id: file.id, png: file.icon)
        save(list, ble)
    }

    private func confirm(_ id: String, _ ble: BLEManager, _ installer: FaceInstaller, _ key: [UInt8]) async -> [RpkInfo]? {
        for _ in 0..<4 {
            try? await Task.sleep(nanoseconds: 4_000_000_000)
            if ble.connectedID == nil { ble.reconnectLast() }
            guard ready, let list = try? await installer.rpkList(authKey: key) else { continue }
            if list.contains(where: { $0.id == id }) { return list }
        }
        return nil
    }

    private func remove(_ ble: BLEManager, _ key: [UInt8]) async throws {
        await close()
        let installer = FaceInstaller(ble: ble)
        var list = try await installer.rpkList(authKey: key)
        if let app = list.first(where: { $0.id == BandFaceKit.BandPreview.appID }) {
            list = try await installer.deleteRpk(app, authKey: key)
        }
        save(list, ble)
    }

    private func save(_ list: [RpkInfo], _ ble: BLEManager) {
        RpkListCache.store(ble.connectedID.map { String(describing: $0) }, list)
    }

    /// Прочитано список застосунків браслета: пункт меню має відповідати тому, що там насправді
    private func listRead(_ id: String, _ list: [RpkInfo]) {
        guard working == nil else { return }
        let app = list.first { $0.id == BandFaceKit.BandPreview.appID }, present = app != nil
        if devices.contains(id), !present { turn(false, id) }   // видалили в «Застосунках» чи на браслеті
        if devices.contains(id), let version = app?.versionCode, let ble, let key,
           let file = NSDataAsset(name: "BandPreviewApp").flatMap({ try? RpkFile(data: $0.data) }), version < file.versionCode {
            // на браслеті старіша версія нашого застосунку: ставимо нову
            working = .installing
            Task {
                await close()
                do { try await install(ble, key) } catch { ble.addLog(error.localizedDescription) }
                working = nil
                start()
            }
            return
        }
        guard leftovers.contains(id) else { return }
        guard present, let ble, let key else { leftovers.remove(id); return }
        working = .removing
        Task {
            defer { working = nil }
            do { try await remove(ble, key); leftovers.remove(id) } catch { ble.addLog(error.localizedDescription) }
        }
    }

    // MARK: Показ

    override func show(_ id: String, image: UIImage, keep: Bool, animation: (@Sendable () -> Data?)? = nil) {
        guard enabled else { return }
        hiding?.cancel()
        held = false
        wake()
        if let target, target.id == id, sentID == id {
            // у магазині анімація може завантажитися пізніше за картинку
            guard target.animation == nil, animation != nil else { return }
            movedID = nil
        }
        let replacing = target?.id != id && loop != nil
        target = Target(id: id, image: image, keep: keep, animation: animation)
        if shown != id { shown = nil }
        if replacing, let link = ble?.link { Task { await link.cancelPreview() } }
        start()
    }

    /// Екран із циферблатом закрито. Наступний зазвичай відкривають одразу, тож застосунок на браслеті ще мить чекає
    override func hide(_ id: String) {
        guard target?.id == id else { return }
        target = nil
        hiding?.cancel()
        hiding = Task {
            try? await Task.sleep(nanoseconds: 1_500_000_000)
            guard !Task.isCancelled, target == nil else { return }
            await close()
        }
    }

    /// Перед встановленням чи перемиканням циферблата: на браслеті має бути видно його, а не превʼю
    func pause() async {
        held = true
        await close()
    }

    /// Браслет підключився: показати те, що відкрито на екрані
    func connected() {
        guard let id = ble?.connectedID else { return }
        offline = false
        device = String(describing: id)
        refresh()
        touches.attach()
        wake()
        start()
    }

    private func wake() { lastTouch = Date(); resting = false }

    /// Дотик до телефона: превʼю світиться ще хвилину, а погашене вмикається знову
    private func touched() {
        lastTouch = Date()
        guard resting else { return }
        resting = false
        Task {
            // дотик міг закрити екран із циферблатом: тоді вмикати вже нічого
            try? await Task.sleep(nanoseconds: 500_000_000)
            start()
        }
    }

    func disconnected() {
        offline = true
        sentID = nil
        movedID = nil
        shown = nil
        keeping?.cancel()
    }

    private func forget() {
        target = nil
        hiding?.cancel()
        Task { await close() }
    }

    private func close() async {
        keeping?.cancel()
        sentID = nil
        movedID = nil
        shown = nil
        guard let link = ble?.link, let key else { return }
        await link.closePreview(authKey: key)
    }

    private func start() {
        guard loop == nil else { return }
        loop = Task { await run() }
    }

    /// Спершу картинка, а якщо циферблат анімований — далі його анімація
    private func run() async {
        defer { loop = nil }
        while let t = target, t.id != sentID || (t.animation != nil && t.id != movedID),
              !held, !resting, !offline, working == nil, enabled, ready, let ble, let key {
            let moving = t.id == sentID
            do {
                if moving { try await animate(t, ble, key) } else { try await picture(t, ble, key) }
            } catch BandLink.LinkError.superseded {
                // перервала дія користувача: вона йде першою
                try? await Task.sleep(nanoseconds: 200_000_000)
            } catch BandFaceKit.BandPreview.Failure.notInstalled {
                if working == nil, let device { turn(false, device) }
                return
            } catch {
                ble.debug("preview: \(error)")
                guard target?.id == t.id else { continue }   // уже вибрали інший — показуємо його
                guard moving else { return }                 // не вийшло — чекаємо наступного циферблата
                await noAnimation(t, ble)                    // лишаємо картинку
            }
        }
    }

    private func picture(_ t: Target, _ ble: BLEManager, _ key: [UInt8]) async throws {
        guard let picture = await PreviewFiles.jpeg(t.image, id: t.id, keep: t.keep) else { target = nil; return }
        var saved: (data: Data, key: String?)?
        if t.animation != nil, t.keep { saved = await PreviewFiles.savedAnimation(id: t.id) }
        guard target?.id == t.id, !held, !offline else { return }
        let moved = try await FaceInstaller(ble: ble).showPreview(picture.data, key: picture.key, animation: saved?.key,
                                                                  more: t.animation != nil, authKey: key)
        guard target?.id == t.id, !held, !offline else { return }
        sentID = t.id
        if moved { movedID = t.id }
        shown = t.id
        keepAlive()
    }

    private func animate(_ t: Target, _ ble: BLEManager, _ key: [UInt8]) async throws {
        guard let make = t.animation, let gif = await PreviewFiles.animation(id: t.id, keep: t.keep, make) else {
            return await noAnimation(t, ble)
        }
        guard target?.id == t.id, !held, !offline else { return }
        let start = Date()
        try await FaceInstaller(ble: ble).showAnimation(gif.data, key: gif.key, authKey: key)
        ble.debug(String(format: "preview: GIF %d KB, %.1f s", gif.data.count / 1024, Date().timeIntervalSince(start)))
        guard target?.id == t.id, !held, !offline else { return }
        movedID = t.id
        keepAlive()
    }

    private func noAnimation(_ t: Target, _ ble: BLEManager) async {
        guard target?.id == t.id else { return }
        movedID = t.id
        await ble.link?.skipAnimation()
    }

    /// Застосунок на браслеті закривається після 11 с тиші: поки циферблат відкрито на телефоні, нагадуємо про себе.
    /// За хвилину без дотиків до телефона гасимо, щоб не витрачати заряд браслета
    private func keepAlive() {
        keeping?.cancel()
        keeping = Task {
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 3_000_000_000)
                guard !Task.isCancelled, let link = ble?.link, let key else { return }
                if Date().timeIntervalSince(lastTouch) >= Self.restAfter {
                    resting = true
                    Task { await close() }
                    return
                }
                guard await link.keepPreview(authKey: key) else {
                    if !Task.isCancelled { shown = nil; sentID = nil; movedID = nil }
                    return
                }
            }
        }
    }
}

/// Помічає дотики до вікна застосунку, нічого в них не змінюючи: сам жест ніколи не спрацьовує
@MainActor
private final class TouchWatcher: NSObject, UIGestureRecognizerDelegate {
    private let onTouch: () -> Void
    private weak var window: UIWindow?
    init(_ onTouch: @escaping () -> Void) { self.onTouch = onTouch }

    func attach() {
        let windows = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.flatMap(\.windows)
        guard let now = windows.first(where: \.isKeyWindow) ?? windows.first, now !== window else { return }
        window = now
        let tap = UITapGestureRecognizer()
        tap.cancelsTouchesInView = false
        tap.delegate = self
        now.addGestureRecognizer(tap)
    }

    func gestureRecognizer(_ gestureRecognizer: UIGestureRecognizer, shouldReceive touch: UITouch) -> Bool {
        onTouch()
        return false
    }
}

/// Готові до передачі превʼю розміру екрана браслета: JPEG і GIF. Останні 40 тих і інших лежать на диску.
enum PreviewFiles {
    static let limit = 40
    private static let folder: URL? = {
        guard let url = FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask).first?
            .appendingPathComponent("BandPreviews", isDirectory: true) else { return nil }
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }()

    /// `key` — ім'я картинки на браслеті: з її вмісту, тож оновлений циферблат завжди передається заново
    static func jpeg(_ image: UIImage, id: String, keep: Bool) async -> (data: Data, key: String?)? {
        await Task.detached(priority: .userInitiated) { () -> (data: Data, key: String?)? in
            guard keep else { return render(image).map { ($0, nil) } }
            let file = folder?.appendingPathComponent(name(Data(id.utf8)) + ".jpg")
            if let file, let data = try? Data(contentsOf: file) {
                try? FileManager.default.setAttributes([.modificationDate: Date()], ofItemAtPath: file.path)
                return (data, name(data))
            }
            guard let data = render(image) else { return nil }
            if let file { try? data.write(to: file, options: .atomic); prune() }
            return (data, name(data))
        }.value
    }

    /// Анімація з диска; nil — ще не робили
    static func savedAnimation(id: String) async -> (data: Data, key: String?)? {
        await Task.detached(priority: .userInitiated) { () -> (data: Data, key: String?)? in
            guard let file = animationFile(id), let data = try? Data(contentsOf: file) else { return nil }
            try? FileManager.default.setAttributes([.modificationDate: Date()], ofItemAtPath: file.path)
            return (data, name(data) + ".gif")
        }.value
    }

    static func animation(id: String, keep: Bool, _ make: @escaping @Sendable () -> Data?) async -> (data: Data, key: String?)? {
        if keep, let saved = await savedAnimation(id: id) { return saved }
        return await Task.detached(priority: .userInitiated) { () -> (data: Data, key: String?)? in
            guard let data = make() else { return nil }
            guard keep else { return (data, nil) }
            if let file = animationFile(id) { try? data.write(to: file, options: .atomic); prune() }
            return (data, name(data) + ".gif")
        }.value
    }

    private static func animationFile(_ id: String) -> URL? { folder?.appendingPathComponent(name(Data(id.utf8)) + ".gif") }

    private static func render(_ image: UIImage) -> Data? {
        FaceInstaller.bandSized(image).jpegData(compressionQuality: 0.45)
    }

    static func name(_ data: Data) -> String {
        Insecure.MD5.hash(data: data).prefix(8).map { String(format: "%02x", $0) }.joined()
    }

    /// Зайві — ті, які найдовше не показували
    private static func prune() {
        guard let folder, let all = try? FileManager.default.contentsOfDirectory(
            at: folder, includingPropertiesForKeys: [.contentModificationDateKey]) else { return }
        func date(_ url: URL) -> Date { (try? url.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate ?? .distantPast }
        for kind in ["jpg", "gif"] {
            for url in all.filter({ $0.pathExtension == kind }).map({ ($0, date($0)) }).sorted(by: { $0.1 > $1.1 }).dropFirst(limit).map(\.0) {
                try? FileManager.default.removeItem(at: url)
            }
        }
    }
}
