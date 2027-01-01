import Foundation
import CoreBluetooth
import UIKit
import BandFaceKit

struct FoundBand: Identifiable, Hashable {
    let id: UUID
    let name: String
    var rssi: Int
}

/// Bluetooth-шар: пошук, підключення, виявлення сервісів, черга запису з керуванням потоком.
/// Протокол браслета — у бібліотеці BandFaceKit; цей клас для неї транспорт (BandTransport).
final class BLEManager: NSObject, ObservableObject {
    @Published var state: CBManagerState = .unknown
    @Published var devices: [FoundBand] = []
    @Published var isScanning = false
    @Published var connectedID: UUID?
    @Published var connectedName: String?
    @Published var servicesReady = false
    /// Іде підключення до запам'ятованого браслета
    @Published var isConnecting = false
    @Published var connectingName: String?
    /// Ім'я пристрою, з яким працюємо: фіксується на старті підключення й не змінюється до відключення (одне джерело для підпису в інтерфейсі)
    @Published private(set) var linkName: String?
    /// Іде перепідключення (`reconnect()`): між відключенням і новим підключенням інтерфейс не показує пошук
    @Published private(set) var isReconnecting = false
    /// Браслет відпущено не за командою користувача (згортання, `reconnect()`) — застосунок підключиться знову сам.
    /// Ставиться в момент відпускання, знімається на початку наступного `reconnectLast()` (чи підключення почалось, чи ні):
    /// між цими подіями інтерфейс показує «Підключення…», а не застарілий «підключено» чи пошук.
    @Published private(set) var reconnectPending = false
    /// Журнал лежить в окремому об'єкті: нові рядки не перемальовують увесь застосунок.
    let logStore = BandLog()

    private var central: CBCentralManager!
    private var peripherals: [UUID: CBPeripheral] = [:]
    private var active: CBPeripheral?
    private(set) var characteristics: [CBUUID: CBCharacteristic] = [:]
    private var pendingServiceDiscovery = 0
    private let lastDeviceKey = "lastDeviceID"
    private let lastNameKey = "lastDeviceName"
    /// Користувач сам натиснув «Відключити» — до наступного запуску автоматично не підключаємося
    @Published private(set) var userDisconnected = false

    /// Вхідні дані зі сповіщень (викликається на головному потоці).
    var onData: ((CBUUID, Data) -> Void)?
    /// Викликається при розриві з'єднання.
    var onDisconnect: (() -> Void)?

    /// Довга сесія протоколу, спільна для всіх екранів (створює `FaceInstaller`)
    var link: BandLink?
    /// Відпускаємо браслет самі (згортання): повернулися в застосунок до розриву — підключаємося знову
    private var releasing = false

    // MARK: - Черга запису

    private struct PendingWrite {
        let characteristic: CBCharacteristic
        let data: Data
        var offset = 0
        /// true — дані передано стеку Bluetooth, false — з'єднання розірвалося раніше.
        let completion: ((Bool) -> Void)?
    }

    private var writeQueue: [PendingWrite] = []
    private var notifyCompletions: [CBUUID: (Bool) -> Void] = [:]

    override init() {
        super.init()
        central = CBCentralManager(delegate: self, queue: .main)
    }

    func addLog(_ text: String) {
        logStore.append(text)
    }

    /// Технічний запис — лише коли увімкнено «Режим розробника».
    /// Текст обчислюється тільки тоді, коли він справді потрібен.
    func debug(_ text: @autoclosure () -> String) {
        if UserDefaults.standard.bool(forKey: "verboseLog") {
            addLog(Self.timeFormatter.string(from: Date()) + " " + text())
        }
    }

