import Foundation
import HealthKit
import BandFaceKit

/// Запис в Apple Health: SpO2, кроки й пульс. Лише запис: дублікати відсікає сама система за
/// `HKMetadataKeySyncIdentifier` (хвилина вимірювання), читати дані Health не потрібно.
struct HealthSpO2Writer {
    private let store = HKHealthStore()
    private let spo2Type = HKQuantityType(.oxygenSaturation)
    private let stepsType = HKQuantityType(.stepCount)
    private let heartType = HKQuantityType(.heartRate)
    private let hrvType = HKQuantityType(.heartRateVariabilitySDNN)
    private let restingType = HKQuantityType(.restingHeartRate)
    private let distanceType = HKQuantityType(.distanceWalkingRunning)
    private let energyType = HKQuantityType(.activeEnergyBurned)

    var isAvailable: Bool { HKHealthStore.isHealthDataAvailable() }

    /// Стан дозволу на запис SpO2 (обов'язковий; кроки й пульс — за згодою користувача).
    var canWrite: Bool { store.authorizationStatus(for: spo2Type) == .sharingAuthorized }

    func requestAccess() async throws {
        try await store.requestAuthorization(toShare: [spo2Type, stepsType, heartType, hrvType, restingType, distanceType, energyType], read: [])
    }

    /// Пульс спокою за добу зі звіту. Звіт перезаписується браслетом протягом доби, тож версія = поточний час:
    /// новіше значення замінює попереднє.
    func writeRestingHeartRate(_ bpm: Int, dayStart: UInt32) async -> Bool {
        let start = Date(timeIntervalSince1970: TimeInterval(dayStart))
        let end = min(Date(), start.addingTimeInterval(86_400))
        let sample = HKQuantitySample(
            type: restingType,
            quantity: HKQuantity(unit: HKUnit.count().unitDivided(by: .minute()), doubleValue: Double(bpm)),
            start: start, end: max(end, start),
            metadata: [HKMetadataKeySyncIdentifier: "bandface.restinghr.\(dayStart / 60)",
                       HKMetadataKeySyncVersion: Int(Date().timeIntervalSince1970)])
        return (try? await store.save(sample)) != nil
    }

    struct Written {
        var spo2 = 0
        var steps = 0
        var heartRate = 0
        var hrv = 0
        var distance = 0
        var energy = 0
    }

    /// Записує вимірювання з файла. SpO2 обов'язковий (помилка — наверх); кроки й пульс записуються, якщо дозволено.
    func write(_ file: SpO2File) async throws -> Written {
        var written = Written()
        let spo2 = file.samples.map { s -> HKQuantitySample in
            let date = Date(timeIntervalSince1970: TimeInterval(s.time))
            return HKQuantitySample(
                type: spo2Type,
                quantity: HKQuantity(unit: .percent(), doubleValue: Double(s.percent) / 100),
                start: date, end: date,
                metadata: [
                    HKMetadataKeySyncIdentifier: "bandface.spo2." + file.dedupeKey(s),
                    // разове вимірювання (точний час) замінює запис тієї ж хвилини з поминутного файла
                    HKMetadataKeySyncVersion: file.isManual ? 2 : 1,
                ])
        }
        if !spo2.isEmpty { try await store.save(spo2); written.spo2 = spo2.count }

        // Файли перекриваються на одну хвилину; пізніший файл (більший час у ID) має новіше значення, тож версія = час ID
        // Разові вимірювання мають точний час і замінюють запис тієї ж хвилини з поминутного файла: версія = «зараз»
        let version = file.isManual ? Int(Date().timeIntervalSince1970) : Int(file.id.timestamp)
        let steps = file.minutes.filter { $0.steps > 0 }.map { m -> HKQuantitySample in
            let start = Date(timeIntervalSince1970: TimeInterval(m.time))
            return HKQuantitySample(
                type: stepsType,
                quantity: HKQuantity(unit: .count(), doubleValue: Double(m.steps)),
                start: start, end: start.addingTimeInterval(60),
                metadata: [HKMetadataKeySyncIdentifier: "bandface.steps.\(m.time / 60)", HKMetadataKeySyncVersion: version])
        }
        if !steps.isEmpty, (try? await store.save(steps)) != nil { written.steps = steps.count }

        let rate = file.minutes.compactMap { m -> HKQuantitySample? in
            guard let bpm = m.heartRate else { return nil }
            let date = Date(timeIntervalSince1970: TimeInterval(m.time))
            return HKQuantitySample(
                type: heartType,
                quantity: HKQuantity(unit: HKUnit.count().unitDivided(by: .minute()), doubleValue: Double(bpm)),
                start: date, end: date,
                metadata: [HKMetadataKeySyncIdentifier: "bandface.hr.\(m.time / 60)", HKMetadataKeySyncVersion: version])
        }
        if !rate.isEmpty, (try? await store.save(rate)) != nil { written.heartRate = rate.count }

        // HRV браслета (1…100, мс), миттєві значення
        let hrv = file.minutes.compactMap { m -> HKQuantitySample? in
            guard let ms = m.hrv else { return nil }
            let date = Date(timeIntervalSince1970: TimeInterval(m.time))
            return HKQuantitySample(
                type: hrvType,
                quantity: HKQuantity(unit: .secondUnit(with: .milli), doubleValue: Double(ms)),
                start: date, end: date,
                metadata: [HKMetadataKeySyncIdentifier: "bandface.hrv.\(m.time / 60)", HKMetadataKeySyncVersion: version])
        }
        if !hrv.isEmpty, (try? await store.save(hrv)) != nil { written.hrv = hrv.count }

        // Дистанція (м) і активні калорії (ккал) за хвилину: одиниці припущені, тест звіряє суму зі звітом за день
        func interval(_ type: HKQuantityType, _ unit: HKUnit, _ key: String, _ m: MinuteRecord, _ value: Int) -> HKQuantitySample {
            let start = Date(timeIntervalSince1970: TimeInterval(m.time))
            return HKQuantitySample(
                type: type, quantity: HKQuantity(unit: unit, doubleValue: Double(value)),
                start: start, end: start.addingTimeInterval(60),
                metadata: [HKMetadataKeySyncIdentifier: "bandface.\(key).\(m.time / 60)", HKMetadataKeySyncVersion: version])
        }
        let distance = file.minutes.filter { $0.distance > 0 }.map { interval(distanceType, .meter(), "dist", $0, $0.distance) }
        if !distance.isEmpty, (try? await store.save(distance)) != nil { written.distance = distance.count }
        let energy = file.minutes.filter { $0.calories > 0 }.map { interval(energyType, .kilocalorie(), "kcal", $0, $0.calories) }
        if !energy.isEmpty, (try? await store.save(energy)) != nil { written.energy = energy.count }
        return written
    }
}

