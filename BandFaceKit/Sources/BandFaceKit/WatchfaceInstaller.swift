// SPDX-License-Identifier: MIT
//
// Високорівневі операції над відкритою й автентифікованою сесією.

import Foundation

extension BandSession {
    func watchfaces() async throws -> [WatchfaceEntry] {
        WatchfaceEntry.list(from: try await command(Command.watchfaceListRequest()))
    }

    func deleteWatchface(id: String) async throws {
        _ = try await command(Command.deleteWatchface(id: id))
    }

    /// Відповідь 4/1: 6.4 = 1 — активовано, 0 — браслет відмовив (бачили після перерваного прийому).
    func activateWatchface(id: String, timeout: Duration) async throws {
        let response = try await command(Command.activateWatchface(id: id), timeout: timeout)
        if let result = response.root.varint(at: [6, 4]), result != 1 { throw BandError.activationFailed }
    }
}

/// Циферблат, який зараз є на браслеті.
public struct WatchfaceInfo: Sendable, Equatable {
    public var id: String
    public var isActive: Bool
    /// Браслет дозволяє видалити (вбудовані циферблати — ні).
    public var canDelete: Bool = true
    /// Назва з браслета (може бути відсутня)
    public var name: String? = nil
}

/// Стан батареї браслета (nil — браслет не повідомив)
public struct BandInfo: Sendable, Equatable {
    /// Заряд у відсотках
    public var battery: Int?
    /// Браслет зараз на зарядці
    public var charging: Bool?
    /// Коли браслет востаннє заряджали
    public var lastCharge: Date?
    public init(battery: Int? = nil, charging: Bool? = nil, lastCharge: Date? = nil) {
        self.battery = battery
        self.charging = charging
        self.lastCharge = lastCharge
    }
}

public enum InstallPhase: Sendable, Equatable {
    case connecting
    case authenticating
    case requestingInstall
    case removingOldVersion
    case uploading(sent: Int, total: Int)
    case activating
    case closing
    case done(alreadyInstalled: Bool)
}

/// Повний сценарій встановлення: відкриття сесії → автентифікація → 2/2, 2/1 → 4/4 → 22/0 → файл → закриття.
/// Прийнявши файл, браслет сам вмикає новий циферблат і повідомляє 4/5; команда 4/1 потрібна
/// лише тоді, коли такий циферблат уже був на браслеті, але неактивний.
public struct WatchfaceInstaller: Sendable {
    public var phoneModel = "iPhone"
    public var region = "UK"
    /// Власні дані про телефон для автентифікації (protobuf); nil — стандартні.
    public var phoneInfo: [UInt8]?
    /// Команди (тіла protobuf), які надіслати одразу після автентифікації; відповіді не обов'язкові.
    public var commandsAfterAuth: [[UInt8]] = []
    public var pauseAfterAuth: Duration = .milliseconds(500)
    public var pauseBeforeInstall: Duration = .milliseconds(300)
    /// Найдовше очікування 4/5 після передачі файлу.
    public var waitForInstallStatus: Duration = .milliseconds(1500)
    /// Скільки чекати відповідь на одну спробу активації (4/1).
    public var activationTimeout: Duration = .seconds(4)
    /// Скільки разів надсилати 4/1, якщо браслет не відповідає.
    public var activationAttempts = 2
    /// Якщо циферблат із таким ID уже є на браслеті (навіть активний) — видалити його й встановити заново.
    /// Для активного спершу вмикається інший циферблат; після встановлення новий вмикається сам.
    public var replaceExisting = false

    // Експериментальні режими: за замовчуванням ВИМКНЕНО, поточна поведінка не змінюється.
    /// A. Режим низької затримки: перед 4/4 надіслати 2/67 з цим значенням (0/1/2); відповідь браслета — в журнал. nil — вимкнено.
    public var lowLatencyValue: Int?
    /// C. Швидкий старт: без пауз після автентифікації й перед встановленням, 2/2 і 2/1 без очікування відповіді.
    public var fastStart = false
    /// D. Одна сесія на сценарій (install): якщо сесія вже відкрита й автентифікована (після `bandState` з `keepOpenAfterState`),
    /// open і authenticate пропускаються.
    public var reuseOpenSession = false
    /// D. `bandState` не закриває сесію після успіху.
    public var keepOpenAfterState = false