    /// Час у детальному журналі — щоб бачити, скільки триває кожен етап.
    private static let timeFormatter: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "HH:mm:ss.SSS"
        return f
    }()

    // MARK: - Єдиний стан підключення (для інтерфейсу; похідні від полів вище, логіку підключення не змінюють)

    /// Підключено й сервіси готові
    var isLinked: Bool { connectedID != nil && servicesReady && !reconnectPending }

    /// Підключення триває або ось-ось почнеться: з'єднання, виявлення сервісів, перепідключення,
    /// а також поки Bluetooth ще вмикається, коли є запам'ятований браслет, до якого застосунок підключиться сам.
    var isLinking: Bool {
        if reconnectPending && !userDisconnected { return true }
        if isConnecting { return true }
        if connectedID != nil { return !servicesReady }
        guard !userDisconnected, UserDefaults.standard.string(forKey: lastDeviceKey) != nil else { return false }
        return isReconnecting || state == .unknown || state == .resetting
    }

    /// Підпис для рядка підключення: ім'я з початку підключення, а до нього — ім'я останнього браслета
    var linkTitle: String? { linkName ?? UserDefaults.standard.string(forKey: lastNameKey) }

    // MARK: - Пошук і підключення

    func startScan() {
        guard central.state == .poweredOn else {
            addLog(String(localized: "Bluetooth вимкнено або недоступний"))
            return
        }
        devices.removeAll()
        peripherals.removeAll()
        // Пристрої, вже підключені до iPhone іншим застосунком (напр. Mi Fitness), не рекламуються
        for p in central.retrieveConnectedPeripherals(withServices: [BandGATT.service]) {
            peripherals[p.identifier] = p
            devices.append(FoundBand(id: p.identifier, name: (p.name ?? "?") + " " + String(localized: "(вже підключений до iPhone)"), rssi: 0))
            debug("Уже підключений до системи: \(p.name ?? "?")")
        }
        isScanning = true
        central.scanForPeripherals(withServices: nil, options: [CBCentralManagerScanOptionAllowDuplicatesKey: false])
        addLog(String(localized: "Пошук пристроїв…"))
    }

    func stopScan() {
        central.stopScan()
        isScanning = false
    }

    /// Те саме, що перша частина `startScan()`: браслет, уже підключений до iPhone іншим застосунком (Mi Fitness),
    /// з підписом «(вже підключений до iPhone)». Викликається після «Відключити», щоб це вікно з'являлося одразу, без пошуку.
    private func listSystemConnected() {
        for p in central.retrieveConnectedPeripherals(withServices: [BandGATT.service]) {
            peripherals[p.identifier] = p
            let item = FoundBand(id: p.identifier, name: (p.name ?? "?") + " " + String(localized: "(вже підключений до iPhone)"), rssi: 0)
            if let i = devices.firstIndex(where: { $0.id == item.id }) { devices[i] = item } else { devices.append(item) }
        }
    }

    func connect(_ id: UUID) {
        guard let p = peripherals[id] else { return }
        userDisconnected = false
        start(p)
    }

    private func start(_ p: CBPeripheral) {
        stopScan()
        active = p
        p.delegate = self
        isConnecting = true
        connectingName = p.name
        linkName = p.name
        addLog(String(localized: "Підключення до \(p.name ?? String(localized: "пристрою"))…"))
        central.connect(p, options: nil)
    }

    /// `byUser`: користувач натиснув «Відключити» або «Скасувати».
    /// Відключення при згортанні застосунку — не від користувача, тож потім підключимося знову.
    func disconnect(byUser: Bool = true) {
        if byUser {
            userDisconnected = true
            reconnectPending = false
        } else if connectedID != nil || isConnecting {
            reconnectPending = true
        }
        guard let p = active else { return }
        guard connectedID != nil else {
            // Підключення ще не відбулося — просто скасовуємо очікування
            central.cancelPeripheralConnection(p)
            active = nil
            isConnecting = false
            connectingName = nil
            linkName = nil
            return
        }
        // Спершу закриваємо сесію, потім відпускаємо: інакше браслет лишився б у ній і Mi Fitness не підключився б
        Task { @MainActor in
            let background = UIApplication.shared.beginBackgroundTask()
            if let link { await Self.close(link, within: byUser ? 1.5 : 5) }
            // повернулися в застосунок, поки закривали, — лишаємося підключеними
            if active === p, userDisconnected || reconnectPending {
                releasing = !userDisconnected
                central.cancelPeripheralConnection(p)
            }
            UIApplication.shared.endBackgroundTask(background)
        }
    }

    /// Закриває сесію, але чекає не довше `seconds` (наприклад, посеред передачі файлу)
    @MainActor
    private static func close(_ link: BandLink, within seconds: Double) async {
        final class Once { var done = false }
        let once = Once()
        await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
            let finish: @MainActor () -> Void = {
                guard !once.done else { return }
                once.done = true
                continuation.resume()
            }
            Task { @MainActor in await link.close(); finish() }
            Task { @MainActor in try? await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000)); finish() }
        }
    }

    /// Автоматичне підключення до браслета, з яким працювали минулого разу.
    func reconnectLast() {
        reconnectPending = false   // пауза між відпусканням і цим викликом закінчилась: далі або isConnecting, або звичайний стан
        guard central.state == .poweredOn, active == nil, !userDisconnected,
              let raw = UserDefaults.standard.string(forKey: lastDeviceKey),
              let id = UUID(uuidString: raw),
              let p = central.retrievePeripherals(withIdentifiers: [id]).first else { return }
        peripherals[id] = p
        start(p)
    }

    // MARK: - Запис

    /// Ставить дані в чергу. Дані розбиваються на фрагменти за MTU.
    /// `completion` викликається, коли всі фрагменти передано стеку Bluetooth.
    @discardableResult
    func enqueue(_ data: Data, to uuid: CBUUID, completion: ((Bool) -> Void)? = nil) -> Bool {
        guard active != nil, let c = characteristics[uuid], !data.isEmpty else { return false }
        writeQueue.append(PendingWrite(characteristic: c, data: data, completion: completion))
        pump()
        return true
    }

    /// TX браслета (0x5F) приймає лише запис без відповіді: пишемо, поки стек Bluetooth приймає.
    private func pump() {
        guard let p = active else { return }
        while let item = writeQueue.first, p.canSendWriteWithoutResponse {
            let maxLen = max(20, p.maximumWriteValueLength(for: .withoutResponse))
            let end = min(item.offset + maxLen, item.data.count)
            p.writeValue(item.data.subdata(in: item.offset..<end), for: item.characteristic, type: .withoutResponse)
            writeQueue[0].offset = end
            if end >= item.data.count {
                writeQueue.removeFirst()
                if let cb = item.completion { DispatchQueue.main.async { cb(true) } }
            }
        }
    }

    private func resetTransfer() {
        // Ті, хто чекає на запис, дізнаються, що він не відбувся
        let pending = writeQueue.compactMap(\.completion)
        let subscriptions = Array(notifyCompletions.values)
        writeQueue.removeAll()
        notifyCompletions.removeAll()
        pending.forEach { $0(false) }
        subscriptions.forEach { $0(false) }
    }
}