/// Сирі файли здоров'я з браслета (розшифровані, разом із Data ID) — на телефоні, до будь-якого розбору й підтвердження.
/// Підтвердження (8,5) стирає файл на браслеті, тож копія потрібна, щоб потім розібрати кроки, пульс, стрес і сон.
/// Видно в застосунку «Файли» → На iPhone → BandFace → HealthRaw.
enum HealthRawArchive {
    static var directory: URL {
        FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0].appendingPathComponent("HealthRaw")
    }

    static func save(_ file: [UInt8], id: FitnessDataID) {
        let fm = FileManager.default
        try? fm.createDirectory(at: directory, withIntermediateDirectories: true)
        let name = id.hex.replacingOccurrences(of: " ", with: "") + ".bin"
        try? Data(file).write(to: directory.appendingPathComponent(name), options: .atomic)
    }
}

/// Збирає сегменти файлу MASS з потоку бібліотеки (колбек приходить не з головного потоку).
final class MassCollector: @unchecked Sendable {
    private let lock = NSLock()
    private var assembler = MassAssembler()
    private var rawParts: [[UInt8]] = []
    private var failure: MassAssembler.Failure?

    func reset() {
        lock.withLock { assembler = MassAssembler(); rawParts = []; failure = nil }
    }

    func add(_ part: [UInt8]) {
        lock.withLock {
            rawParts.append(part)
            do { try assembler.add(part) } catch let error as MassAssembler.Failure { failure = error } catch {}
        }
    }

    var isComplete: Bool { lock.withLock { assembler.isComplete } }
    var partCount: Int { lock.withLock { rawParts.count } }
    var rawHex: String { lock.withLock { rawParts.flatMap { $0 }.hexString } }
    func finish() throws -> [UInt8] {
        try lock.withLock {
            if let failure { throw failure }
            return try assembler.finish()
        }
    }
}

/// Результат одного ID під час синхронізації.
enum SpO2FileOutcome {
    case saved(count: Int, values: [Int], latest: UInt32?)
    case notSaved(String)
    /// Файл розібрано, але час записів не встановлено: у Health не пишемо.
    case unverified(String)
}

/// Вимірювання, які застосунок бачить на браслеті (для показу на сторінці SpO2).
struct FoundMeasurement: Identifiable, Equatable {
    enum Status: Equatable {
        case waiting
        case saved(values: [Int])
        case skipped(String)
        case failed(String)
    }
    let id: String
    var date: Date
    let isManual: Bool
    var status: Status
}