    /// Підсумок (таймінги етапів) після успішного встановлення.
    public var onSummary: (@Sendable (InstallTimings) -> Void)?

    public init() {}

    /// Встановлює циферблат. Сесію закриває завжди, навіть після помилки.
    public func install(
        _ face: FaceFile,
        authKey: [UInt8],
        session: BandSession,
        onPhase: (@Sendable (InstallPhase) -> Void)? = nil
    ) async throws {
        let clock = PhaseLog()
        var reuse = false
        if reuseOpenSession { reuse = (await session.state) == .authenticated }
        onPhase?(.connecting)
        if !reuse { try await clock.measure("open") { try await session.open() } }
        do {
            if !reuse {
                onPhase?(.authenticating)
                try await clock.measure("auth") {
                    try await session.authenticate(authKey: authKey, phoneModel: phoneModel, region: region, phoneInfo: phoneInfo)
                }
                for body in commandsAfterAuth {
                    _ = try? await session.command(body, timeout: .seconds(3))
                }
            }

            // 2/2 і 2/1 — як офіційний застосунок; відповіді не потрібні
            let infoStart = ContinuousClock.now
            if fastStart {
                try? await session.sendWithoutReply(Command.deviceInfoRequest())
                try? await session.sendWithoutReply(Command.batteryRequest())
            } else {
                try await Task.sleep(for: pauseAfterAuth)
                _ = try? await session.command(Command.deviceInfoRequest())
                _ = try? await session.command(Command.batteryRequest())
                try await Task.sleep(for: pauseBeforeInstall)
            }
            clock.add("2/2+2/1", since: infoStart)

            if let value = lowLatencyValue { await clock.measure("lowlat") { await probeLowLatency(value, session: session) } }

            let check = try await clock.measure("4/4") { try await requestInstall(face, session: session, onPhase: onPhase) }
            switch check {
            case .needsUpload:
                try await upload(face, session: session, clock: clock, onPhase: onPhase)
                try await clock.measure("4/5") { try await confirmInstalled(session: session) }
            case .alreadyInstalled:
                onPhase?(.activating)
                try await activate(face, session: session)
            case .alreadyActive:
                break
            }

            onPhase?(.closing)
            await clock.measure("close") { await session.close() }
            let timings = clock.finish()
            await session.note(timings.detailLine)
            onSummary?(timings)
            onPhase?(.done(alreadyInstalled: check != .needsUpload))
        } catch {
            await session.close()
            await session.note("install failed: \(clock.finish().detailLine)")
            throw error
        }
    }

    /// Експеримент A: 2/67 перед 4/4; відповідь у журнал, помилки не критичні.
    private func probeLowLatency(_ value: Int, session: BandSession) async {
        let start = ContinuousClock.now
        do {
            let response = try await session.command(Command.lowLatency(value: value), timeout: .milliseconds(1500))
            await session.note("lowlat \(value): answered in \((ContinuousClock.now - start).milliseconds) ms, status \(response.status.map { String($0) } ?? "-")")
        } catch BandError.timeout {
            await session.note("lowlat \(value): no answer in 1500 ms")
        } catch {
            await session.note("lowlat \(value): \(error)")
        }
    }

    /// Результат кроку 4/4: файл треба передати, циферблат уже є, або він уже є й активний.
    private enum InstallCheck { case needsUpload, alreadyInstalled, alreadyActive }