extension BLEManager: CBCentralManagerDelegate {
    func centralManagerDidUpdateState(_ central: CBCentralManager) {
        state = central.state
        if central.state == .poweredOn { reconnectLast() }
    }

    func centralManager(_ central: CBCentralManager, didDiscover peripheral: CBPeripheral,
                        advertisementData: [String: Any], rssi RSSI: NSNumber) {
        let name = peripheral.name
            ?? (advertisementData[CBAdvertisementDataLocalNameKey] as? String)
        guard let name, !name.isEmpty else { return }
        // Показуємо лише пристрої Xiaomi (сервіс FE95 або відома назва), без навушників тощо
        let uuids = advertisementData[CBAdvertisementDataServiceUUIDsKey] as? [CBUUID] ?? []
        let serviceData = advertisementData[CBAdvertisementDataServiceDataKey] as? [CBUUID: Data] ?? [:]
        let lower = name.lowercased()
        guard uuids.contains(BandGATT.service) || serviceData[BandGATT.service] != nil
                || lower.contains("xiaomi") || lower.contains("band") || lower.contains("redmi") else { return }
        peripherals[peripheral.identifier] = peripheral
        let item = FoundBand(id: peripheral.identifier, name: name, rssi: RSSI.intValue)
        if let i = devices.firstIndex(where: { $0.id == item.id }) {
            devices[i] = item
        } else {
            devices.append(item)
        }
        devices.sort { $0.rssi > $1.rssi }
    }