/// Налаштування SpO2 на браслеті й синхронізація вимірювань у Apple Health.
/// Одна операція — одна сесія з браслетом (як у FaceInstaller).
@MainActor
final class SpO2Sync: ObservableObject {
    enum Phase: Equatable {
        case idle
        case working(String)
    }

    @Published private(set) var phase: Phase = .idle
    @Published private(set) var settings: SpO2Settings?
    @Published private(set) var progress: (done: Int, total: Int)?
    @Published private(set) var lastError: String?
    /// Що браслет віддав під час останньої синхронізації
    @Published private(set) var found: [FoundMeasurement] = []
    @Published private(set) var healthAllowed = false
    @Published private(set) var lastSync: Date?
    @Published private(set) var lastCount = 0
    var isBusy: Bool { phase != .idle }

    private let ble: BLEManager
    private let health = HealthSpO2Writer()

    init(ble: BLEManager) {
        self.ble = ble
        healthAllowed = health.canWrite
        let t = UserDefaults.standard.double(forKey: "spo2LastSync")
        lastSync = t > 0 ? Date(timeIntervalSince1970: t) : nil
        lastCount = UserDefaults.standard.integer(forKey: "spo2LastCount")
    }

    // MARK: - Налаштування на браслеті

    func loadSettings(authKey: [UInt8]) async {
        await perform(String(localized: "Читання налаштувань…")) {
            self.settings = try await self.withSession(authKey) { session in
                try await session.readSpO2Settings()
            }
        }
    }

    /// Читає конфіг, змінює одне поле, пише весь конфіг і перечитує: показуємо те, що справді стоїть на браслеті.
    func change(_ change: SpO2Settings.Change, authKey: [UInt8]) async {
        await perform(String(localized: "Запис налаштувань…")) {
            self.settings = try await self.withSession(authKey) { session in
                try await session.changeSpO2(change)
            }
        }
    }

    // MARK: - Синхронізація

    func sync(authKey: [UInt8]) async {
        await perform(String(localized: "Синхронізація…")) {
            guard self.health.isAvailable else { throw SpO2Failure.healthUnavailable }
            try await self.health.requestAccess()
            self.healthAllowed = self.health.canWrite
            guard self.healthAllowed else { throw SpO2Failure.healthDenied }

            let collector = MassCollector()
            let saved = try await self.withSession(authKey, collector: collector) { session in
                try await self.syncFiles(session: session, collector: collector)
            }
            self.lastCount = saved
            self.lastSync = Date()
            UserDefaults.standard.set(saved, forKey: "spo2LastCount")
            UserDefaults.standard.set(Date().timeIntervalSince1970, forKey: "spo2LastSync")
        }
    }