    private func requestInstall(_ face: FaceFile, session: BandSession, onPhase: (@Sendable (InstallPhase) -> Void)?) async throws -> InstallCheck {
        onPhase?(.requestingInstall)
        var removedOld = false
        while true {
            let response = try await session.command(Command.installRequest(id: face.id, size: face.size))
            let status = response.root.varint(at: [6, 5]) ?? 0
            if status == 0 { return .needsUpload }
            if status == 2 && !replaceExisting { return .alreadyInstalled }
            // Статус 5 (або 2 у режимі заміни): циферблат з цим ID уже є.
            // Без заміни активний пропускаємо, неактивну стару версію видаляємо.
            guard !removedOld else { throw BandError.installRejected(status: status) }
            let list = try await session.watchfaces()
            guard let old = list.first(where: { $0.id == face.id }) else {
                if status == 2 { return .alreadyInstalled }
                throw BandError.installRejected(status: status)
            }
            if old.isActive {
                guard replaceExisting else { return .alreadyActive }
                // активний видалити не можна: тимчасово вмикаємо інший
                guard let other = list.first(where: { $0.id != face.id }) else { return .alreadyActive }
                onPhase?(.removingOldVersion)
                try await activateOther(other.id, session: session)
            } else {
                guard old.canDelete else { throw BandError.installRejected(status: status) }
                onPhase?(.removingOldVersion)
            }
            try await session.deleteWatchface(id: face.id)
            removedOld = true
        }
    }

    private func activateOther(_ id: String, session: BandSession) async throws {
        for attempt in 1...max(activationAttempts, 1) {
            do {
                try await session.activateWatchface(id: id, timeout: activationTimeout)
                try await Task.sleep(for: .milliseconds(500))
                return
            } catch BandError.timeout where attempt < activationAttempts {
                continue
            }
        }
    }

    /// Чекаємо 4/5 і перевіряємо, що браслет прийняв циферблат.
    private func confirmInstalled(session: BandSession) async throws {
        _ = await session.waitFor(Command.Kind.watchface, 5, timeout: waitForInstallStatus)
        if let status = await session.installStatus, status != BandSession.installedStatus {
            throw BandError.installAborted(status: status)
        }
    }

    /// 4/1 для циферблата, який уже був на браслеті.
    private func activate(_ face: FaceFile, session: BandSession) async throws {
        for attempt in 1...max(activationAttempts, 1) {
            do {
                try await session.activateWatchface(id: face.id, timeout: activationTimeout)
                return
            } catch BandError.timeout where attempt < activationAttempts {
                continue
            }
        }
    }

    /// Кроки 2–3: 22/0 і передача файлу.
    private func upload(_ face: FaceFile, session: BandSession, clock: PhaseLog, onPhase: (@Sendable (InstallPhase) -> Void)?) async throws {
        let md5 = face.md5
        let response = UploadResponse(command: try await clock.measure("22/0") {
            try await session.command(Command.uploadRequest(md5: md5, size: face.size))
        })
        guard response.status == 0 else { throw BandError.uploadRejected(status: response.status) }
        guard response.chunkSize > 4 else { throw BandError.malformedResponse("chunk size \(response.chunkSize)") }

        let parts = FileTransfer.parts(
            file: face.data,
            md5: md5,
            resumePosition: response.resumePosition,
            chunkSize: response.chunkSize
        )
        onPhase?(.uploading(sent: 0, total: parts.count))
        let stats = try await clock.measure("transfer") {
            try await session.sendFileParts(parts) { sent, total in
                onPhase?(.uploading(sent: sent, total: total))
            }
        }
        clock.transfer = stats
    }
}

extension WatchfaceInstaller {
    /// Повертає циферблати, що зараз є на браслеті (команда 4/0). Сесію закриває завжди.
    public func listWatchfaces(authKey: [UInt8], session: BandSession) async throws -> [WatchfaceInfo] {
        try await session.open()
        do {
            try await session.authenticate(authKey: authKey, phoneModel: phoneModel, region: region, phoneInfo: phoneInfo)
            for body in commandsAfterAuth {
                _ = try? await session.command(body, timeout: .seconds(3))
            }
            try await Task.sleep(for: pauseAfterAuth)
            let list = try await session.watchfaces()
            await session.close()
            return list.map(WatchfaceInfo.init(entry:))
        } catch {
            await session.close()
            throw error
        }
    }