    func centralManager(_ central: CBCentralManager, didConnect peripheral: CBPeripheral) {
        connectedID = peripheral.identifier
        connectedName = peripheral.name
        isConnecting = false
        connectingName = nil
        UserDefaults.standard.set(peripheral.identifier.uuidString, forKey: lastDeviceKey)
        if let n = peripheral.name { UserDefaults.standard.set(n, forKey: lastNameKey) }
        servicesReady = false
        characteristics.removeAll()
        resetTransfer()
        addLog(String(localized: "Підключено"))
        debug("Макс. запис без відповіді: \(peripheral.maximumWriteValueLength(for: .withoutResponse)) байт")
        // Шукаємо лише сервіс Xiaomi — так підключення швидше
        peripheral.discoverServices([BandGATT.service])
    }

    func centralManager(_ central: CBCentralManager, didFailToConnect peripheral: CBPeripheral, error: Error?) {
        addLog(String(localized: "Помилка підключення: \(error?.localizedDescription ?? String(localized: "невідомо"))"))
        active = nil
        isConnecting = false
        connectingName = nil
        linkName = nil
    }

    func centralManager(_ central: CBCentralManager, didDisconnectPeripheral peripheral: CBPeripheral, error: Error?) {
        addLog(String(localized: "Відключено") + (error.map { ": \($0.localizedDescription)" } ?? ""))
        connectedID = nil
        connectedName = nil
        servicesReady = false
        isConnecting = false
        connectingName = nil
        linkName = nil
        active = nil
        characteristics.removeAll()
        resetTransfer()
        if userDisconnected { listSystemConnected() }   // після «Відключити» одразу вікно з браслетом і підписом, як після пошуку
        onDisconnect?()
        if releasing {
            releasing = false
            // `reconnect()` підключається сам
            if !isReconnecting && !reconnectPending { reconnectLast() }
        }
    }
}

extension BLEManager: CBPeripheralDelegate {
    func peripheral(_ peripheral: CBPeripheral, didDiscoverServices error: Error?) {
        let services = peripheral.services ?? []
        pendingServiceDiscovery = services.count
        if services.isEmpty { servicesReady = true }
        for s in services {
            debug("Сервіс \(s.uuid.uuidString)")
            // Потрібні лише RX (0x5E) і TX (0x5F)
            peripheral.discoverCharacteristics([BandGATT.rx, BandGATT.tx], for: s)
        }
    }

    func peripheral(_ peripheral: CBPeripheral, didDiscoverCharacteristicsFor service: CBService, error: Error?) {
        for c in service.characteristics ?? [] {
            characteristics[c.uuid] = c
            debug("  • \(c.uuid.uuidString) [\(describe(c.properties))]")
        }
        pendingServiceDiscovery -= 1
        if pendingServiceDiscovery <= 0 {
            servicesReady = true
            debug("Виявлення сервісів завершено")
        }
    }

    func peripheral(_ peripheral: CBPeripheral, didUpdateNotificationStateFor characteristic: CBCharacteristic, error: Error?) {
        if let cb = notifyCompletions.removeValue(forKey: characteristic.uuid) {
            cb(error == nil)
        }
        if let error { debug("Підписка \(characteristic.uuid.uuidString): \(error.localizedDescription)") }
    }

    func peripheral(_ peripheral: CBPeripheral, didUpdateValueFor characteristic: CBCharacteristic, error: Error?) {
        if let error { addLog(String(localized: "Сповіщення \(characteristic.uuid.uuidString): \(error.localizedDescription)")) }
        if let d = characteristic.value { onData?(characteristic.uuid, d) }
    }

    func peripheralIsReady(toSendWriteWithoutResponse peripheral: CBPeripheral) {
        pump()
    }

    private func describe(_ p: CBCharacteristicProperties) -> String {
        var r: [String] = []
        if p.contains(.read) { r.append("read") }
        if p.contains(.write) { r.append("write") }
        if p.contains(.writeWithoutResponse) { r.append("writeNR") }
        if p.contains(.notify) { r.append("notify") }
        if p.contains(.indicate) { r.append("indicate") }
        return r.joined(separator: ",")
    }
}