    private func syncFiles(session: BandSession, collector: MassCollector) async throws -> Int {
        let everything = try await session.listAllDataIDs()
        // За журналом реального браслета вимірювання приходять як поминутні записи (dailyType 0), тож качаємо їх теж
        let all = everything.filter(\.carriesSpO2)
        let sleep = everything.filter(\.isSleep)
        let ids = all
        ble.addLog("SpO2: усі ID на браслеті: \(everything.count) (SpO2: \(all.count), сон: \(sleep.count), інше: \(everything.count - all.count - sleep.count))")
        for id in everything where !id.carriesSpO2 {
            ble.addLog("SpO2: ID \(id.hex) час=\(id.timestamp) версія=\(id.version) тип=\(id.dailyType) файл=\(id.fileType)\(id.isSleep ? " (сон)" : "")")
        }
        found = all.map { id in
            FoundMeasurement(
                id: id.hex, date: Date(timeIntervalSince1970: TimeInterval(id.timestamp)), isManual: id.isManualMeasure,
                status: .waiting)
        }
        for id in all {
            ble.addLog("SpO2: ID \(id.hex) час=\(id.timestamp) версія=\(id.version) тип=\(id.dailyType) файл=\(id.fileType)")
        }
        progress = (0, ids.count)
        var saved = 0
        var verifiedConfirm = false
        for (index, id) in ids.enumerated() {
            let outcome = await fetchAndStore(id, session: session, collector: collector)
            switch outcome {
            case .saved(let n, let values, let latest):
                // файли без SpO2 (пульс, кроки) у списку не показуємо
                if values.isEmpty { found.removeAll { $0.id == id.hex } } else { setStatus(id, .saved(values: values)) }
                // файл разових вимірювань — за добу (час у ID — початок доби); показуємо час останнього вимірювання
                if let latest, let i = found.firstIndex(where: { $0.id == id.hex }) {
                    found[i].date = Date(timeIntervalSince1970: TimeInterval(latest))
                }
                saved += n
                // (8,5) лише після розбору й запису в Health, лише для цього ID
                _ = try? await session.command(FitnessCommands.confirm(id), timeout: .seconds(5))
                ble.addLog("SpO2: \(id.hex) підтверджено (записано \(n))")
                verifiedConfirm = true
            case .unverified(let values):
                setStatus(id, .skipped(values.isEmpty ? String(localized: "SpO2 не знайдено") : values + " %"))
                ble.addLog("SpO2: \(id.hex) не записано в Health: час записів не встановлено")
            case .notSaved(let reason):
                setStatus(id, .failed(reason))
                ble.addLog("SpO2: \(id.hex) не підтверджено — \(reason)")
            }
            progress = (index + 1, ids.count)
        }
        // Сон і невідомі типи: зберігаємо сирі файли (HealthRaw), у Health не пишемо й браслету не підтверджуємо;
        // сон ще й у журнал (останні 3) для розбору фаз
        let other = everything.filter { !$0.carriesSpO2 && !$0.isSleep }
        for id in sleep + other.suffix(10) {
            let result = await download(id, session: session, collector: collector)
            if let file = result.file, id.isDailyReport, let report = try? DailyReport(file: file) {
                // Звіт за день: пульс спокою в Health; сам звіт браслету не підтверджуємо
                let pairs = report.values.sorted { $0.key < $1.key }.map { "\($0.key)=\($0.value)" }
                var line = "SpO2: звіт за день \(id.hex): " + pairs.joined(separator: " ")
                if let bpm = report.restingHeartRate {
                    let ok = await health.writeRestingHeartRate(bpm, dayStart: report.dayStart)
                    line += "; пульс спокою \(bpm) \(ok ? "записано" : "не записано")"
                }
                ble.addLog(line)
            }
            if let file = result.file, id.isSleep, sleep.suffix(3).contains(id) {
                ble.addLog("SpO2: сон \(id.hex) час=\(id.timestamp) файл (\(file.count) байтів): \(file.hexString)")
            }
        }
        if verifiedConfirm {
            // Після підтвердження дивимось, чи браслет і далі віддає ці ID
            let after = (try? await session.listSpO2DataIDs()) ?? []
            let still = ids.filter { after.contains($0) }.count
            ble.addLog("SpO2: після підтвердження браслет віддав знову \(still) з \(ids.count) ID")
        }
        return saved
    }

    private func setStatus(_ id: FitnessDataID, _ status: FoundMeasurement.Status) {
        if let i = found.firstIndex(where: { $0.id == id.hex }) { found[i].status = status }
    }

    /// Завантажує файл за ID: (файл, nil) або (nil, причина). Збої пише в журнал разом із сирими даними.
    private func download(_ id: FitnessDataID, session: BandSession, collector: MassCollector) async -> (file: [UInt8]?, failure: String?) {
        collector.reset()
        // Відповідь (8,4) може й не прийти окремою командою: файл іде каналом MASS. Її не чекаємо,
        // а стежимо за сегментами: виходимо, щойно файл зібрано або сегменти перестали надходити
        Task { _ = try? await session.command(FitnessCommands.requestOne(id), timeout: .seconds(5)) }
        let start = ContinuousClock.now
        var lastCount = 0
        var lastChange = start
        while !collector.isComplete {
            try? await Task.sleep(for: .milliseconds(100))
            let now = ContinuousClock.now
            let count = collector.partCount
            if count != lastCount { lastCount = count; lastChange = now }
            // перший сегмент — до 6 с, пауза між сегментами — до 3 с, увесь файл — до 20 с
            if now - lastChange > .seconds(count == 0 ? 6 : 3) || now - start > .seconds(20) { break }
        }
        guard collector.isComplete else {
            ble.addLog("SpO2: файл \(id.hex) не отримано (сегментів: \(collector.partCount)); сирі дані: \(collector.rawHex)")
            return (nil, String(localized: "файл не отримано"))
        }
        do {
            let file = try collector.finish()
            HealthRawArchive.save(file, id: id)
            return (file, nil)
        } catch {
            ble.addLog("SpO2: файл \(id.hex): \(error); сирі дані: \(collector.rawHex)")
            return (nil, String(localized: "файл пошкоджено"))
        }
    }