    /// Список циферблатів і стан батареї за одну сесію. Стан батареї необов'язковий:
    /// якщо браслет не відповів — nil. Сесію закриває завжди (крім режиму D `keepOpenAfterState` після успіху).
    public func bandState(authKey: [UInt8], session: BandSession) async throws -> (faces: [WatchfaceInfo], info: BandInfo) {
        let clock = PhaseLog()
        try await clock.measure("open") { try await session.open() }
        do {
            try await clock.measure("auth") {
                try await session.authenticate(authKey: authKey, phoneModel: phoneModel, region: region, phoneInfo: phoneInfo)
            }
            for body in commandsAfterAuth {
                _ = try? await session.command(body, timeout: .seconds(3))
            }
            try await Task.sleep(for: pauseAfterAuth)
            var info = BandInfo()
            // 2/1: System(4).power(2).battery(1): level(1), state(2: 1 — заряджається), lastCharge(3).timestamp(2)
            let batteryStart = ContinuousClock.now
            if let r = try? await session.command(Command.batteryRequest(), timeout: .seconds(2)),
               let battery = r.root.message(at: [4, 2, 1]) {
                if let level = battery.varint(1), level <= 100 { info.battery = Int(level) }
                if let state = battery.varint(2) { info.charging = state == 1 }
                if let seconds = battery.message(3)?.varint(2), seconds > 0 {
                    info.lastCharge = Date(timeIntervalSince1970: TimeInterval(seconds))
                }
            }
            clock.add("2/1", since: batteryStart)
            let list = try await clock.measure("4/0") { try await session.watchfaces() }
            if !keepOpenAfterState { await clock.measure("close") { await session.close() } }
            await session.note("bandState " + clock.finish().detailLine + (keepOpenAfterState ? " (session kept open)" : ""))
            return (list.map(WatchfaceInfo.init(entry:)), info)
        } catch {
            await session.close()
            throw error
        }
    }

    /// Робить циферблат активним (4/1) і повертає оновлений список. Сесію закриває завжди.
    public func activateWatchface(id: String, authKey: [UInt8], session: BandSession) async throws -> [WatchfaceInfo] {
        let timeout = activationTimeout
        return try await withSession(authKey: authKey, session: session) { s in
            try await s.activateWatchface(id: id, timeout: timeout)
            return try await s.watchfaces()
        }
    }

    /// Видаляє циферблат (4/2) і повертає оновлений список: за ним видно, чи браслет справді його видалив.
    /// Сесію закриває завжди.
    public func deleteWatchface(id: String, authKey: [UInt8], session: BandSession) async throws -> [WatchfaceInfo] {
        try await withSession(authKey: authKey, session: session) { s in
            // Відповідь на 4/2 не обов'язкова: результат перевіряємо новим списком
            _ = try? await s.command(Command.deleteWatchface(id: id), timeout: .seconds(4))
            return try await s.watchfaces()
        }
    }

    /// Відкриття, автентифікація, дія, закриття — як у `listWatchfaces`.
    private func withSession(
        authKey: [UInt8],
        session: BandSession,
        _ body: @Sendable (BandSession) async throws -> [WatchfaceEntry]
    ) async throws -> [WatchfaceInfo] {
        try await session.open()
        do {
            try await session.authenticate(authKey: authKey, phoneModel: phoneModel, region: region, phoneInfo: phoneInfo)
            for command in commandsAfterAuth {
                _ = try? await session.command(command, timeout: .seconds(3))
            }
            try await Task.sleep(for: pauseAfterAuth)
            let list = try await body(session)
            await session.close()
            return list.map(WatchfaceInfo.init(entry:))
        } catch {
            await session.close()
            throw error
        }
    }
}

extension WatchfaceInfo {
    init(entry: WatchfaceEntry) {
        self.init(id: entry.id, isActive: entry.isActive, canDelete: entry.canDelete, name: entry.name)
    }
}