// MARK: - Транспорт для BandFaceKit

extension BLEManager: BandTransport, @unchecked Sendable {
    /// Надсилає цілий кадр у TX (0x5F) і чекає, поки всі його шматки прийме стек Bluetooth.
    /// Увесь стан класу живе на головному потоці.
    func write(_ frame: [UInt8]) async throws {
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            DispatchQueue.main.async {
                let queued = self.enqueue(Data(frame), to: BandGATT.tx) { sent in
                    if sent { continuation.resume() } else { continuation.resume(throwing: BandError.disconnected) }
                }
                if !queued { continuation.resume(throwing: BandError.notConnected) }
            }
        }
    }

    /// Вмикає або вимикає сповіщення характеристики й чекає підтвердження. true — успішно.
    @MainActor
    func setNotify(_ on: Bool, for uuid: CBUUID) async -> Bool {
        guard let p = active, let c = characteristics[uuid], c.properties.contains(.notify) else { return false }
        if c.isNotifying == on { return true }
        return await withCheckedContinuation { continuation in
            notifyCompletions.removeValue(forKey: uuid)?(false)
            notifyCompletions[uuid] = { continuation.resume(returning: $0) }
            debug("Сповіщення \(uuid.uuidString): \(on ? "увімкнути" : "вимкнути")")
            p.setNotifyValue(on, for: c)
        }
    }

    /// Підписка на сповіщення 5E і 5F (як Mi Fitness) — один раз на з'єднання.
    /// Не відписуємося між сесіями: якщо Mi Fitness теж підписаний (iOS будить його у фоні),
    /// відписка повертає помилку, і після неї iOS перестає доставляти нам сповіщення.
    /// Підписку iOS прибирає сама, коли застосунок відключається від браслета.
    @MainActor
    func subscribeBand() async -> Bool {
        let rx = await setNotify(true, for: BandGATT.rx)
        _ = await setNotify(true, for: BandGATT.tx)
        return rx
    }

    /// Розриває з'єднання застосунку з браслетом і встановлює його знову (до ~15 с).
    /// Mi Fitness від цього не страждає: iOS тримає фізичне з'єднання, поки воно потрібне іншим застосункам.
    @MainActor
    func reconnect() async -> Bool {
        guard connectedID != nil else { return false }
        isReconnecting = true
        defer { isReconnecting = false }
        disconnect(byUser: false)
        for _ in 0..<50 {
            if connectedID == nil { break }
            try? await Task.sleep(nanoseconds: 100_000_000)
        }
        reconnectLast()
        for _ in 0..<150 {
            if connectedID != nil && servicesReady { return true }
            try? await Task.sleep(nanoseconds: 100_000_000)
        }
        return false
    }

    /// Передача циферблата обірвалася: якщо зник і зв'язок, підключаємося знову.
    /// false — продовжувати не треба: людина сама відключила пристрій.
    @MainActor
    func restoreLink() async -> Bool {
        guard !userDisconnected else { return false }
        if connectedID != nil && servicesReady { return true }
        isReconnecting = true
        defer { isReconnecting = false }
        reconnectLast()
        for _ in 0..<100 {
            if (connectedID != nil && servicesReady) || userDisconnected { break }
            try? await Task.sleep(nanoseconds: 100_000_000)
        }
        return !userDisconnected
    }

    var hasBandCharacteristics: Bool {
        characteristics[BandGATT.rx] != nil && characteristics[BandGATT.tx] != nil
    }
}


/// Журнал подій: окремий ObservableObject, щоб зміни не зачіпали решту інтерфейсу.
final class BandLog: ObservableObject {
    @Published private(set) var lines: [String] = []

    func append(_ text: String) {
        lines.append(text)
        // Обрізаємо пачкою, щоб не зсувати масив на кожному рядку
        if lines.count > 1500 { lines.removeFirst(500) }
    }

    func clear() { lines.removeAll() }
}