    private func fetchAndStore(_ id: FitnessDataID, session: BandSession, collector: MassCollector) async -> SpO2FileOutcome {
        let result = await download(id, session: session, collector: collector)
        guard let file = result.file else { return .notSaved(result.failure ?? "") }
        do {
            let parsed = try SpO2FileParser.parse(file)
            guard parsed.timesVerified else {
                // Час поминутних записів не встановлено: у Health не пишемо, браслету не підтверджуємо,
                // але значення показуємо й пишемо файл у журнал, щоб встановити, як рахується час
                let values = parsed.samples.map { String($0.percent) }.joined(separator: ", ")
                ble.addLog("SpO2: \(id.hex): час записів не встановлено, значення: [\(values)], файл: \(file.hexString)")
                return .unverified(values)
            }
            let written = try await health.write(parsed)
            ble.addLog("SpO2: \(id.hex) записано в Health: SpO2 \(written.spo2), кроків (хвилин) \(written.steps), пульсу \(written.heartRate), HRV \(written.hrv), дистанції \(written.distance), калорій \(written.energy)")
            return .saved(count: written.spo2, values: parsed.samples.map(\.percent), latest: parsed.samples.map(\.time).max())
        } catch {
            ble.addLog("SpO2: файл \(id.hex) не розібрано: \(error); файл: \(file.hexString)")
            return .notSaved(String(localized: "файл не розібрано"))
        }
    }

    // MARK: - Сесія

    private func perform(_ title: String, _ body: @escaping () async throws -> Void) async {
        guard !isBusy else { return }
        phase = .working(title)
        lastError = nil
        progress = nil
        defer { phase = .idle; progress = nil }
        do { try await body() } catch {
            lastError = Self.describe(error)
            ble.addLog("SpO2: \(lastError ?? "")")
        }
    }

    private static func describe(_ error: Error) -> String {
        switch error {
        case SpO2Failure.healthUnavailable: return String(localized: "Apple Health недоступне на цьому пристрої")
        case SpO2Failure.healthDenied: return String(localized: "Немає дозволу на запис у Apple Health")
        case BandError.timeout: return String(localized: "Пристрій не відповів")
        case BandError.notConnected: return String(localized: "Пристрій не підключено")
        case let e as SpO2Settings.ChangeError:
            switch e {
            case .allDayNotSupported: return String(localized: "Пристрій не підтримує цілодобовий режим")
            default: return String(localized: "Недопустиме значення")
            }
        default: return error.localizedDescription
        }
    }

    private func withSession<T>(_ authKey: [UInt8], collector: MassCollector? = nil,
                                _ body: (BandSession) async throws -> T) async throws -> T {
        guard ble.connectedID != nil else { throw BandError.notConnected }
        guard ble.hasBandCharacteristics else { throw BandError.characteristicNotFound }
        guard authKey.count == 16 else { throw BandError.invalidAuthKey }
        let ble = self.ble
        var configuration = BandSession.Configuration()
        // Усі вхідні кадри каналів, відмінних від команд, і команди (8,*) та (22,*) — у журнал сирими
        configuration.log = { text in
            if text.contains("channel") || text.contains("cmd 22/") || text.contains("cmd 8/") {
                DispatchQueue.main.async { ble.addLog(text) }
            }
        }
        configuration.onFilePart = { part in collector?.add(part) }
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
        defer { ble.onData = nil; ble.onDisconnect = nil }
        guard await ble.subscribeBand() else { throw BandError.characteristicNotFound }

        try await session.open()
        do {
            try await session.authenticate(authKey: authKey, phoneInfo: Self.phoneInfo())
            // Перша команда після автентифікації — як у Mi Fitness (див. FaceInstaller)
            _ = try? await session.command(Self.commandAfterAuth, timeout: .seconds(3))
            try await Task.sleep(for: .milliseconds(500))
            let result = try await body(session)
            await session.close()
            return result
        } catch {
            await session.close()
            throw error
        }
    }
}

extension SpO2Sync {
    /// 2/92: 4.59.1 = 2, як у FaceInstaller
    fileprivate static let commandAfterAuth: [UInt8] = [0x08, 0x02, 0x10, 0x5C, 0x22, 0x05, 0xDA, 0x03, 0x02, 0x08, 0x02]

    /// Дані про телефон як у Mi Fitness (див. FaceInstaller)
    fileprivate static func phoneInfo() -> [UInt8] {
        var w = ProtoWriter()
        w.varint(1, UInt64(1))
        w.float(2, 27.2)
        w.string(3, "Unknown")
        w.varint(4, UInt64(25_183_776))
        w.string(5, Locale.current.region?.identifier ?? "UA")
        return w.output
    }
}

enum SpO2Failure: Error {
    case healthUnavailable
    case healthDenied
}
